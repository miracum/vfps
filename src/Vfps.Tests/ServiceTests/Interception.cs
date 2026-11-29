using Grpc.Core;
using Grpc.Core.Interceptors;
using Vfps.Services;

namespace Vfps.Tests.ServiceTests;

/// <summary>
/// Calls a gRPC service method the way the real pipeline does: through
/// <see cref="AppServiceErrorInterceptor"/>, which is what turns the app services' refusals into
/// the status codes these tests assert. Calling the method directly would skip it.
/// </summary>
internal static class Interception
{
    private static readonly AppServiceErrorInterceptor Interceptor = new();

    public static Task<TResponse> Intercepted<TRequest, TResponse>(
        UnaryServerMethod<TRequest, TResponse> method,
        TRequest request,
        ServerCallContext context
    )
        where TRequest : class
        where TResponse : class => Interceptor.UnaryServerHandler(request, context, method);
}
