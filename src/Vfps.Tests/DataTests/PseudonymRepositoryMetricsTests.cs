using Vfps.Data;

namespace Vfps.Tests.DataTests;

public class PseudonymRepositoryMetricsTests : ServiceTests.ServiceTestBase
{
    private async Task<string> CreateTestNamespaceAsync()
    {
        // A unique namespace name per test run keeps this independent of the shared, static
        // Meter (Program.Meter) - other tests recording the same gauge under a different
        // namespace tag don't affect this one's observed values. A real row is required too -
        // pseudonyms.namespace_name has a foreign key constraint to namespaces.name.
        var namespaceName = $"metrics-test-{Guid.NewGuid():N}";
        InMemoryPseudonymContext.Namespaces.Add(
            new Data.Models.Namespace
            {
                Name = namespaceName,
                Description = "metrics test namespace",
                PseudonymLength = 16,
                CreatedAt = DateTime.UtcNow,
                LastUpdatedAt = DateTime.UtcNow,
            }
        );
        await InMemoryPseudonymContext.SaveChangesAsync();
        InMemoryPseudonymContext.ChangeTracker.Clear();

        return namespaceName;
    }

    [Fact]
    public async Task CountAllGroupedByNamespaceAsync_ShouldReturnCountsPerNamespace()
    {
        var namespaceA = await CreateTestNamespaceAsync();
        var namespaceB = await CreateTestNamespaceAsync();
        var sut = new PseudonymRepository(ContextFactory);

        await sut.CreateIfNotExistBatchAsync(
            [
                new Data.Models.Pseudonym
                {
                    NamespaceName = namespaceA,
                    OriginalValue = "a1",
                    PseudonymValue = "pa1",
                },
                new Data.Models.Pseudonym
                {
                    NamespaceName = namespaceA,
                    OriginalValue = "a2",
                    PseudonymValue = "pa2",
                },
                new Data.Models.Pseudonym
                {
                    NamespaceName = namespaceB,
                    OriginalValue = "b1",
                    PseudonymValue = "pb1",
                },
            ],
            null,
            CancellationToken.None
        );

        var counts = await sut.CountAllGroupedByNamespaceAsync(CancellationToken.None);

        counts[namespaceA].Should().Be(2);
        counts[namespaceB].Should().Be(1);
    }

    [Fact]
    public async Task CountAllGroupedByNamespaceAsync_CalledTwiceForTheSameValue_ShouldNotDoubleCount()
    {
        // CreateIfNotExistBatchAsync upserts - a repeat call for the same
        // (namespace, original_value) returns the already-existing row rather than inserting a
        // new one, so the true row count (and thus this query's result) must not increase on the
        // second call.
        var namespaceName = await CreateTestNamespaceAsync();
        var sut = new PseudonymRepository(ContextFactory);
        var pseudonym = new Data.Models.Pseudonym
        {
            NamespaceName = namespaceName,
            OriginalValue = "some value",
            PseudonymValue = "some-pseudonym",
        };

        await sut.CreateIfNotExistBatchAsync([pseudonym], null, CancellationToken.None);
        await sut.CreateIfNotExistBatchAsync([pseudonym], null, CancellationToken.None);

        var counts = await sut.CountAllGroupedByNamespaceAsync(CancellationToken.None);

        counts[namespaceName].Should().Be(1);
    }

    [Fact]
    public async Task CountAllGroupedByNamespaceAsync_ForANamespaceWithNoPseudonyms_ShouldReportZero()
    {
        // A GROUP BY over pseudonyms can't produce a row for a namespace that has none, so the
        // zero is filled in from the namespace list. Asserted directly because it's the whole
        // reason that second query exists.
        var emptyNamespace = await CreateTestNamespaceAsync();
        var sut = new PseudonymRepository(ContextFactory);

        var counts = await sut.CountAllGroupedByNamespaceAsync(
            TestContext.Current.CancellationToken
        );

        counts.Should().ContainKey(emptyNamespace).WhoseValue.Should().Be(0);
    }
}
