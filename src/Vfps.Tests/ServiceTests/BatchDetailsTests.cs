using System.Security.Claims;
using Amazon.S3;
using FakeItEasy;
using Hangfire;
using Microsoft.Extensions.Options;
using Vfps.Config;
using Vfps.Data.Models;

namespace Vfps.Tests.ServiceTests;

/// <summary>
/// Deleting a batch only hides it, and <see cref="PseudonymizationJobAppService.GetDetailsAsync"/>
/// - the batch page - shows it afterwards: in full to its creator and admins, as a summary to
/// anyone who can read a namespace it worked on.
/// </summary>
public class BatchDetailsTests : ServiceTestBase
{
    private static readonly AuthorizationConfig AuthEnabled = new()
    {
        IsEnabled = true,
        AdminRoles = ["admin"],
    };

    private PseudonymizationJobAppService CreateSut(params NamespaceAccessGrant[] grants) =>
        new(
            new PseudonymizationJobRepository(ContextFactory),
            CreatePermissionChecker(AuthEnabled, grants),
            A.Fake<IAmazonS3>(),
            A.Fake<IBackgroundJobClient>(),
            Options.Create(new S3Config { Bucket = "test-bucket" }),
            CreatePrincipalDirectory()
        );

    private static ClaimsPrincipal User(
        string subject,
        string? preferredUsername = null,
        params string[] roles
    )
    {
        var claims = roles.Select(r => new Claim("roles", r)).Append(new Claim("sub", subject));
        if (preferredUsername is not null)
        {
            claims = claims.Append(new Claim("preferred_username", preferredUsername));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private async Task<PseudonymizationJob> SeedAsync(
        string createdBy = "alice-sub",
        PseudonymizationJobStatus status = PseudonymizationJobStatus.Completed,
        ColumnMapping? mapping = null
    )
    {
        var now = DateTimeOffset.UtcNow;
        var job = new PseudonymizationJob
        {
            Id = Guid.NewGuid(),
            Status = status,
            CreatedBy = createdBy,
            OriginalFileName = "patients.csv",
            ColumnMappings =
            [
                mapping
                    ?? new ColumnMapping { SourceColumn = "id", Namespace = "existingNamespace" },
            ],
            ErrorMessage = status == PseudonymizationJobStatus.Failed ? "row 3 broke" : null,
            CreatedAt = now,
            LastUpdatedAt = now,
        };
        InMemoryPseudonymContext.PseudonymizationJobs.Add(job);
        await InMemoryPseudonymContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        InMemoryPseudonymContext.ChangeTracker.Clear();
        return job;
    }

    [Fact]
    public async Task GetDetailsAsync_ForTheCreator_ShouldShowEverythingAndTheirName()
    {
        var sut = CreateSut();
        var alice = User("alice-sub", "alice");
        await CreatePrincipalDirectory().RecordAsync(alice, CancellationToken.None);
        var job = await SeedAsync();

        var details = await sut.GetDetailsAsync(job.Id, alice, CancellationToken.None);

        details.Full.Should().NotBeNull();
        details.CreatedByName.Should().Be("alice");
        details.Namespaces.Should().Equal("existingNamespace");
        details.CanDownload.Should().BeTrue();
    }

    [Fact]
    public async Task GetDetailsAsync_ForAnAdmin_ShouldShowEverything()
    {
        var sut = CreateSut();
        var job = await SeedAsync();

        var details = await sut.GetDetailsAsync(
            job.Id,
            User("root-sub", roles: "admin"),
            CancellationToken.None
        );

        details.Full.Should().NotBeNull();
    }

    [Fact]
    public async Task GetDetailsAsync_ForAReaderOfItsNamespace_ShouldShowTheSummaryOnly()
    {
        var sut = CreateSut(Grants.ForRole("existingNamespace", "reader", read: true));
        var job = await SeedAsync(status: PseudonymizationJobStatus.Failed);

        var details = await sut.GetDetailsAsync(
            job.Id,
            User("bob-sub", roles: "reader"),
            CancellationToken.None
        );

        details.Full.Should().BeNull();
        details.CanDownload.Should().BeFalse();
        // Shown as the subject: alice never had a name recorded.
        details.CreatedByName.Should().Be("alice-sub");
        details.OriginalFileName.Should().Be("patients.csv");
    }

    [Fact]
    public async Task GetDetailsAsync_WithoutAccessToItsNamespaces_ShouldBeForbidden()
    {
        var sut = CreateSut(Grants.ForRole("emptyNamespace", "reader", read: true));
        var job = await SeedAsync();

        var act = () =>
            sut.GetDetailsAsync(job.Id, User("bob-sub", roles: "reader"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetDetailsAsync_ForANamespaceColumnImport_ShouldNeedReadAccessToEveryNamespace()
    {
        var mapping = new ColumnMapping
        {
            SourceColumn = "original",
            TargetColumn = "pseudonym",
            Namespace = "",
            NamespaceColumn = "namespace",
        };
        var job = await SeedAsync(mapping: mapping);

        var oneNamespaceReader = () =>
            CreateSut(Grants.ForRole("existingNamespace", "reader", read: true))
                .GetDetailsAsync(job.Id, User("bob-sub", roles: "reader"), CancellationToken.None);
        await oneNamespaceReader.Should().ThrowAsync<ForbiddenException>();

        var everyNamespaceReader = await CreateSut(Grants.ForRole(null, "reader", read: true))
            .GetDetailsAsync(job.Id, User("bob-sub", roles: "reader"), CancellationToken.None);
        everyNamespaceReader.Full.Should().BeNull();
        everyNamespaceReader.Namespaces.Should().BeEmpty();
    }

    [Fact]
    public async Task GetDetailsAsync_ForAnUnknownBatch_ShouldThrowNotFound()
    {
        var act = () =>
            CreateSut().GetDetailsAsync(Guid.NewGuid(), User("alice-sub"), CancellationToken.None);

        await act.Should().ThrowAsync<PseudonymizationJobNotFoundException>();
    }

    [Fact]
    public async Task DeleteAsync_ShouldHideTheBatchButKeepItsPage()
    {
        var sut = CreateSut();
        var alice = User("alice-sub", "alice");
        var job = await SeedAsync(status: PseudonymizationJobStatus.Failed);

        await sut.DeleteAsync(job.Id, alice, CancellationToken.None);

        (await sut.ListAsync(alice, CancellationToken.None)).Should().BeEmpty();
        var get = () => sut.GetAsync(job.Id, alice, CancellationToken.None);
        await get.Should().ThrowAsync<PseudonymizationJobNotFoundException>();
        var deleteAgain = () => sut.DeleteAsync(job.Id, alice, CancellationToken.None);
        await deleteAgain.Should().ThrowAsync<PseudonymizationJobNotFoundException>();

        var details = await sut.GetDetailsAsync(job.Id, alice, CancellationToken.None);
        details.DeletedAt.Should().NotBeNull();
        details.DeletedByName.Should().Be("alice");
        details.CanDownload.Should().BeFalse();
        // Cleared on delete: it can quote the input.
        details.Full!.ErrorMessage.Should().BeNull();
    }
}
