using Grpc.Core;
using Hl7.Fhir.Model;
using Microsoft.AspNetCore.Http;
using Vfps.AppServices;
using Vfps.Fhir;
using Vfps.Services;
using Task = System.Threading.Tasks.Task;

namespace Vfps.Tests.ServiceTests;

/// <summary>
/// The two places a <see cref="VfpsException"/> is turned into a protocol status. Each one has to
/// cover every <see cref="VfpsErrorKind"/>: a kind added without a mapping would otherwise only be
/// noticed when a request first fails with it.
/// </summary>
public class AppServiceErrorMappingTests
{
    private sealed class TestException(
        VfpsErrorKind kind,
        IReadOnlyDictionary<string, string>? details = null
    ) : VfpsException(kind, $"refused: {kind}")
    {
        public override IReadOnlyDictionary<string, string> Details => details ?? base.Details;
    }

    public static TheoryData<VfpsErrorKind> AllKinds() => new(Enum.GetValues<VfpsErrorKind>());

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void Grpc_ShouldMapEveryKind(VfpsErrorKind kind)
    {
        var mapped = AppServiceErrorInterceptor.ToRpcException(new TestException(kind));

        mapped.StatusCode.Should().NotBe(StatusCode.Unknown);
        mapped.Status.Detail.Should().Be($"refused: {kind}");
    }

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void Fhir_ShouldMapEveryKind(VfpsErrorKind kind)
    {
        var mapped = AppServiceErrors.Map(new TestException(kind));

        mapped.StatusCode.Should().BeInRange(400, 599);
        mapped
            .Resource.Should()
            .BeOfType<OperationOutcome>()
            .Which.Issue.Should()
            .ContainSingle()
            .Which.Diagnostics.Should()
            .Be($"refused: {kind}");
    }

    [Fact]
    public void Grpc_ShouldSendTheDetailsAsTrailers()
    {
        var mapped = AppServiceErrorInterceptor.ToRpcException(
            new NamespaceNotFoundException("missing")
        );

        mapped.StatusCode.Should().Be(StatusCode.NotFound);
        mapped.Trailers.GetValue("namespace").Should().Be("missing");
    }

    [Fact]
    public void Fhir_ShouldAnswerAPatternMismatchAsABusinessRule()
    {
        // The one exception mapped by type rather than by kind - see AppServiceErrors.Map.
        var mapped = AppServiceErrors.Map(new OriginalValueValidationException("ns", "^\\d+$"));

        mapped.StatusCode.Should().Be(StatusCodes.Status422UnprocessableEntity);
        mapped
            .Resource.Should()
            .BeOfType<OperationOutcome>()
            .Which.Issue[0]
            .Code.Should()
            .Be(OperationOutcome.IssueType.BusinessRule);
    }

    [Fact]
    public async Task Interceptor_ShouldLeaveOtherExceptionsAlone()
    {
        // An unexpected exception is a bug, not the caller's fault - it must not be dressed up as
        // a refusal, which is what the old catch-all on ArgumentException used to do.
        var interceptor = new AppServiceErrorInterceptor();

        var act = () =>
            interceptor.UnaryServerHandler<string, string>(
                "request",
                TestServerCallContext.Create(),
                (_, _) => throw new ArgumentException("a bug")
            );

        await act.Should().ThrowAsync<ArgumentException>();
    }
}
