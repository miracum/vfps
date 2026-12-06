using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Vfps.Tracing;
using Task = System.Threading.Tasks.Task;

namespace Vfps.Tests.TracingTests;

public class TracingConfigurationExtensionsTests
{
    private static WebApplicationBuilder CreateBuilder(string rootSampler)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Tracing:RootSampler"] = rootSampler;
        return builder;
    }

    [Theory]
    [InlineData("AlwaysOnSampler")]
    [InlineData("AlwaysOffSampler")]
    [InlineData("TraceIdRatioBasedSampler")]
    public void AddTracing_WithSupportedSamplerType_ShouldNotThrow(string samplerType)
    {
        var builder = CreateBuilder(samplerType);

        var act = () => builder.AddTracing();

        act.Should().NotThrow();
    }

    /// <summary>
    /// Outbound HTTP - OIDC discovery, S3, the VOPRF channel - has to show up in a trace, or a slow
    /// dependency looks like time spent inside vfps itself.
    /// </summary>
    [Fact]
    public async Task AddTracing_ShouldRecordOutboundHttpClientRequests()
    {
        var builder = CreateBuilder("AlwaysOnSampler");
        builder.AddTracing();

        // Every HttpClient in the process reports to the same System.Net.Http source, so the
        // request is told apart from other tests' traffic by a path nothing else uses.
        var marker = Guid.NewGuid().ToString("N");
        var recorded = new ConcurrentQueue<Activity>();
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing =>
            tracing.AddProcessor(new RecordingProcessor(recorded))
        );

        await using var app = builder.Build();
        _ = app.Services.GetRequiredService<TracerProvider>();

        // Nothing listens on port 1, so the request fails at connect - after the span has started,
        // which is all this needs.
        using var client = new HttpClient();
        var act = () =>
            client.GetAsync($"http://127.0.0.1:1/{marker}", TestContext.Current.CancellationToken);
        await act.Should().ThrowAsync<HttpRequestException>();

        recorded
            .Should()
            .ContainSingle(activity =>
                activity.Kind == ActivityKind.Client
                && Equals(activity.GetTagItem("url.full"), $"http://127.0.0.1:1/{marker}")
            );
    }

    private sealed class RecordingProcessor(ConcurrentQueue<Activity> recorded)
        : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity data) => recorded.Enqueue(data);
    }

    [Fact]
    public void AddTracing_WithUnsupportedSamplerType_ShouldThrowArgumentException()
    {
        var builder = CreateBuilder("SomeUnknownSampler");

        var act = () => builder.AddTracing();

        act.Should().Throw<ArgumentException>().WithMessage("*SomeUnknownSampler*");
    }
}
