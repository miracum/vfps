using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Vfps.Tests.ServiceTests;

/// <summary>
/// Who stored a pseudonym: <see cref="Data.Models.Pseudonym.CreatedById"/> and the
/// <see cref="Data.Models.Creator"/> it points at, the names kept in
/// <see cref="Data.Models.Principal"/>, and how both reach the search results the UI shows.
/// </summary>
public class PseudonymCreatorTests : ServiceTestBase
{
    private PseudonymAppService CreateSut() =>
        CreatePseudonymAppService(
            new NamespaceRepository(ContextFactory),
            new PseudonymRepository(ContextFactory)
        );

    private static ClaimsPrincipal User(string subject, string? preferredUsername = null)
    {
        var claims = new List<Claim> { new("sub", subject) };
        if (preferredUsername is not null)
        {
            claims.Add(new Claim("preferred_username", preferredUsername));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private Data.Models.Pseudonym StoredPseudonym(string namespaceName, string originalValue) =>
        InMemoryPseudonymContext
            .Pseudonyms.AsNoTracking()
            .Single(p => p.NamespaceName == namespaceName && p.OriginalValue == originalValue);

    private Data.Models.Creator CreatorOf(string namespaceName, string originalValue) =>
        CreatorWithId(StoredPseudonym(namespaceName, originalValue).CreatedById);

    private Data.Models.Creator CreatorWithId(long? id) =>
        InMemoryPseudonymContext.Creators.AsNoTracking().Single(c => c.Id == id);

    private Data.Models.Namespace Namespace(string name) =>
        InMemoryPseudonymContext.Namespaces.AsNoTracking().Single(n => n.Name == name);

    [Fact]
    public async Task CreateAsync_ShouldRecordTheCallerAsCreatorAndTheirName()
    {
        var sut = CreateSut();

        await sut.CreateAsync(
            "emptyNamespace",
            "value",
            1,
            User("alice-sub", "alice"),
            CancellationToken.None
        );

        var creator = CreatorOf("emptyNamespace", "value");
        creator.Subject.Should().Be("alice-sub");
        creator.BatchId.Should().BeNull();
        InMemoryPseudonymContext
            .Principals.AsNoTracking()
            .Single(p => p.Subject == "alice-sub")
            .DisplayName.Should()
            .Be("alice");
    }

    [Fact]
    public async Task CreateAsync_ForAValueAlreadyStoredBySomeoneElse_ShouldKeepTheFirstCreator()
    {
        var sut = CreateSut();
        await sut.CreateAsync(
            "emptyNamespace",
            "value",
            1,
            User("alice-sub"),
            CancellationToken.None
        );

        await sut.CreateAsync(
            "emptyNamespace",
            "value",
            1,
            User("bob-sub"),
            CancellationToken.None
        );

        CreatorOf("emptyNamespace", "value").Subject.Should().Be("alice-sub");
    }

    [Fact]
    public async Task CreateAsync_ByTheSameCallerTwice_ShouldShareOneCreator()
    {
        var sut = CreateSut();

        await sut.CreateAsync("emptyNamespace", "a", 1, User("alice-sub"), CancellationToken.None);
        await sut.CreateAsync("emptyNamespace", "b", 1, User("alice-sub"), CancellationToken.None);

        StoredPseudonym("emptyNamespace", "a")
            .CreatedById.Should()
            .Be(StoredPseudonym("emptyNamespace", "b").CreatedById);
        InMemoryPseudonymContext.Creators.Should().ContainSingle();
    }

    [Fact]
    public async Task CreateTrustedBatchAsync_ByTwoBatchesOfOneUser_ShouldKeepThemApart()
    {
        var sut = CreateSut();
        var first = PseudonymCreator.For(Job("alice-sub"));
        var second = PseudonymCreator.For(Job("alice-sub"));

        await sut.CreateTrustedBatchAsync(
            [(Namespace("emptyNamespace"), "a")],
            first,
            CancellationToken.None
        );
        await sut.CreateTrustedBatchAsync(
            [(Namespace("emptyNamespace"), "b")],
            second,
            CancellationToken.None
        );

        CreatorOf("emptyNamespace", "a").BatchId.Should().Be(first.BatchId);
        CreatorOf("emptyNamespace", "b").BatchId.Should().Be(second.BatchId);
    }

    private static Data.Models.PseudonymizationJob Job(string createdBy) =>
        new()
        {
            Id = Guid.NewGuid(),
            CreatedBy = createdBy,
            ColumnMappings = [],
        };

    [Fact]
    public async Task AppendAsync_ShouldRecordTheCallerAsCreator()
    {
        var sut = CreateSut();

        var appended = await sut.AppendAsync(
            "multiPsnNamespace",
            "value",
            null,
            User("alice-sub"),
            CancellationToken.None
        );

        CreatorWithId(appended.CreatedById).Subject.Should().Be("alice-sub");
    }

    [Fact]
    public async Task CreateTrustedBatchAsync_ForABatch_ShouldRecordWhoStartedItAndTheBatch()
    {
        var sut = CreateSut();
        var job = new Data.Models.PseudonymizationJob
        {
            Id = Guid.NewGuid(),
            CreatedBy = "alice-sub",
            ColumnMappings = [],
        };

        await sut.CreateTrustedBatchAsync(
            [(Namespace("emptyNamespace"), "value")],
            PseudonymCreator.For(job),
            CancellationToken.None
        );

        var creator = CreatorOf("emptyNamespace", "value");
        creator.Subject.Should().Be("alice-sub");
        creator.BatchId.Should().Be(job.Id);
    }

    [Fact]
    public async Task ImportTrustedBatchAsync_ForAnImportBatch_ShouldRecordWhoStartedItAndTheBatch()
    {
        var sut = CreateSut();
        var job = new Data.Models.PseudonymizationJob
        {
            Id = Guid.NewGuid(),
            CreatedBy = "alice-sub",
            ColumnMappings = [],
        };

        var results = await sut.ImportTrustedBatchAsync(
            Namespace("emptyNamespace"),
            [new PseudonymImportEntry("value", "imported-pseudonym")],
            PseudonymCreator.For(job),
            CancellationToken.None
        );

        results.Single().Outcome.Should().Be(PseudonymImportOutcome.Imported);
        var creator = CreatorOf("emptyNamespace", "value");
        creator.Subject.Should().Be("alice-sub");
        creator.BatchId.Should().Be(job.Id);
    }

    [Fact]
    public async Task SearchAsync_ShouldShowTheCreatorsNameAndNothingForAnUnknownCreator()
    {
        var sut = CreateSut();
        await sut.CreateAsync(
            "existingNamespace",
            "new value",
            1,
            User("alice-sub", "alice"),
            CancellationToken.None
        );

        var page = await sut.SearchAsync(
            "existingNamespace",
            null,
            0,
            10,
            true,
            new ClaimsPrincipal(),
            CancellationToken.None
        );

        page.Items.Single(i => i.OriginalValue == "new value").CreatedBy.Should().Be("alice");
        // Seeded without a creator, as every pseudonym stored before creators were recorded.
        page.Items.Single(i => i.OriginalValue == "an original value").CreatedBy.Should().BeNull();
    }

    [Fact]
    public async Task SearchAsync_ForACreatorWithNoNameOnFile_ShouldShowTheSubject()
    {
        var sut = CreateSut();
        await sut.CreateTrustedBatchAsync(
            [(Namespace("emptyNamespace"), "value")],
            new PseudonymCreator("service-account:etl"),
            CancellationToken.None
        );

        var page = await sut.SearchAsync(
            "emptyNamespace",
            null,
            0,
            10,
            true,
            new ClaimsPrincipal(),
            CancellationToken.None
        );

        page.Items.Single().CreatedBy.Should().Be("service-account:etl");
    }

    private string? StoredName(string subject) =>
        InMemoryPseudonymContext
            .Principals.AsNoTracking()
            .SingleOrDefault(p => p.Subject == subject)
            ?.DisplayName;

    private static ClaimsPrincipal UserWithClaims(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "test"));

    [Fact]
    public async Task RecordSignInAsync_WhenTheNameChanges_ShouldStoreTheNewName()
    {
        var directory = CreatePrincipalDirectory();
        await directory.RecordSignInAsync(User("alice-sub", "alice"), CancellationToken.None);

        await directory.RecordSignInAsync(
            User("alice-sub", "alice.renamed"),
            CancellationToken.None
        );

        StoredName("alice-sub").Should().Be("alice.renamed");
    }

    [Fact]
    public async Task RecordAsync_ShouldNotReplaceTheNameASignInStored()
    {
        await CreatePrincipalDirectory()
            .RecordSignInAsync(
                UserWithClaims(("sub", "alice-sub"), ("name", "Alice Example")),
                CancellationToken.None
            );

        // A fresh directory, as another replica or a restart would be: nothing cached.
        await CreatePrincipalDirectory()
            .RecordAsync(User("alice-sub", "alice"), CancellationToken.None);

        StoredName("alice-sub").Should().Be("Alice Example");
    }

    [Fact]
    public async Task RecordAsync_WhenOnlyTheSubjectIsOnFile_ShouldStoreTheName()
    {
        // As a version that stored the subject when a token carried no name claim left it.
        InMemoryPseudonymContext.Principals.Add(
            new Data.Models.Principal { Subject = "alice-sub", DisplayName = "alice-sub" }
        );
        await InMemoryPseudonymContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        InMemoryPseudonymContext.ChangeTracker.Clear();

        await CreatePrincipalDirectory()
            .RecordAsync(User("alice-sub", "alice"), CancellationToken.None);

        StoredName("alice-sub").Should().Be("alice");
    }

    [Fact]
    public async Task RecordAsync_WithoutAnyNameClaim_ShouldStoreNothing()
    {
        await CreatePrincipalDirectory()
            .RecordAsync(UserWithClaims(("sub", "alice-sub")), CancellationToken.None);

        StoredName("alice-sub").Should().BeNull();
    }

    [Fact]
    public void GetDisplayName_ShouldPreferTheNameClaimOverTheUsername()
    {
        var user = UserWithClaims(
            ("sub", "alice-sub"),
            ("preferred_username", "alice"),
            ("name", "Alice Example")
        );

        PrincipalDirectory.GetDisplayName(user).Should().Be("Alice Example");
    }

    [Fact]
    public async Task RecordAsync_WithoutASubject_ShouldStoreNothing()
    {
        var directory = CreatePrincipalDirectory();

        await directory.RecordAsync(new ClaimsPrincipal(), CancellationToken.None);

        InMemoryPseudonymContext.Principals.Should().BeEmpty();
    }
}
