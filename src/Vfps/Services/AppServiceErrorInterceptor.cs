using Grpc.Core;
using Grpc.Core.Interceptors;
using Vfps.AppServices;

namespace Vfps.Services;

/// <summary>
/// Reports every <see cref="VfpsException"/> a gRPC method lets through as the matching
/// <see cref="RpcException"/> - the one place gRPC, and the REST API transcoded from it, decide
/// what a refusal looks like on the wire. The services themselves only throw
/// <see cref="RpcException"/> for what is specific to the protocol, such as a malformed field
/// mask. Anything else is left alone: an unexpected exception stays one, which gRPC reports as
/// <see cref="StatusCode.Unknown"/> without leaking its message.
/// </summary>
public sealed class AppServiceErrorInterceptor : Interceptor
{
    /// <inheritdoc/>
    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request,
        ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation
    )
    {
        try
        {
            return await continuation(request, context);
        }
        catch (VfpsException ex)
        {
            throw ToRpcException(ex);
        }
    }

    /// <summary>The <see cref="RpcException"/> a refusal is reported as.</summary>
    public static RpcException ToRpcException(VfpsException exception)
    {
        var metadata = new Metadata();
        foreach (var (key, value) in exception.Details)
        {
            metadata.Add(key, value);
        }

        return new RpcException(
            new Status(ToStatusCode(exception.Kind), exception.Message, exception),
            metadata
        );
    }

    private static StatusCode ToStatusCode(VfpsErrorKind kind) =>
        kind switch
        {
            VfpsErrorKind.InvalidArgument => StatusCode.InvalidArgument,
            VfpsErrorKind.NotFound => StatusCode.NotFound,
            VfpsErrorKind.Forbidden => StatusCode.PermissionDenied,
            VfpsErrorKind.AlreadyExists => StatusCode.AlreadyExists,
            VfpsErrorKind.FailedPrecondition => StatusCode.FailedPrecondition,
            VfpsErrorKind.Internal => StatusCode.Internal,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
}
