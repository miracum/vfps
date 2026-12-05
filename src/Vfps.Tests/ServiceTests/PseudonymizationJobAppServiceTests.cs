using System.Security.Claims;
using Amazon.S3;
using Amazon.S3.Model;
using FakeItEasy;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Extensions.Options;
using Vfps.Config;
using Vfps.CsvProcessing;
using Vfps.Data.Models;

namespace Vfps.Tests.ServiceTests;

public class PseudonymizationJobAppServiceTests : ServiceTestBase
{
    private const string Bucket = "test-bucket";

    private static ClaimsPrincipal UserWithRoles(params string[] roles) =>
        new(new ClaimsIdentity(roles.Select(r => new Claim("roles", r))));

    // "sub", not ClaimTypes.NameIdentifier - Program.cs sets MapInboundClaims = false on both
    // the OIDC and JWT bearer handlers, so a real token's short "sub" claim name survives
    // unmapped, matching what GetSubject()/ClaimsPrincipalExtensions actually reads.
    private static ClaimsPrincipal UserWithSubject(string subject, params string[] roles) =>
        new(
            new ClaimsIdentity(
                roles.Select(r => new Claim("roles", r)).Append(new Claim("sub", subject))
            )
        );

    private (
        PseudonymizationJobAppService Sut,
        PseudonymizationJobRepository Repository,
        IAmazonS3 S3,
        IBackgroundJobClient BackgroundJobClient
    ) CreateSut(AuthorizationConfig? config = null, params NamespaceAccessGrant[] grants)
    {
        var repository = new PseudonymizationJobRepository(ContextFactory);
        var s3 = A.Fake<IAmazonS3>();
        A.CallTo(() => s3.GetPreSignedURLAsync(A<GetPreSignedUrlRequest>._))
            .Returns("https://example.invalid/presigned");
        A.CallTo(() => s3.GetObjectMetadataAsync(Bucket, A<string>._, A<CancellationToken>._))
            .Returns(new GetObjectMetadataResponse { ContentLength = 1234 });

        var backgroundJobClient = A.Fake<IBackgroundJobClient>();
        A.CallTo(() => backgroundJobClient.Create(A<Job>._, A<IState>._))
            .Returns("hangfire-job-id");

        var sut = new PseudonymizationJobAppService(
            repository,
            CreatePermissionChecker(config, grants),
            s3,
            backgroundJobClient,
            Options.Create(new S3Config { Bucket = Bucket }),
            A.Fake<IPrincipalDirectory>()
        );

        return (sut, repository, s3, backgroundJobClient);
    }

    [Fact]
    public async Task CreateJobAsync_WithAPseudonymizeMode_ShouldStoreItOnTheJob()
    {
        var (sut, repository, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            PseudonymizationJobDirection.Pseudonymize,
            PseudonymizeMode: PseudonymizeMode.FailIfMissing
        );

        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("creator"),
            CancellationToken.None
        );

