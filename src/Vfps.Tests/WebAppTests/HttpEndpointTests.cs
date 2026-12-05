using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Hl7.Fhir.Model;
using Hl7.Fhir.Rest;
using Microsoft.Extensions.DependencyInjection;
using Task = System.Threading.Tasks.Task;

namespace Vfps.Tests.WebAppTests;

public class HttpEndpointTests(IntegrationTestFactory<Program, PseudonymContext> factory)
    : IClassFixture<IntegrationTestFactory<Program, PseudonymContext>>
{
    [Theory]
    [InlineData("/readyz")]
    [InlineData("/livez")]
    [InlineData("/healthz")]
    [InlineData("/")]
    public async Task HealthMetricsAndRootEndpoints_ShouldReturnSuccess(string endpoint)
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync(endpoint, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response.Content.Should().NotBeNull();
    }

    [Fact]
    public async Task UiPage_ShouldCarryTheBrowserHardeningHeaders()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/ui/", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
        response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        response
            .Headers.GetValues("Content-Security-Policy")
            .Single()
            .Should()
            .Contain("frame-ancestors 'none'")
            // form-action would also govern the redirect that follows the sign-out form's POST,
            // which leads on to the identity provider - see Program.cs.
            .And.NotContain("form-action");
    }

    /// <summary>
    /// A FHIR client fetches the CapabilityStatement with a plain GET, which carries no
    /// Content-Type - and routing passes over an action with a [Consumes] constraint for such a
    /// request, answering 404, which is what both of these used to do.
    /// </summary>
    [Theory]
    [InlineData("/v1/fhir/metadata")]
    [InlineData("/fhir/mii/2026/metadata")]
    public async Task FhirMetadata_RequestedWithAPlainGet_ShouldReturnTheCapabilityStatement(
        string endpoint
    )
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync(endpoint, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/fhir+json");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .Should()
            .Contain("\"resourceType\":\"CapabilityStatement\"");
    }

    /// <summary>
    /// The JSON-transcoded route for the Resolve RPC uses an AIP-136 custom-method suffix
    /// (<c>pseudonyms:resolve</c>), which is a shape nothing else in this proto uses - so the
    /// thing worth asserting is simply that ASP.NET routing serves it at all, rather than 404ing
    /// on the colon, and that it answers the two cases differently.
    /// </summary>
    [Fact]
    public async Task ResolvePseudonym_OverTheTranscodedRoute_ShouldAnswerFoundAndNotFound()
    {
        var db = factory.Services.GetService<PseudonymContext>()!;
        var namespaceName = $"resolve-route-{Guid.NewGuid():N}";
        db.Namespaces.Add(
            new Data.Models.Namespace
            {
                Name = namespaceName,
                Description = "resolve route test namespace",
                PseudonymLength = 32,
                CreatedAt = DateTime.UtcNow,
                LastUpdatedAt = DateTime.UtcNow,
                PseudonymGenerationMethod = PseudonymGenerationMethod.Unspecified,
                PseudonymPrefix = "",
                PseudonymSuffix = "",
            }
        );
        db.SaveChanges();
        db.ChangeTracker.Clear();

        var client = factory.CreateClient();

        var created = await client.PostAsJsonAsync(
            $"/v1/namespaces/{namespaceName}/pseudonyms",
            new { originalValue = "resolvable" },
            TestContext.Current.CancellationToken
        );
        created.EnsureSuccessStatusCode();
        var createdValue = JsonDocument
            .Parse(await created.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .RootElement.GetProperty("pseudonym")
            .GetProperty("pseudonymValue")
            .GetString();

        var resolved = await client.PostAsJsonAsync(
            $"/v1/namespaces/{namespaceName}/pseudonyms:resolve",
            new { originalValue = "resolvable" },
            TestContext.Current.CancellationToken
        );

        resolved.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonDocument
            .Parse(await resolved.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .RootElement.GetProperty("pseudonym")
            .GetProperty("pseudonymValue")
            .GetString()
            .Should()
            .Be(createdValue);

        var missing = await client.PostAsJsonAsync(
            $"/v1/namespaces/{namespaceName}/pseudonyms:resolve",
            new { originalValue = "never stored" },
            TestContext.Current.CancellationToken
        );

        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// The app services' refusals only become status codes through AppServiceErrorInterceptor -
    /// the services themselves no longer translate them. Without it registered, both of these
    /// would surface as a 500.
    /// </summary>
    [Fact]
    public async Task AppServiceRefusals_OverTheTranscodedRoutes_ShouldKeepTheirStatusCodes()
    {
        var client = factory.CreateClient();

        var unknownNamespace = await client.GetAsync(
            $"/v1/namespaces/no-such-namespace-{Guid.NewGuid():N}",
            TestContext.Current.CancellationToken
        );
        unknownNamespace.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var blankName = await client.PostAsJsonAsync(
            "/v1/namespaces",
            new { name = "   ", pseudonymLength = 16 },
            TestContext.Current.CancellationToken
        );
        blankName.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreatePseudonym_ShouldSucceed()
    {
        var db = factory.Services.GetService<PseudonymContext>()!;

        var existingNamespace = new Data.Models.Namespace
        {
            Name = "existingNamespace",
            Description = "existing namespace description",
            PseudonymLength = 32,
            CreatedAt = DateTime.UtcNow,
            LastUpdatedAt = DateTime.UtcNow,
            PseudonymGenerationMethod = PseudonymGenerationMethod.Unspecified,
            PseudonymPrefix = "",
            PseudonymSuffix = "",
        };

        db.Namespaces.AddRange(existingNamespace);
        db.SaveChanges();
        db.ChangeTracker.Clear();

        var client = factory.CreateClient();

        var fhirUri = new Uri(client.BaseAddress!, "/v1/fhir");
        var fhirClient = new FhirClient(
            fhirUri,
            client,
            new() { PreferredFormat = ResourceFormat.Json }
        );

        var p = new Parameters
        {
            Parameter = new List<Parameters.ParameterComponent>
            {
                new() { Name = "namespace", Value = new FhirString("existingNamespace") },
                new() { Name = "originalValue", Value = new FhirString("test") },
            },
        };

        var response = await fhirClient.WholeSystemOperationAsync("create-pseudonym", p);

        var parameterResponse = response.Should().BeOfType<Parameters>().Which;

        var pseudonymValue = parameterResponse.GetSingleValue<FhirString>("pseudonymValue")!.Value;

        pseudonymValue.Should().NotBeNull().And.NotBeEquivalentTo("test");
    }
}
