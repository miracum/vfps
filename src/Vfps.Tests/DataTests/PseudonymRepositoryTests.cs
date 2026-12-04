namespace Vfps.Tests.DataTests;

// Unit tests for the pieces of PseudonymRepository that don't need a real database connection.
// The rest of this repository (the upserts, ListByNamespaceAsync, CountByNamespaceAsync,
// FindByPseudonymValueAsync) is already exercised indirectly - against SQLite, via
// PseudonymAppServiceTests/PseudonymServiceTests/CsvPseudonymizationJobRunnerTests - but
// BuildBatchUpsertSql is Postgres-only (see CreateIfNotExistBatchAsync's own comment on why the
// SQLite path never reaches it), so it's the one piece those never actually cover. Tested here
// directly as a pure function instead.
public class PseudonymRepositoryTests
{
    private static Data.Models.Pseudonym CreatePseudonym(
        string namespaceName,
        string originalValue
    ) =>
        new()
        {
            NamespaceName = namespaceName,
            OriginalValue = originalValue,
            PseudonymValue = $"pseudonym-of-{originalValue}",
        };

    [Fact]
    public void BuildBatchUpsertSql_WithOnePseudonym_ShouldProduceOneValuesRowAndMatchingParameters()
    {
        var pseudonym = CreatePseudonym("ns", "value1");

        var sql = PseudonymRepository.BuildBatchUpsertSql([pseudonym], out var parameters);

        sql.Should().Contain("VALUES ({0}, {1}, {2}, {3})");
        sql.Should().Contain("INSERT INTO");
        sql.Should()
            .Contain(
                "pseudonyms (namespace_name, original_value, pseudonym_value, sequence_number"
            );
        sql.Should()
            .Contain("ON CONFLICT (namespace_name, original_value, sequence_number) DO NOTHING");
        // The final SELECT must also join on sequence_number, not just namespace_name/
        // original_value - otherwise a multi-psn namespace with several rows sharing
        // (namespace_name, original_value) would return every one of them for a single input row.
        sql.Should().Contain("AND p.sequence_number = i.sequence_number");
        // Only the set upsert skips pseudonym values that are already taken; the batch path's
        // callers check that themselves where it matters (see ImportTrustedBatchAsync).
        sql.Should().NotContain("NOT EXISTS");
        parameters
            .Should()
            .BeEquivalentTo(
                new object[]
                {
                    "ns",
                    "value1",
                    "pseudonym-of-value1",
                    0,
                    DBNull.Value,
                    DBNull.Value,
                },
                o => o.WithStrictOrdering()
            );
    }

    [Fact]
    public void BuildBatchUpsertSql_WithMultiplePseudonyms_ShouldIndexEachRowsPlaceholdersInOrder()
    {
        var pseudonyms = new[]
        {
            CreatePseudonym("ns1", "value1"),
            CreatePseudonym("ns2", "value2"),
            CreatePseudonym("ns3", "value3"),
        };

        var sql = PseudonymRepository.BuildBatchUpsertSql(pseudonyms, out var parameters);

        // Each row's four placeholders must be contiguous and non-overlapping, in the same
        // order as the input list - a single off-by-one here would silently pair one row's
        // namespace with a different row's original/pseudonym value.
        sql.Should()
            .Contain("VALUES ({0}, {1}, {2}, {3}), ({4}, {5}, {6}, {7}), ({8}, {9}, {10}, {11})");
        parameters
            .Should()
            .BeEquivalentTo(
                new object[]
                {
                    "ns1",
                    "value1",
                    "pseudonym-of-value1",
                    0,
                    "ns2",
                    "value2",
                    "pseudonym-of-value2",
                    0,
                    "ns3",
                    "value3",
                    "pseudonym-of-value3",
                    0,
                    // No creator: the two statement-wide creator parameters come last.
                    DBNull.Value,
                    DBNull.Value,
                },
                o => o.WithStrictOrdering()
            );
    }

    [Fact]
    public void BuildBatchUpsertSql_ShouldDedupeResultRowsWithUnionNotUnionAll()
    {
        // UNION (not UNION ALL) is load-bearing - see the method's own doc comment on why
        // duplicate keys within one batch are tolerated rather than required to be pre-deduped.
        var sql = PseudonymRepository.BuildBatchUpsertSql([CreatePseudonym("ns", "value1")], out _);

        sql.Should().Contain("\nUNION\n");
        sql.Should().NotContain("UNION ALL");
    }

    [Fact]
    public void BuildSetUpsertSql_ShouldInsertEveryCandidateAndReturnTheWholeStoredSetForTheValue()
    {
        var candidates = new[]
        {
            new Data.Models.Pseudonym
            {
                NamespaceName = "ns",
                OriginalValue = "value1",
                PseudonymValue = "first",
                SequenceNumber = 0,
            },
            new Data.Models.Pseudonym
            {
                NamespaceName = "ns",
                OriginalValue = "value1",
                PseudonymValue = "second",
                SequenceNumber = 1,
            },
        };

        var sql = PseudonymRepository.BuildSetUpsertSql(candidates, out var parameters);

        sql.Should().Contain("VALUES ({0}, {1}, {2}, {3}), ({4}, {5}, {6}, {7})");
        sql.Should()
            .Contain("ON CONFLICT (namespace_name, original_value, sequence_number) DO NOTHING");
        // A candidate whose pseudonym value is already stored for the value, under any sequence
        // number, must not be inserted - that's what keeps the value's pseudonyms distinct.
        sql.Should().Contain("WHERE NOT EXISTS");
        sql.Should().Contain("AND p.pseudonym_value = input.pseudonym_value");
        // Unlike BuildBatchUpsertSql, the final SELECT must not be limited to the candidates'
        // sequence numbers: a Create asking for fewer pseudonyms than are already stored still
        // gets every one of them back, which is what keeps grow-to-N from truncating.
        sql.Should().Contain("WHERE namespace_name = {0} AND original_value = {1}");
        sql.Should().NotContain("JOIN input");
        sql.Should().Contain("ORDER BY sequence_number");
        parameters
            .Should()
            .BeEquivalentTo(
                new object[]
                {
                    "ns",
                    "value1",
                    "first",
                    0,
                    "ns",
                    "value1",
                    "second",
                    1,
                    DBNull.Value,
                    DBNull.Value,
                },
                o => o.WithStrictOrdering()
            );
    }

    [Fact]
    public void BuildBatchUpsertSql_WithCreator_ShouldPassItOnceAfterTheRows()
    {
        var batchId = Guid.NewGuid();
        var pseudonyms = new[] { CreatePseudonym("ns", "value1"), CreatePseudonym("ns", "value2") };
        foreach (var pseudonym in pseudonyms)
        {
            pseudonym.CreatedBy = "user-sub";
            pseudonym.CreatedByBatchId = batchId;
        }

        var sql = PseudonymRepository.BuildBatchUpsertSql(pseudonyms, out var parameters);

        sql.Should().Contain("created_by, created_by_batch_id, created_at");
        sql.Should().Contain("{8}::text, {9}::uuid");
        parameters.Should().HaveCount(10);
        parameters[8].Should().Be("user-sub");
        parameters[9].Should().Be(batchId);
    }

    [Fact]
    public void BuildBatchUpsertSql_WithDifferentCreators_ShouldThrow()
    {
        var first = CreatePseudonym("ns", "value1");
        first.CreatedBy = "alice";
        var second = CreatePseudonym("ns", "value2");
        second.CreatedBy = "bob";

        var act = () => PseudonymRepository.BuildBatchUpsertSql([first, second], out _);

        act.Should().Throw<ArgumentException>();
    }
}