        var stored = await repository.FindAsync(job.Id, CancellationToken.None);
        stored!.PseudonymizeMode.Should().Be(PseudonymizeMode.FailIfMissing);
    }

    [Fact]
    public async Task CreateJobAsync_WithoutAPseudonymizeMode_ShouldDefaultToCreateIfMissing()
    {
        // Today's behavior for every job submitted without thinking about the question.
        var (sut, repository, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );

        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("creator"),
            CancellationToken.None
        );

        var stored = await repository.FindAsync(job.Id, CancellationToken.None);
        stored!.PseudonymizeMode.Should().Be(PseudonymizeMode.CreateIfMissing);
    }

    [Fact]
    public async Task CreateJobAsync_WithReplaceIfMissing_ShouldStoreTheReplacementOnTheJob()
    {
        var (sut, repository, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            PseudonymizationJobDirection.Pseudonymize,
            PseudonymizeMode: PseudonymizeMode.ReplaceIfMissing,
            UnresolvedValueReplacement: "UNKNOWN"
        );

        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("creator"),
            CancellationToken.None
        );

        var stored = await repository.FindAsync(job.Id, CancellationToken.None);
        stored!.PseudonymizeMode.Should().Be(PseudonymizeMode.ReplaceIfMissing);
        stored.UnresolvedValueReplacement.Should().Be("UNKNOWN");
    }

    [Fact]
    public async Task CreateJobAsync_WithReplaceIfMissingAndNoReplacement_ShouldDefaultToEmpty()
    {
        var (sut, repository, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            PseudonymizationJobDirection.Pseudonymize,
            PseudonymizeMode: PseudonymizeMode.ReplaceIfMissing
        );

        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("creator"),
            CancellationToken.None
        );

        var stored = await repository.FindAsync(job.Id, CancellationToken.None);
        stored!.UnresolvedValueReplacement.Should().BeEmpty();
    }

    [Theory]
    [InlineData(PseudonymizeMode.CreateIfMissing)]
    [InlineData(PseudonymizeMode.FailIfMissing)]
    [InlineData(PseudonymizeMode.KeepIfMissing)]
    public async Task CreateJobAsync_WithAReplacementOnAnotherMode_ShouldThrow(
        PseudonymizeMode mode
    )
    {
        var (sut, _, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            PseudonymizationJobDirection.Pseudonymize,
            PseudonymizeMode: mode,
            UnresolvedValueReplacement: "UNKNOWN"
        );

        var act = () =>
            sut.CreateJobAsync(request, UserWithSubject("creator"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidArgumentException>();
    }

    [Theory]
    [InlineData(PseudonymizationJobDirection.Depseudonymize)]
    [InlineData(PseudonymizationJobDirection.Import)]
    public async Task CreateJobAsync_WithAPseudonymizeModeOnAnotherDirection_ShouldThrow(
        PseudonymizationJobDirection direction
    )
    {
        // Rejected rather than ignored: a caller asking for "never create a pseudonym" on a job
        // that was never going to create one is confused about what it is submitting, and
        // silently handing back the default would leave that confusion in place.
        var (sut, _, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [
                new ColumnMapping
                {
                    SourceColumn = "col1",
                    TargetColumn = "col2",
                    Namespace = "existingNamespace",
                },
            ],
            direction,
            PseudonymizeMode: PseudonymizeMode.FailIfMissing
        );

        var act = () =>
            sut.CreateJobAsync(request, UserWithSubject("creator"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidArgumentException>();
    }

    [Theory]
    [InlineData("||")]
    [InlineData("§")]
    [InlineData("")]
    public async Task CreateJobAsync_WithADelimiterCsvHelperCannotUse_ShouldThrowBeforeCreatingAJob(
        string delimiter
    )
    {
        var (sut, repository, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            delimiter,
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            PseudonymizationJobDirection.Pseudonymize
        );

        var act = () =>
            sut.CreateJobAsync(request, UserWithSubject("creator"), CancellationToken.None);

        // InvalidOperationException specifically: it is what the job form shows to the person.
        await act.Should()
            .ThrowAsync<InvalidArgumentException>()
            .WithMessage("*single ASCII character*");
    }

    [Fact]
    public async Task CreateExportJobAsync_WithADelimiterCsvHelperCannotUse_ShouldThrow()
    {
        var (sut, _, _, _) = CreateSut();

        var act = () =>
            sut.CreateExportJobAsync(
                new CreateCsvExportJobRequest("existingNamespace", Delimiter: "||"),
                UserWithSubject("creator"),
                CancellationToken.None
            );

        await act.Should()
            .ThrowAsync<InvalidArgumentException>()
            .WithMessage("*single ASCII character*");
    }

    [Fact]
    public async Task CreateJobAsync_WithoutWriteAccessToNamespace_ShouldThrowForbidden()
    {
        var (sut, _, _, _) = CreateSut(new AuthorizationConfig { IsEnabled = true });

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );

        var act = () => sut.CreateJobAsync(request, UserWithRoles(), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CreateJobAsync_WithAConfiguredObjectKeyPrefix_ShouldStoreTheInputUnderIt()
    {
        var sut = new PseudonymizationJobAppService(
            new PseudonymizationJobRepository(ContextFactory),
            CreatePermissionChecker(),
            A.Fake<IAmazonS3>(),
            A.Fake<IBackgroundJobClient>(),
            Options.Create(new S3Config { Bucket = Bucket, ObjectKeyPrefix = "/vfps/batches" }),
            A.Fake<IPrincipalDirectory>()
        );

        var (job, _) = await sut.CreateJobAsync(
            new CreateCsvJobRequest(
                CsvFileEncoding.Utf8,
                ",",
                true,
                [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
            ),
            UserWithSubject("creator"),
            CancellationToken.None
        );

        job.InputObjectKey.Should().Be($"vfps/batches/{job.Id}/input.csv");
    }

    [Fact]
    public async Task CreateJobAsync_WithWriteAccess_ShouldCreateJobAndReturnPresignedUrl()
    {
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-write", write: true)
        );

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );

        var (job, uploadUrl) = await sut.CreateJobAsync(
            request,
            UserWithRoles("can-write"),
            CancellationToken.None
        );

        job.Status.Should().Be(PseudonymizationJobStatus.AwaitingUpload);
        job.Direction.Should().Be(PseudonymizationJobDirection.Pseudonymize);
        job.InputObjectKey.Should().Contain(job.Id.ToString());
        uploadUrl.Url.Should().Be("https://example.invalid/presigned");
    }

    [Fact]
    public async Task CreateJobAsync_WithOriginalFileName_ShouldStoreItOnTheJob()
    {
        var (sut, _, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            OriginalFileName: "patients_2026.csv"
        );

        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );

        job.OriginalFileName.Should().Be("patients_2026.csv");
    }

    [Fact]
    public async Task CreateJobAsync_WithoutOriginalFileName_ShouldStoreNull()
    {
        var (sut, _, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );

        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );

        job.OriginalFileName.Should().BeNull();
    }

    [Fact]
    public async Task CreateJobAsync_DepseudonymizeWithWriteAccessButNotReverseLookupAccess_ShouldThrowForbidden()
    {
        // Depseudonymize reveals original values, so it must be gated on reverse-lookup access,
        // not write access - even though write access alone is enough for a Pseudonymize job.
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-write", write: true)
        );

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            PseudonymizationJobDirection.Depseudonymize
        );

        var act = () =>
            sut.CreateJobAsync(request, UserWithRoles("can-write"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CreateJobAsync_DepseudonymizeWithReverseLookupAccess_ShouldCreateJob()
    {
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-reverse-lookup", reverseLookup: true)
        );

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            PseudonymizationJobDirection.Depseudonymize
        );

        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithRoles("can-reverse-lookup"),
            CancellationToken.None
        );

        job.Direction.Should().Be(PseudonymizationJobDirection.Depseudonymize);
    }

    [Fact]
    public async Task GetAsync_AsNonCreatorNonAdmin_ShouldThrowForbidden()
    {
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-write", write: true)
        );

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice", "can-write"),
            CancellationToken.None
        );

        var act = () =>
            sut.GetAsync(job.Id, UserWithSubject("bob", "can-write"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    // Authenticated, unlike the helpers above (an authentication type is what makes a
    // ClaimsIdentity authenticated), and carrying no "sub" - what an identity provider that
    // leaves "sub" out of its access tokens produces.
    private static ClaimsPrincipal AuthenticatedUserWithoutSubject(params string[] roles) =>
        new(new ClaimsIdentity(roles.Select(r => new Claim("roles", r)), "Bearer"));

    [Fact]
    public async Task CreateJobAsync_AsAnAuthenticatedCallerWithoutASub_ShouldThrowForbidden()
    {
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "writer", write: true)
        );

        var act = () =>
            sut.CreateJobAsync(
                JobIn("existingNamespace"),
                AuthenticatedUserWithoutSubject("writer"),
                CancellationToken.None
            );

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CancelAsync_AsAnAuthenticatedCallerWithoutASub_ShouldNotOwnAnAnonymousJob()
    {
        // A batch recorded under the "anonymous" fallback - as every batch is while authorization
        // is off - must not become the property of every sub-less caller once it is on.
        var (authorizationOff, _, _, _) = CreateSut();
        var (job, _) = await authorizationOff.CreateJobAsync(
            JobIn("existingNamespace"),
            UserWithRoles(),
            CancellationToken.None
        );
        job.CreatedBy.Should().Be("anonymous");

        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "writer", write: true)
        );

        var act = () =>
            sut.CancelAsync(
                job.Id,
                AuthenticatedUserWithoutSubject("writer"),
                CancellationToken.None
            );

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CreateJobAsync_WithAuthorizationOff_ShouldStillRecordUnauthenticatedCallersAsAnonymous()
    {
        // The shared owner is intended here: with authorization off the whole app is open.
        var (sut, _, _, _) = CreateSut();

        var (job, _) = await sut.CreateJobAsync(
            JobIn("existingNamespace"),
            UserWithRoles(),
            CancellationToken.None
        );

        var act = () => sut.CancelAsync(job.Id, UserWithRoles(), CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task ListAsync_AsNonAdmin_ShouldOnlyReturnOwnJobs()
    {
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-write", write: true)
        );

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        await sut.CreateJobAsync(
            request,
            UserWithSubject("alice", "can-write"),
            CancellationToken.None
        );
        await sut.CreateJobAsync(
            request,
            UserWithSubject("bob", "can-write"),
            CancellationToken.None
        );

        var result = await sut.ListAsync(
            UserWithSubject("alice", "can-write"),
            CancellationToken.None
        );

        result.Should().ContainSingle();
        result.Should().OnlyContain(j => j.CreatedBy == "alice");
    }

    [Fact]
    public async Task CancelAsync_OnAwaitingUploadJob_ShouldSetCancelledStatus()
    {
        var (sut, repository, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );

        await sut.CancelAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);

        var updated = await repository.FindAsync(job.Id, CancellationToken.None);
        updated!.Status.Should().Be(PseudonymizationJobStatus.Cancelled);
    }

    [Fact]
    public async Task ClearFinishedAsync_AsNonAdmin_ShouldOnlyDeleteOwnFinishedJobs()
    {
        var (sut, repository, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-write", write: true)
        );

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        var (aliceJob, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice", "can-write"),
            CancellationToken.None
        );
        var (bobJob, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("bob", "can-write"),
            CancellationToken.None
        );
        await sut.CancelAsync(
            aliceJob.Id,
            UserWithSubject("alice", "can-write"),
            CancellationToken.None
        );
        await sut.CancelAsync(
            bobJob.Id,
            UserWithSubject("bob", "can-write"),
            CancellationToken.None
        );

        var deletedCount = await sut.ClearFinishedAsync(
            UserWithSubject("alice", "can-write"),
            CancellationToken.None
        );

        deletedCount.Should().Be(1);
        // Soft deletes: the rows stay, marked deleted.
        (await repository.FindAsync(aliceJob.Id, CancellationToken.None))!
            .DeletedAt.Should()
            .NotBeNull();
        (await repository.FindAsync(bobJob.Id, CancellationToken.None))!
            .DeletedAt.Should()
            .BeNull();
    }

    [Fact]
    public async Task ClearFinishedAsync_AsAdmin_ShouldDeleteEveryonesFinishedJobs()
    {
        var (sut, repository, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true, AdminRoles = ["admin"] },
            Grants.ForRole("existingNamespace", "can-write", write: true)
        );

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        var (aliceJob, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice", "can-write"),
            CancellationToken.None
        );
        var (bobJob, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("bob", "can-write"),
            CancellationToken.None
        );
        await sut.CancelAsync(
            aliceJob.Id,
            UserWithSubject("alice", "can-write"),
            CancellationToken.None
        );
        await sut.CancelAsync(
            bobJob.Id,
            UserWithSubject("bob", "can-write"),
            CancellationToken.None
        );

        var deletedCount = await sut.ClearFinishedAsync(
            UserWithSubject("admin-user", "admin"),
            CancellationToken.None
        );

        deletedCount.Should().Be(2);
        (await repository.FindAsync(aliceJob.Id, CancellationToken.None))!
            .DeletedAt.Should()
            .NotBeNull();
        (await repository.FindAsync(bobJob.Id, CancellationToken.None))!
            .DeletedAt.Should()
            .NotBeNull();
    }

    [Fact]
    public async Task ClearFinishedAsync_ShouldNotDeleteJobsStillInProgress()
    {
        var (sut, repository, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );

        var deletedCount = await sut.ClearFinishedAsync(
            UserWithSubject("alice"),
            CancellationToken.None
        );

        deletedCount.Should().Be(0);
        (await repository.FindAsync(job.Id, CancellationToken.None)).Should().NotBeNull();
    }

    [Fact]
    public async Task GetDownloadUrlAsync_OnNonCompletedJob_ShouldThrow()
    {
        var (sut, _, _, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );

        var act = () =>
            sut.GetDownloadUrlAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);

        await act.Should().ThrowAsync<PseudonymizationJobStateException>();
    }

    [Fact]
    public async Task MarkUploadCompleteAsync_WithOriginalFileName_ShouldEnqueueJobWithDirectionAndFileNameLabel()
    {
        var (sut, _, _, backgroundJobClient) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            OriginalFileName: "patients_2026.csv"
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );

        Job? enqueuedJob = null;
        A.CallTo(() => backgroundJobClient.Create(A<Job>._, A<IState>._))
            .Invokes((Job j, IState _) => enqueuedJob = j)
            .Returns("hangfire-job-id");

        await sut.MarkUploadCompleteAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);

        enqueuedJob.Should().NotBeNull();
        enqueuedJob!.Args[1].Should().Be("Pseudonymize - patients_2026.csv");
    }

    [Fact]
    public async Task MarkUploadCompleteAsync_WithoutOriginalFileName_ShouldEnqueueJobWithDirectionOnlyLabel()
    {
        var (sut, _, _, backgroundJobClient) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );

        Job? enqueuedJob = null;
        A.CallTo(() => backgroundJobClient.Create(A<Job>._, A<IState>._))
            .Invokes((Job j, IState _) => enqueuedJob = j)
            .Returns("hangfire-job-id");

        await sut.MarkUploadCompleteAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);

        enqueuedJob.Should().NotBeNull();
        enqueuedJob!.Args[1].Should().Be("Pseudonymize");
    }

    // Now reachable directly over HTTP from the browser (the /batches/{id}/upload-complete
    // endpoint) rather than only from one awaited call in Batches.razor, so a retried request
    // (a flaky network between browser and server, a duplicate fetch) is a real possibility -
    // without this guard, it would enqueue the same input for processing a second time.
    [Fact]
    public async Task MarkUploadCompleteAsync_CalledTwice_ShouldEnqueueOnlyOnce()
    {
        var (sut, _, _, backgroundJobClient) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );

        await sut.MarkUploadCompleteAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);
        await sut.MarkUploadCompleteAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);

        A.CallTo(() => backgroundJobClient.Create(A<Job>._, A<IState>._))
            .MustHaveHappenedOnceExactly();
    }

    // The overlapping version of the test above, which its status check alone can't pass: two
    // requests - say a retried POST that landed on another replica - both read AwaitingUpload
    // before either has written anything. The S3 existence check sits between that read and the
    // write, so that is where the first request is held until the second has also passed the read.
    [Fact]
    public async Task MarkUploadCompleteAsync_CalledConcurrently_ShouldEnqueueOnlyOnce()
    {
        var (sut, _, s3, backgroundJobClient) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );

        var arrivals = 0;
        var secondPassedTheCheck = new TaskCompletionSource();
        A.CallTo(() => s3.GetObjectMetadataAsync(Bucket, A<string>._, A<CancellationToken>._))
            .ReturnsLazily(async () =>
            {
                if (Interlocked.Increment(ref arrivals) == 1)
                {
                    await secondPassedTheCheck.Task;
                }
                else
                {
                    secondPassedTheCheck.SetResult();
                }

                return new GetObjectMetadataResponse { ContentLength = 1234 };
            });

        var first = sut.MarkUploadCompleteAsync(
            job.Id,
            UserWithSubject("alice"),
            CancellationToken.None
        );
        var second = sut.MarkUploadCompleteAsync(
            job.Id,
            UserWithSubject("alice"),
            CancellationToken.None
        );
        await Task.WhenAll(first, second);

        arrivals.Should().Be(2, "both requests must have got past the status check");
        A.CallTo(() => backgroundJobClient.Create(A<Job>._, A<IState>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task CancelAsync_WhenTheJobFinishesBeforeTheCancelIsWritten_ShouldLeaveItsHangfireJobAlone()
    {
        // The job still read as Running, but it finished before the cancel's own write - which
        // then matches nothing. Its outcome stands, and so does its Hangfire job.
        var repository = A.Fake<IPseudonymizationJobRepository>();
        var job = new PseudonymizationJob
        {
            Id = Guid.NewGuid(),
            Status = PseudonymizationJobStatus.Running,
            CreatedBy = "alice",
            HangfireJobId = "hangfire-job-id",
        };
        A.CallTo(() => repository.FindAsync(job.Id, A<CancellationToken>._)).Returns(job);
        A.CallTo(() => repository.MarkCancelledAsync(job.Id, A<CancellationToken>._))
            .Returns(false);
        var backgroundJobClient = A.Fake<IBackgroundJobClient>();
        var sut = new PseudonymizationJobAppService(
            repository,
            CreatePermissionChecker(),
            A.Fake<IAmazonS3>(),
            backgroundJobClient,
            Options.Create(new S3Config { Bucket = Bucket }),
            A.Fake<IPrincipalDirectory>()
        );

        await sut.CancelAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);

        A.CallTo(() => backgroundJobClient.ChangeState(A<string>._, A<IState>._, A<string>._))
            .MustNotHaveHappened();
        A.CallTo(() =>
                repository.UpdateStatusAsync(
                    A<Guid>._,
                    A<PseudonymizationJobStatus>._,
                    A<string>._,
                    A<CancellationToken>._
                )
            )
            .MustNotHaveHappened();
    }

    [Fact]
    public async Task GetDownloadUrlAsync_WithPseudonymizeDirection_ShouldNameFileAfterInputPlusSuffix()
    {
        var (sut, repository, s3, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            OriginalFileName: "patients_2026.csv"
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );
        await repository.MarkRunningAsync(job.Id, CancellationToken.None);
        await repository.CompleteAsync(job.Id, "csv-jobs/output.csv", 10, CancellationToken.None);

        GetPreSignedUrlRequest? presignedRequest = null;
        A.CallTo(() => s3.GetPreSignedURLAsync(A<GetPreSignedUrlRequest>._))
            .Invokes((GetPreSignedUrlRequest r) => presignedRequest = r)
            .Returns("https://example.invalid/presigned");

        await sut.GetDownloadUrlAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);

        presignedRequest.Should().NotBeNull();
        presignedRequest!
            .ResponseHeaderOverrides.ContentDisposition.Should()
            .Contain("patients_2026-pseudonymized.csv");
    }

    [Fact]
    public async Task GetDownloadUrlAsync_WithDepseudonymizeDirection_ShouldNameFileAfterInputPlusSuffix()
    {
        var (sut, repository, s3, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-reverse-lookup", reverseLookup: true)
        );

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }],
            PseudonymizationJobDirection.Depseudonymize,
            OriginalFileName: "patients_2026.csv"
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithRoles("can-reverse-lookup"),
            CancellationToken.None
        );
        await repository.MarkRunningAsync(job.Id, CancellationToken.None);
        await repository.CompleteAsync(job.Id, "csv-jobs/output.csv", 10, CancellationToken.None);

        GetPreSignedUrlRequest? presignedRequest = null;
        A.CallTo(() => s3.GetPreSignedURLAsync(A<GetPreSignedUrlRequest>._))
            .Invokes((GetPreSignedUrlRequest r) => presignedRequest = r)
            .Returns("https://example.invalid/presigned");

        await sut.GetDownloadUrlAsync(
            job.Id,
            UserWithRoles("can-reverse-lookup"),
            CancellationToken.None
        );

        presignedRequest.Should().NotBeNull();
        presignedRequest!
            .ResponseHeaderOverrides.ContentDisposition.Should()
            .Contain("patients_2026-de-pseudonymized.csv");
    }

    [Fact]
    public async Task GetDownloadUrlAsync_WithoutOriginalFileName_ShouldFallBackToJobId()
    {
        var (sut, repository, s3, _) = CreateSut();

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = "existingNamespace" }]
        );
        var (job, _) = await sut.CreateJobAsync(
            request,
            UserWithSubject("alice"),
            CancellationToken.None
        );
        await repository.MarkRunningAsync(job.Id, CancellationToken.None);
        await repository.CompleteAsync(job.Id, "csv-jobs/output.csv", 10, CancellationToken.None);

        GetPreSignedUrlRequest? presignedRequest = null;
        A.CallTo(() => s3.GetPreSignedURLAsync(A<GetPreSignedUrlRequest>._))
            .Invokes((GetPreSignedUrlRequest r) => presignedRequest = r)
            .Returns("https://example.invalid/presigned");

        await sut.GetDownloadUrlAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);

        presignedRequest.Should().NotBeNull();
        presignedRequest!
            .ResponseHeaderOverrides.ContentDisposition.Should()
            .Contain($"{job.Id}-pseudonymized.csv");
    }

    // --- access is re-checked on every operation, not just at creation -----------------------

    private static CreateCsvJobRequest JobIn(
        string namespaceName,
        PseudonymizationJobDirection direction = PseudonymizationJobDirection.Pseudonymize
    ) =>
        new(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [new ColumnMapping { SourceColumn = "col1", Namespace = namespaceName }],
            direction
        );

    [Fact]
    public async Task GetDownloadUrlAsync_AfterTheCallersGrantWasRevoked_ShouldThrowForbidden()
    {
        var authorizationOn = new AuthorizationConfig { IsEnabled = true };
        var (sut, repository, _, _) = CreateSut(
            authorizationOn,
            Grants.ForRole("existingNamespace", "writer", write: true)
        );
        var alice = UserWithSubject("alice", "writer");

        var (job, _) = await sut.CreateJobAsync(
            JobIn("existingNamespace"),
            alice,
            CancellationToken.None
        );
        await repository.MarkRunningAsync(job.Id, CancellationToken.None);
        await repository.CompleteAsync(job.Id, "csv-jobs/output.csv", 10, CancellationToken.None);

        // Her own job, on the same data - but the grant that let her run it is gone. Without the
        // re-check she could keep minting presigned URLs for its output until the bucket's
        // retention rule expired the object.
        var (afterRevocation, _, _, _) = CreateSut(authorizationOn);

        var act = () => afterRevocation.GetDownloadUrlAsync(job.Id, alice, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetDownloadUrlAsync_WhileTheGrantStillHolds_ShouldReturnTheUrl()
    {
        var (sut, repository, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "writer", write: true)
        );
        var alice = UserWithSubject("alice", "writer");

        var (job, _) = await sut.CreateJobAsync(
            JobIn("existingNamespace"),
            alice,
            CancellationToken.None
        );
        await repository.MarkRunningAsync(job.Id, CancellationToken.None);
        await repository.CompleteAsync(job.Id, "csv-jobs/output.csv", 10, CancellationToken.None);

        var url = await sut.GetDownloadUrlAsync(job.Id, alice, CancellationToken.None);

        url.Url.Should().Be("https://example.invalid/presigned");
    }

    // De-pseudonymization output is the original values, so losing reverse-lookup access has to
    // close the download even though write access (which the caller keeps here) once created it.
    [Fact]
    public async Task GetDownloadUrlAsync_AfterReverseLookupAccessWasRevoked_ShouldThrowForbidden()
    {
        var authorizationOn = new AuthorizationConfig { IsEnabled = true };
        var (sut, repository, _, _) = CreateSut(
            authorizationOn,
            Grants.ForRole("existingNamespace", "analyst", write: true, reverseLookup: true)
        );
        var alice = UserWithSubject("alice", "analyst");

        var (job, _) = await sut.CreateJobAsync(
            JobIn("existingNamespace", PseudonymizationJobDirection.Depseudonymize),
            alice,
            CancellationToken.None
        );
        await repository.MarkRunningAsync(job.Id, CancellationToken.None);
        await repository.CompleteAsync(job.Id, "csv-jobs/output.csv", 10, CancellationToken.None);

        var (afterRevocation, _, _, _) = CreateSut(
            authorizationOn,
            Grants.ForRole("existingNamespace", "analyst", write: true)
        );

        var act = () => afterRevocation.GetDownloadUrlAsync(job.Id, alice, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task MarkUploadCompleteAsync_AfterTheCallersGrantWasRevoked_ShouldNotEnqueueTheJob()
    {
        var authorizationOn = new AuthorizationConfig { IsEnabled = true };
        var (sut, _, _, _) = CreateSut(
            authorizationOn,
            Grants.ForRole("existingNamespace", "writer", write: true)
        );
        var alice = UserWithSubject("alice", "writer");

        var (job, _) = await sut.CreateJobAsync(
            JobIn("existingNamespace"),
            alice,
            CancellationToken.None
        );

        // Revoked while the upload was in flight - for a large file, a long window.
        var (afterRevocation, _, _, backgroundJobClient) = CreateSut(authorizationOn);

        var act = () =>
            afterRevocation.MarkUploadCompleteAsync(job.Id, alice, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
        A.CallTo(() => backgroundJobClient.Create(A<Job>._, A<IState>._)).MustNotHaveHappened();
    }

    // Deliberately not re-checked: a row showing your own job's file name, status and counts is
    // not access to the data, and a job that vanished from the list would be a worse answer than
    // one whose download is refused.
    [Fact]
    public async Task ListAsync_AfterTheCallersGrantWasRevoked_ShouldStillListTheirOwnJob()
    {
        var authorizationOn = new AuthorizationConfig { IsEnabled = true };
        var (sut, _, _, _) = CreateSut(
            authorizationOn,
            Grants.ForRole("existingNamespace", "writer", write: true)
        );
        var alice = UserWithSubject("alice", "writer");

        var (job, _) = await sut.CreateJobAsync(
            JobIn("existingNamespace"),
            alice,
            CancellationToken.None
        );

        var (afterRevocation, _, _, _) = CreateSut(authorizationOn);
        var jobs = await afterRevocation.ListAsync(alice, CancellationToken.None);

        jobs.Should().ContainSingle(j => j.Id == job.Id);
    }

    // --- Import / Export ---------------------------------------------------------------------

    [Fact]
    public async Task CreateJobAsync_WithImportDirectionAndWriteAccess_ShouldCreateTheJob()
    {
        // An import only ever stores pairs the caller already holds, so write access is the bar -
        // the same as Pseudonymize, not the higher one Depseudonymize/Export need.
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-write", write: true)
        );

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [
                new ColumnMapping
                {
                    SourceColumn = CsvNamespaceColumns.OriginalValue,
                    TargetColumn = CsvNamespaceColumns.PseudonymValue,
                    Namespace = "existingNamespace",
                },
            ],
            PseudonymizationJobDirection.Import
        );

        var (job, uploadUrl) = await sut.CreateJobAsync(
            request,
            UserWithRoles("can-write"),
            CancellationToken.None
        );

        job.Direction.Should().Be(PseudonymizationJobDirection.Import);
        job.Status.Should().Be(PseudonymizationJobStatus.AwaitingUpload);
        job.InputObjectKey.Should().Contain(job.Id.ToString());
        uploadUrl.Url.Should().Be("https://example.invalid/presigned");
    }

    [Fact]
    public async Task CreateJobAsync_WithImportDirectionAndNoWriteAccess_ShouldThrowForbidden()
    {
        var (sut, _, _, _) = CreateSut(new AuthorizationConfig { IsEnabled = true });

        var request = new CreateCsvJobRequest(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [
                new ColumnMapping
                {
                    SourceColumn = CsvNamespaceColumns.OriginalValue,
                    TargetColumn = CsvNamespaceColumns.PseudonymValue,
                    Namespace = "existingNamespace",
                },
            ],
            PseudonymizationJobDirection.Import
        );

        var act = () => sut.CreateJobAsync(request, UserWithRoles(), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CreateExportJobAsync_WithReverseLookupAccess_ShouldQueueAndEnqueueItImmediately()
    {
        var (sut, _, _, backgroundJobClient) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-reverse-lookup", reverseLookup: true)
        );

        var job = await sut.CreateExportJobAsync(
            new CreateCsvExportJobRequest("existingNamespace"),
            UserWithRoles("can-reverse-lookup"),
            CancellationToken.None
        );

        // No upload to wait for, so it never passes through AwaitingUpload at all.
        job.Status.Should().Be(PseudonymizationJobStatus.Queued);
        job.Direction.Should().Be(PseudonymizationJobDirection.Export);
        job.InputObjectKey.Should().BeNull();
        job.HasHeaderRow.Should().BeTrue();
        job.ColumnMappings.Should().ContainSingle();
        job.ColumnMappings[0].Namespace.Should().Be("existingNamespace");
        job.ColumnMappings[0].SourceColumn.Should().Be(CsvNamespaceColumns.OriginalValue);
        job.ColumnMappings[0].TargetColumn.Should().Be(CsvNamespaceColumns.PseudonymValue);
        A.CallTo(() => backgroundJobClient.Create(A<Job>._, A<IState>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task CreateExportJobAsync_WithWriteAccessOnly_ShouldThrowForbidden()
    {
        // An export is a bulk reverse lookup of the whole namespace - write access is not enough,
        // exactly as it isn't for a de-pseudonymization job.
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-write", write: true)
        );

        var act = () =>
            sut.CreateExportJobAsync(
                new CreateCsvExportJobRequest("existingNamespace"),
                UserWithRoles("can-write"),
                CancellationToken.None
            );

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CreateExportJobAsync_ShouldLabelTheHangfireJobWithTheNamespace()
    {
        // An export has no file name, so the Hangfire dashboard would otherwise show nothing
        // identifying at all.
        var (sut, _, _, backgroundJobClient) = CreateSut();
        Job? enqueuedJob = null;
        A.CallTo(() => backgroundJobClient.Create(A<Job>._, A<IState>._))
            .Invokes((Job j, IState _) => enqueuedJob = j)
            .Returns("hangfire-job-id");

        await sut.CreateExportJobAsync(
            new CreateCsvExportJobRequest("existingNamespace"),
            UserWithSubject("alice"),
            CancellationToken.None
        );

        enqueuedJob.Should().NotBeNull();
        enqueuedJob!.Args[1].Should().Be("Export - existingNamespace");
    }

    [Fact]
    public async Task GetDownloadUrlAsync_WithExportDirection_ShouldNameFileAfterTheNamespace()
    {
        var (sut, repository, s3, _) = CreateSut();

        var job = await sut.CreateExportJobAsync(
            new CreateCsvExportJobRequest("existingNamespace"),
            UserWithSubject("alice"),
            CancellationToken.None
        );
        await repository.MarkRunningAsync(job.Id, CancellationToken.None);
        await repository.CompleteAsync(job.Id, "csv-jobs/output.csv", 10, CancellationToken.None);

        GetPreSignedUrlRequest? presignedRequest = null;
        A.CallTo(() => s3.GetPreSignedURLAsync(A<GetPreSignedUrlRequest>._))
            .Invokes((GetPreSignedUrlRequest r) => presignedRequest = r)
            .Returns("https://example.invalid/presigned");

        await sut.GetDownloadUrlAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);

        presignedRequest.Should().NotBeNull();
        presignedRequest!
            .ResponseHeaderOverrides.ContentDisposition.Should()
            .Contain("existingNamespace-export.csv");
    }

    [Fact]
    public async Task GetDownloadUrlAsync_WithImportDirection_ShouldNameFileAfterTheReport()
    {
        // The download is the per-row outcome report, not the imported data itself.
        var (sut, repository, s3, _) = CreateSut();

        var (job, _) = await sut.CreateJobAsync(
            new CreateCsvJobRequest(
                CsvFileEncoding.Utf8,
                ",",
                true,
                [
                    new ColumnMapping
                    {
                        SourceColumn = CsvNamespaceColumns.OriginalValue,
                        TargetColumn = CsvNamespaceColumns.PseudonymValue,
                        Namespace = "existingNamespace",
                    },
                ],
                PseudonymizationJobDirection.Import,
                OriginalFileName: "mapping_table.csv"
            ),
            UserWithSubject("alice"),
            CancellationToken.None
        );
        await repository.MarkRunningAsync(job.Id, CancellationToken.None);
        await repository.CompleteAsync(job.Id, "csv-jobs/output.csv", 10, CancellationToken.None);

        GetPreSignedUrlRequest? presignedRequest = null;
        A.CallTo(() => s3.GetPreSignedURLAsync(A<GetPreSignedUrlRequest>._))
            .Invokes((GetPreSignedUrlRequest r) => presignedRequest = r)
            .Returns("https://example.invalid/presigned");

        await sut.GetDownloadUrlAsync(job.Id, UserWithSubject("alice"), CancellationToken.None);

        presignedRequest.Should().NotBeNull();
        presignedRequest!
            .ResponseHeaderOverrides.ContentDisposition.Should()
            .Contain("mapping_table-import-report.csv");
    }

    // --- namespace-column imports --------------------------------------------------------------

    private static CreateCsvJobRequest NamespaceColumnImportRequest() =>
        new(
            CsvFileEncoding.Utf8,
            ",",
            true,
            [
                new ColumnMapping
                {
                    SourceColumn = CsvNamespaceColumns.OriginalValue,
                    TargetColumn = CsvNamespaceColumns.PseudonymValue,
                    // No single namespace: each row names its own.
                    Namespace = string.Empty,
                    NamespaceColumn = "namespace",
                },
            ],
            PseudonymizationJobDirection.Import
        );

    [Fact]
    public async Task CreateJobAsync_WithNamespaceColumnAndOnlyPerNamespaceWriteAccess_ShouldThrowForbidden()
    {
        // Write access to some namespaces cannot authorize a file that has not been read yet -
        // whatever it names could be outside the grant, and by the time anything knows, the
        // caller is gone and the runner has no principal to re-check against.
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-write", write: true)
        );

        var act = () =>
            sut.CreateJobAsync(
                NamespaceColumnImportRequest(),
                UserWithRoles("can-write"),
                CancellationToken.None
            );

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CreateJobAsync_WithNamespaceColumnAndGlobalWriteAccess_ShouldCreateTheJob()
    {
        // A grant made without a namespace of its own covers every namespace, including ones
        // created after it - which is exactly what a file naming its own namespaces needs.
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole(null, "can-write-anywhere", write: true)
        );

        var (job, _) = await sut.CreateJobAsync(
            NamespaceColumnImportRequest(),
            UserWithRoles("can-write-anywhere"),
            CancellationToken.None
        );

        job.Direction.Should().Be(PseudonymizationJobDirection.Import);
        job.ColumnMappings.Should().ContainSingle();
        job.ColumnMappings[0].NamespaceColumn.Should().Be("namespace");
        job.ColumnMappings[0].Namespace.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateJobAsync_WithNamespaceColumnAsAdmin_ShouldCreateTheJob()
    {
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true, AdminRoles = ["admin"] }
        );

        var (job, _) = await sut.CreateJobAsync(
            NamespaceColumnImportRequest(),
            UserWithRoles("admin"),
            CancellationToken.None
        );

        job.ColumnMappings[0].NamespaceColumn.Should().Be("namespace");
    }

    [Fact]
    public async Task GetAsync_OnANamespaceColumnJobAfterGlobalWriteWasRevoked_ShouldThrowForbidden()
    {
        // The same re-check every other direction gets: holding the grant when the job was
        // submitted must not keep the job reachable once it is gone.
        var (sut, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole(null, "can-write-anywhere", write: true)
        );
        var alice = UserWithSubject("alice", "can-write-anywhere");
        var (job, _) = await sut.CreateJobAsync(
            NamespaceColumnImportRequest(),
            alice,
            CancellationToken.None
        );

        var (afterRevocation, _, _, _) = CreateSut(
            new AuthorizationConfig { IsEnabled = true },
            Grants.ForRole("existingNamespace", "can-write-anywhere", write: true)
        );

        var act = () => afterRevocation.GetAsync(job.Id, alice, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }
}
