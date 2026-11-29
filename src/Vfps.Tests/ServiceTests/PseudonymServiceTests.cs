using Google.Protobuf;
using Grpc.Core;
using static Vfps.Tests.ServiceTests.Interception;

namespace Vfps.Tests.ServiceTests;

public class PseudonymServiceTests : ServiceTestBase
{
    private readonly Services.PseudonymService sut;

    public PseudonymServiceTests()
    {
        var namespaceRepository = new NamespaceRepository(ContextFactory);
        var pseudonymRepository = new PseudonymRepository(ContextFactory);
        sut = new Services.PseudonymService(
            CreatePseudonymAppService(namespaceRepository, pseudonymRepository)
        );
    }

    [Fact]
    public async Task Get_WithNonExistingPseudonymValue_ShouldThrowNotFoundException()
    {
        var request = new PseudonymServiceGetRequest
        {
            Namespace = "existingNamespace",
            PseudonymValue = "notExisting",
        };

        var act = () => Intercepted(sut.Get, request, TestServerCallContext.Create());

        var result = await act.Should().ThrowAsync<RpcException>();
        result.Which.StatusCode.Should().Be(StatusCode.NotFound);
    }

    [Fact]
    public async Task Get_WithExistingPseudonymValue_ShouldReturnIt()
    {
        var request = new PseudonymServiceGetRequest
        {
            Namespace = "existingNamespace",
            PseudonymValue = "existingPseudonym",
        };

        var response = await Intercepted(
            sut.Get,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        response.Pseudonym.PseudonymValue.Should().Be(request.PseudonymValue);
        response.Pseudonym.OriginalValue.Should().Be("an original value");
    }

    [Fact]
    public async Task Resolve_WithAStoredOriginalValue_ShouldReturnItsExistingPseudonym()
    {
        var request = new PseudonymServiceResolveRequest
        {
            Namespace = "existingNamespace",
            OriginalValue = "an original value",
        };

        var response = await Intercepted(
            sut.Resolve,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        response.Pseudonym.PseudonymValue.Should().Be("existingPseudonym");
        response.Pseudonyms.Should().ContainSingle();
    }

    [Fact]
    public async Task Resolve_WithAnUnknownOriginalValue_ShouldThrowNotFoundRatherThanCreateOne()
    {
        var countBefore = InMemoryPseudonymContext.Pseudonyms.Count();
        var request = new PseudonymServiceResolveRequest
        {
            Namespace = "existingNamespace",
            OriginalValue = "never stored",
        };

        var act = () => Intercepted(sut.Resolve, request, TestServerCallContext.Create());

        var result = await act.Should().ThrowAsync<RpcException>();
        result.Which.StatusCode.Should().Be(StatusCode.NotFound);

        // The difference from Create, and the reason this operation exists.
        InMemoryPseudonymContext.Pseudonyms.Count().Should().Be(countBefore);
    }

    [Fact]
    public async Task Resolve_WithAnUnknownOriginalValue_ShouldNotEchoItBackInTheTrailers()
    {
        // Get puts the pseudonym it could not find in the trailing metadata, which is safe - the
        // caller already sent it and it is not the secret. The original value is, and trailers
        // reach the caller's own logs, so this one names only the namespace.
        var request = new PseudonymServiceResolveRequest
        {
            Namespace = "existingNamespace",
            OriginalValue = "never stored",
        };

        var act = () => Intercepted(sut.Resolve, request, TestServerCallContext.Create());

        var result = await act.Should().ThrowAsync<RpcException>();
        result
            .Which.Trailers.Should()
            .NotContain(entry => entry.Value.Contains("never stored", StringComparison.Ordinal));
        result.Which.Trailers.Should().Contain(entry => entry.Key == "namespace");
    }

    [Fact]
    public async Task Resolve_WithUnknownNamespace_ShouldThrowNotFound()
    {
        var request = new PseudonymServiceResolveRequest
        {
            Namespace = "noSuchNamespace",
            OriginalValue = "an original value",
        };

        var act = () => Intercepted(sut.Resolve, request, TestServerCallContext.Create());

        var result = await act.Should().ThrowAsync<RpcException>();
        result.Which.StatusCode.Should().Be(StatusCode.NotFound);
    }

    [Fact]
    public async Task Resolve_WithBlankOriginalValue_ShouldThrowInvalidArgument()
    {
        var request = new PseudonymServiceResolveRequest
        {
            Namespace = "existingNamespace",
            OriginalValue = "   ",
        };

        var act = () => Intercepted(sut.Resolve, request, TestServerCallContext.Create());

        var result = await act.Should().ThrowAsync<RpcException>();
        result.Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task Create_ShouldSaveNewPseudonym()
    {
        var request = new PseudonymServiceCreateRequest
        {
            Namespace = "existingNamespace",
            OriginalValue = nameof(Create_ShouldSaveNewPseudonym),
        };

        var response = await Intercepted(
            sut.Create,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        response.Pseudonym.Namespace.Should().Be(request.Namespace);
        response.Pseudonym.OriginalValue.Should().Be(request.OriginalValue);
        response.Pseudonym.PseudonymValue.Should().NotBeNull(request.OriginalValue);

        InMemoryPseudonymContext
            .Pseudonyms.Should()
            .Contain(p =>
                p.OriginalValue == request.OriginalValue && p.NamespaceName == request.Namespace
            );
    }

    [Fact]
    public async Task Create_WithoutCount_ShouldPopulateBothPseudonymAndPseudonymsWithOneEntry()
    {
        var request = new PseudonymServiceCreateRequest
        {
            Namespace = "existingNamespace",
            OriginalValue = nameof(
                Create_WithoutCount_ShouldPopulateBothPseudonymAndPseudonymsWithOneEntry
            ),
        };

        var response = await Intercepted(
            sut.Create,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        response.Pseudonyms.Should().ContainSingle();
        response.Pseudonyms[0].PseudonymValue.Should().Be(response.Pseudonym.PseudonymValue);
        response.Pseudonym.SequenceNumber.Should().Be(0);
    }

    [Fact]
    public async Task Create_WithCountOnMultiPsnNamespace_ShouldPopulateFullSet()
    {
        var request = new PseudonymServiceCreateRequest
        {
            Namespace = "multiPsnNamespace",
            OriginalValue = nameof(Create_WithCountOnMultiPsnNamespace_ShouldPopulateFullSet),
            Count = 3,
        };

        var response = await Intercepted(
            sut.Create,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        response.Pseudonyms.Should().HaveCount(3);
        response.Pseudonym.PseudonymValue.Should().Be(response.Pseudonyms[0].PseudonymValue);
        response
            .Pseudonyms.Select(p => p.SequenceNumber)
            .Should()
            .BeEquivalentTo(new[] { 0, 1, 2 });
        response.Pseudonyms.Select(p => p.PseudonymValue).Distinct().Should().HaveCount(3);
    }

    [Fact]
    public async Task Create_WithCountGreaterThanOneOnOrdinaryNamespace_ShouldThrowFailedPrecondition()
    {
        var request = new PseudonymServiceCreateRequest
        {
            Namespace = "existingNamespace",
            OriginalValue = nameof(
                Create_WithCountGreaterThanOneOnOrdinaryNamespace_ShouldThrowFailedPrecondition
            ),
            Count = 2,
        };

        await sut.Invoking(async s =>
                await Intercepted(s.Create, request, TestServerCallContext.Create())
            )
            .Should()
            .ThrowAsync<RpcException>()
            .Where(e => e.StatusCode == StatusCode.FailedPrecondition);
    }

    [Fact]
    public async Task Append_OnMultiPsnNamespace_ShouldReturnOnlyTheAppendedPseudonym()
    {
        var originalValue = nameof(Append_OnMultiPsnNamespace_ShouldReturnOnlyTheAppendedPseudonym);
        var created = await Intercepted(
            sut.Create,
            new PseudonymServiceCreateRequest
            {
                Namespace = "multiPsnNamespace",
                OriginalValue = originalValue,
                Count = 2,
            },
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        var response = await Intercepted(
            sut.Append,
            new PseudonymServiceAppendRequest
            {
                Namespace = "multiPsnNamespace",
                OriginalValue = originalValue,
            },
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        response.Pseudonym.SequenceNumber.Should().Be(2);
        response.Pseudonym.OriginalValue.Should().Be(originalValue);
        response.Pseudonym.Namespace.Should().Be("multiPsnNamespace");
        created
            .Pseudonyms.Select(p => p.PseudonymValue)
            .Should()
            .NotContain(response.Pseudonym.PseudonymValue);
    }

    [Fact]
    public async Task Append_OnOrdinaryNamespace_ShouldThrowFailedPrecondition()
    {
        var request = new PseudonymServiceAppendRequest
        {
            Namespace = "existingNamespace",
            OriginalValue = nameof(Append_OnOrdinaryNamespace_ShouldThrowFailedPrecondition),
        };

        await sut.Invoking(async s =>
                await Intercepted(s.Append, request, TestServerCallContext.Create())
            )
            .Should()
            .ThrowAsync<RpcException>()
            .Where(e => e.StatusCode == StatusCode.FailedPrecondition);
    }

    [Fact]
    public async Task Append_WithNonExistingNamespace_ShouldThrowNotFoundError()
    {
        var request = new PseudonymServiceAppendRequest
        {
            Namespace = "nonExistingNamespace",
            OriginalValue = nameof(Append_WithNonExistingNamespace_ShouldThrowNotFoundError),
        };

        await sut.Invoking(async s =>
                await Intercepted(s.Append, request, TestServerCallContext.Create())
            )
            .Should()
            .ThrowAsync<RpcException>()
            .Where(e => e.StatusCode == StatusCode.NotFound);
    }

    [Fact]
    public async Task Create_WithNonExistingNamespace_ShouldThrowNotFoundError()
    {
        var request = new PseudonymServiceCreateRequest
        {
            Namespace = "nonExistingNamespace",
            OriginalValue = nameof(Create_WithNonExistingNamespace_ShouldThrowNotFoundError),
        };

        await sut.Invoking(async s =>
                await Intercepted(s.Create, request, TestServerCallContext.Create())
            )
            .Should()
            .ThrowAsync<RpcException>()
            .Where(e => e.StatusCode == StatusCode.NotFound);
    }

    [Fact]
    public async Task Create_WithBlankOriginalValue_ShouldThrowInvalidArgumentError()
    {
        var request = new PseudonymServiceCreateRequest
        {
            Namespace = "existingNamespace",
            OriginalValue = "   ",
        };

        await sut.Invoking(async s =>
                await Intercepted(s.Create, request, TestServerCallContext.Create())
            )
            .Should()
            .ThrowAsync<RpcException>()
            .Where(e => e.StatusCode == StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task Create_CalledMultipleTimesWithTheSameOriginalValue_ShouldOnlyStoreOnePseudonym()
    {
        var request = new PseudonymServiceCreateRequest
        {
            Namespace = "emptyNamespace",
            OriginalValue = nameof(
                Create_CalledMultipleTimesWithTheSameOriginalValue_ShouldOnlyStoreOnePseudonym
            ),
        };

        var response = await Intercepted(
            sut.Create,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );
        var firstCreatedPseudonym = response.Pseudonym.PseudonymValue;
        InMemoryPseudonymContext
            .Pseudonyms.Where(p => p.NamespaceName == request.Namespace)
            .Should()
            .HaveCount(1);

        response = await Intercepted(
            sut.Create,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );
        response.Pseudonym.PseudonymValue.Should().Be(firstCreatedPseudonym);
        InMemoryPseudonymContext
            .Pseudonyms.Where(p => p.NamespaceName == request.Namespace)
            .Should()
            .HaveCount(1);

        response = await Intercepted(
            sut.Create,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );
        response.Pseudonym.PseudonymValue.Should().Be(firstCreatedPseudonym);
        InMemoryPseudonymContext
            .Pseudonyms.Where(p => p.NamespaceName == request.Namespace)
            .Should()
            .HaveCount(1);
    }

    [Fact]
    public async Task List_WithEmptyNamespace_ShouldReturnEmptyList()
    {
        var request = new PseudonymServiceListRequest { Namespace = "emptyNamespace" };

        var response = await Intercepted(
            sut.List,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        response.Namespace.Should().Be(request.Namespace);
        response.Pseudonyms.Should().BeEmpty();
    }

    [Fact]
    public async Task List_WithNonExistingNamespace_ShouldThrowNotFoundError()
    {
        var request = new PseudonymServiceListRequest { Namespace = "nonExistingNamespace" };

        await sut.Invoking(async s =>
                await Intercepted(s.List, request, TestServerCallContext.Create())
            )
            .Should()
            .ThrowAsync<RpcException>()
            .Where(e => e.StatusCode == StatusCode.NotFound);
    }

    [Fact]
    public async Task List_WithExistingNonEmptyNamespace_ShouldReturnAllPseudonyms()
    {
        var request = new PseudonymServiceListRequest { Namespace = "existingNamespace" };

        var response = await Intercepted(
            sut.List,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        response.Pseudonyms.Should().HaveSameCount(InMemoryPseudonymContext.Pseudonyms);
    }

    [Fact]
    public async Task List_ShouldNeverPopulateOriginalValue()
    {
        // this is a privacy invariant, not just a today-it-happens-to-be-true fact: the pseudonym
        // list/browse path must never expose original values in bulk. Reverse lookup (Get) is
        // the only place original_value is allowed to appear, one record at a time. Checking
        // HasOriginalValue (proto field-presence), not OriginalValue itself, since the generated
        // getter returns "" rather than null when the optional field is unset.
        var request = new PseudonymServiceListRequest { Namespace = "existingNamespace" };

        var response = await Intercepted(
            sut.List,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        response.Pseudonyms.Should().NotBeEmpty();
        response.Pseudonyms.Should().OnlyContain(p => !p.HasOriginalValue);
    }

    [Fact]
    public async Task List_WithMoreItemsThanPageSize_ShouldReturnAllPseudonymsViaPaging()
    {
        var namespaceName = "emptyNamespace";
        var pseudonymsToCreateCount = 99;

        for (int i = 0; i < pseudonymsToCreateCount; i++)
        {
            var createRequest = new PseudonymServiceCreateRequest
            {
                Namespace = namespaceName,
                OriginalValue =
                    nameof(List_WithMoreItemsThanPageSize_ShouldReturnAllPseudonymsViaPaging) + i,
            };

            await Intercepted(
                sut.Create,
                createRequest,
                TestServerCallContext.Create(
                    cancellationToken: TestContext.Current.CancellationToken
                )
            );
        }

        InMemoryPseudonymContext
            .Pseudonyms.Where(p => p.NamespaceName == namespaceName)
            .Count()
            .Should()
            .Be(pseudonymsToCreateCount);

        var request = new PseudonymServiceListRequest
        {
            Namespace = namespaceName,
            IncludeTotalSize = true,
            PageSize = 5,
        };

        var response = await Intercepted(
            sut.List,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        var allPseudonyms = new List<Pseudonym>();

        response.TotalSize.Should().Be(pseudonymsToCreateCount);
        response.Pseudonyms.Should().HaveCount(request.PageSize);

        allPseudonyms.AddRange(response.Pseudonyms);

        while (!string.IsNullOrEmpty(response.NextPageToken))
        {
            request.PageToken = response.NextPageToken;

            response = await Intercepted(
                sut.List,
                request,
                TestServerCallContext.Create(
                    cancellationToken: TestContext.Current.CancellationToken
                )
            );

            allPseudonyms.AddRange(response.Pseudonyms);
        }

        allPseudonyms.Should().HaveCount(pseudonymsToCreateCount);
    }

    [Fact]
    public async Task List_NextPageToken_ShouldNotRevealTheOriginalValue()
    {
        // List requires only read access, which does not include original values - so the token
        // must not carry one a client could decode. Before page tokens were encrypted, a page
        // size of 1 made every token the original value of the one pseudonym on its page.
        const string originalValue = "page-token-must-not-leak-this-original-value";
        await CreateInEmptyNamespaceAsync(originalValue, "page-token-second-value");

        var response = await Intercepted(
            sut.List,
            new PseudonymServiceListRequest { Namespace = "emptyNamespace", PageSize = 1 },
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        response.NextPageToken.Should().NotBeNullOrEmpty();
        var tokenBytes = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlDecode(
            response.NextPageToken
        );
        var leaked = System.Text.Encoding.UTF8.GetBytes(originalValue);

        response.NextPageToken.Should().NotContain(originalValue);
        tokenBytes.AsSpan().IndexOf(leaked).Should().Be(-1);
    }

    [Fact]
    public async Task List_WithAnUnencryptedPageToken_ShouldThrowInvalidArgument()
    {
        // A token in the readable format tokens used to have - and the one a caller would have
        // to forge to steer the keyset position by hand.
        var forged = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(
            new PseudonymListPaginationToken
            {
                CreatedAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTimeOffset(
                    DateTimeOffset.UtcNow
                ),
                OriginalValue = "forged",
            }.ToByteArray()
        );

        var act = () =>
            Intercepted(
                sut.List,
                new PseudonymServiceListRequest
                {
                    Namespace = "existingNamespace",
                    PageToken = forged,
                },
                TestServerCallContext.Create(
                    cancellationToken: TestContext.Current.CancellationToken
                )
            );

        var result = await act.Should().ThrowAsync<RpcException>();
        result.Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task List_WithAPageTokenIssuedForAnotherNamespace_ShouldThrowInvalidArgument()
    {
        await CreateInEmptyNamespaceAsync("foreign-token-first", "foreign-token-second");

        var response = await Intercepted(
            sut.List,
            new PseudonymServiceListRequest { Namespace = "emptyNamespace", PageSize = 1 },
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        var act = () =>
            Intercepted(
                sut.List,
                new PseudonymServiceListRequest
                {
                    Namespace = "existingNamespace",
                    PageToken = response.NextPageToken,
                },
                TestServerCallContext.Create(
                    cancellationToken: TestContext.Current.CancellationToken
                )
            );

        var result = await act.Should().ThrowAsync<RpcException>();
        result.Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task List_WithAPageTokenFromAnotherInstance_ShouldContinueTheListing()
    {
        // Another replica reads the token through the same shared key ring.
        await CreateInEmptyNamespaceAsync("replica-token-first", "replica-token-second");

        var first = await Intercepted(
            sut.List,
            new PseudonymServiceListRequest { Namespace = "emptyNamespace", PageSize = 1 },
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        var otherReplica = new Services.PseudonymService(
            CreatePseudonymAppService(
                new NamespaceRepository(ContextFactory),
                new PseudonymRepository(ContextFactory)
            )
        );

        var second = await otherReplica.List(
            new PseudonymServiceListRequest
            {
                Namespace = "emptyNamespace",
                PageSize = 1,
                PageToken = first.NextPageToken,
            },
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        second.Pseudonyms.Should().ContainSingle();
        second.Pseudonyms[0].PseudonymValue.Should().NotBe(first.Pseudonyms[0].PseudonymValue);
    }

    private async Task CreateInEmptyNamespaceAsync(params string[] originalValues)
    {
        foreach (var originalValue in originalValues)
        {
            await Intercepted(
                sut.Create,
                new PseudonymServiceCreateRequest
                {
                    Namespace = "emptyNamespace",
                    OriginalValue = originalValue,
                },
                TestServerCallContext.Create(
                    cancellationToken: TestContext.Current.CancellationToken
                )
            );
        }
    }

    [Fact]
    public async Task Append_RetriedWithTheSameRequestId_ShouldReturnTheSamePseudonym()
    {
        var request = new PseudonymServiceAppendRequest
        {
            Namespace = "multiPsnNamespace",
            OriginalValue = "grpc-retried",
            RequestId = Guid.NewGuid().ToString(),
        };

        var first = await Intercepted(
            sut.Append,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );
        var retried = await Intercepted(
            sut.Append,
            request,
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        retried.Pseudonym.PseudonymValue.Should().Be(first.Pseudonym.PseudonymValue);
    }

    [Theory]
    [InlineData("not-a-uuid")]
    [InlineData("12345")]
    public async Task Append_WithARequestIdThatIsNotAUuid_ShouldThrowInvalidArgument(
        string requestId
    )
    {
        var act = () =>
            Intercepted(
                sut.Append,
                new PseudonymServiceAppendRequest
                {
                    Namespace = "multiPsnNamespace",
                    OriginalValue = "bad-request-id",
                    RequestId = requestId,
                },
                TestServerCallContext.Create()
            );

        (await act.Should().ThrowAsync<RpcException>())
            .Which.StatusCode.Should()
            .Be(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task Append_ReusingARequestIdForAnotherValue_ShouldThrowInvalidArgument()
    {
        var requestId = Guid.NewGuid().ToString();
        await Intercepted(
            sut.Append,
            new PseudonymServiceAppendRequest
            {
                Namespace = "multiPsnNamespace",
                OriginalValue = "one",
                RequestId = requestId,
            },
            TestServerCallContext.Create(cancellationToken: TestContext.Current.CancellationToken)
        );

        var act = () =>
            Intercepted(
                sut.Append,
                new PseudonymServiceAppendRequest
                {
                    Namespace = "multiPsnNamespace",
                    OriginalValue = "another",
                    RequestId = requestId,
                },
                TestServerCallContext.Create()
            );

        (await act.Should().ThrowAsync<RpcException>())
            .Which.StatusCode.Should()
            .Be(StatusCode.InvalidArgument);
    }
}
