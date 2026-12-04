using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Vfps.Tests.ServiceTests;

/// <summary>
/// Who stored a pseudonym: <see cref="Data.Models.Pseudonym.CreatedBy"/> and
/// <see cref="Data.Models.Pseudonym.CreatedByBatchId"/>, the names kept for them in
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

        var stored = StoredPseudonym("emptyNamespace", "value");
        stored.CreatedBy.Should().Be("alice-sub");
        stored.CreatedByBatchId.Should().BeNull();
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

        StoredPseudonym("emptyNamespace", "value").CreatedBy.Should().Be("alice-sub");
    }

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

        appended.CreatedBy.Should().Be("alice-sub");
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

        var stored = StoredPseudonym("emptyNamespace", "value");
        stored.CreatedBy.Should().Be("alice-sub");
        stored.CreatedByBatchId.Should().Be(job.Id);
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
        var stored = StoredPseudonym("emptyNamespace", "value");
        stored.CreatedBy.Should().Be("alice-sub");
        stored.CreatedByBatchId.Should().Be(job.Id);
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
            new ClaimsPrincipal(),
            CancellationToken.None
        );

        page.Items.Single().CreatedBy.Should().Be("service-account:etl");
    }

    [Fact]
    public async Task RecordAsync_WhenTheNameChanges_ShouldStoreTheNewName()
    {
        var directory = CreatePrincipalDirectory();
        await directory.RecordAsync(User("alice-sub", "alice"), CancellationToken.None);

        await directory.RecordAsync(User("alice-sub", "alice.renamed"), CancellationToken.None);

        var names = await directory.GetDisplayNamesAsync(["alice-sub"], CancellationToken.None);
        names["alice-sub"].Should().Be("alice.renamed");
    }

    [Fact]
    public async Task RecordAsync_WithoutASubject_ShouldStoreNothing()
    {
        var directory = CreatePrincipalDirectory();

        await directory.RecordAsync(new ClaimsPrincipal(), CancellationToken.None);

        InMemoryPseudonymContext.Principals.Should().BeEmpty();
    }
}
