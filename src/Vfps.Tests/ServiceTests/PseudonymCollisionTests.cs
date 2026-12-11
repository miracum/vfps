using System.Security.Claims;
using FakeItEasy;
using Vfps.PseudonymGenerators;

namespace Vfps.Tests.ServiceTests;

/// <summary>
/// A pseudonym identifies exactly one original value in its namespace. Random generation can
/// produce the same pseudonym twice, so these use namespaces with pseudonyms only a character or
/// two long - 32 or 1,024 possible Base32 values - where collisions are not a rare event but a
/// certainty, and check that none of them ever reaches the database.
/// </summary>
public class PseudonymCollisionTests : ServiceTestBase
{
    private const string TinyNamespace = "tinyNamespace";
    private const string TinyMultiPsnNamespace = "tinyMultiPsnNamespace";
    private const string FullNamespace = "fullNamespace";
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public PseudonymCollisionTests()
    {
        InMemoryPseudonymContext.Namespaces.AddRange(
            TestNamespace(TinyNamespace, length: 2),
            TestNamespace(TinyMultiPsnNamespace, length: 2, allowsMultiplePseudonyms: true),
            TestNamespace(FullNamespace, length: 1)
        );

        // Every one of the 32 pseudonyms a one-character Base32 namespace can hold, taken.
        InMemoryPseudonymContext.Pseudonyms.AddRange(
            Base32Alphabet.Select(c => new Data.Models.Pseudonym
            {
                NamespaceName = FullNamespace,
                OriginalValue = $"original-{c}",
                PseudonymValue = $"t_{c}",
                CreatedAt = DateTimeOffset.UtcNow,
                LastUpdatedAt = DateTimeOffset.UtcNow,
            })
        );
        InMemoryPseudonymContext.SaveChanges();
        InMemoryPseudonymContext.ChangeTracker.Clear();
    }

    private static Data.Models.Namespace TestNamespace(
        string name,
        uint length,
        bool allowsMultiplePseudonyms = false,
        PseudonymGenerationMethod method = PseudonymGenerationMethod.FullRandomBase32Encoded
    ) =>
        new()
        {
            Name = name,
            PseudonymLength = length,
            PseudonymGenerationMethod = method,
            PseudonymPrefix = "t_",
            PseudonymSuffix = "",
            AllowsMultiplePseudonyms = allowsMultiplePseudonyms,
            CreatedAt = DateTimeOffset.UtcNow,
            LastUpdatedAt = DateTimeOffset.UtcNow,
        };

    private PseudonymAppService CreateSut(PseudonymizationMethodsLookup? methodsLookup = null) =>
        new(
            new NamespaceRepository(ContextFactory),
            new PseudonymRepository(ContextFactory),
            CreatePermissionChecker(),
            methodsLookup ?? new PseudonymizationMethodsLookup(),
            DataProtectionProvider,
            CreatePrincipalDirectory(),
            new PseudonymCountRepository(ContextFactory)
        );

    private List<Data.Models.Pseudonym> StoredIn(string namespaceName)
    {
        InMemoryPseudonymContext.ChangeTracker.Clear();
        return
        [
            .. InMemoryPseudonymContext.Pseudonyms.Where(p => p.NamespaceName == namespaceName),
        ];
    }

    private static void ShouldAllBeDistinct(IEnumerable<Data.Models.Pseudonym> pseudonyms) =>
        pseudonyms.Select(p => p.PseudonymValue).Should().OnlyHaveUniqueItems();

    private async Task<Data.Models.Namespace> FindNamespaceAsync(string name) =>
        (await new NamespaceRepository(ContextFactory).FindAsync(name, CancellationToken.None))!;

    // 300 values drawn from 1,024 possible pseudonyms collide about 44 times between them
    // (n²/2m), so a run without a single collision is practically impossible - and a run that
    // exhausts every retry for one value needs ten draws in a row from a namespace at most 30%
    // full: 0.3^10, about one in 170,000, for the last of them.
    private const int ValueCount = 300;

    [Fact]
    public async Task CreateAsync_ManyValuesInATinyNamespace_ShouldNeverStoreAPseudonymTwice()
    {
        var sut = CreateSut();

        for (var i = 0; i < ValueCount; i++)
        {
            await sut.CreateAsync(
                TinyNamespace,
                $"value-{i}",
                1,
                new ClaimsPrincipal(),
                CancellationToken.None
            );
        }

        var stored = StoredIn(TinyNamespace);
        stored.Should().HaveCount(ValueCount);
        ShouldAllBeDistinct(stored);
    }

    [Fact]
    public async Task CreateTrustedBatchAsync_ManyValuesInATinyNamespace_ShouldNeverStoreAPseudonymTwice()
    {
        var sut = CreateSut();
        var @namespace = await FindNamespaceAsync(TinyNamespace);

        // Several chunks, as a CSV job would send them: collisions both within one chunk and
        // against what earlier chunks stored.
        var results = new Dictionary<(string, string), Data.Models.Pseudonym>();
        foreach (var chunk in Enumerable.Range(0, ValueCount).Chunk(100))
        {
            var created = await sut.CreateTrustedBatchAsync(
                [.. chunk.Select(i => (@namespace, $"value-{i}"))],
                TestCreator,
                CancellationToken.None
            );
            foreach (var (key, pseudonym) in created)
            {
                results[key] = pseudonym;
            }
        }

        results.Should().HaveCount(ValueCount);
        var stored = StoredIn(TinyNamespace);
        stored.Should().HaveCount(ValueCount);
        ShouldAllBeDistinct(stored);

        // What the batch returned is what's stored - not a candidate that lost its value.
        foreach (var pseudonym in stored)
        {
            results[(TinyNamespace, pseudonym.OriginalValue)]
                .PseudonymValue.Should()
                .Be(pseudonym.PseudonymValue);
        }
    }

    [Fact]
    public async Task CreateTrustedBatchAsync_RepeatedForTheSameValues_ShouldReturnWhatIsStored()
    {
        var sut = CreateSut();
        var @namespace = await FindNamespaceAsync(TinyNamespace);
        List<(Data.Models.Namespace, string)> requests =
        [
            .. Enumerable.Range(0, ValueCount).Select(i => (@namespace, $"value-{i}")),
        ];

        var first = await sut.CreateTrustedBatchAsync(
            requests,
            TestCreator,
            CancellationToken.None
        );
        var second = await sut.CreateTrustedBatchAsync(
            requests,
            TestCreator,
            CancellationToken.None
        );

        second
            .ToDictionary(kv => kv.Key, kv => kv.Value.PseudonymValue)
            .Should()
            .BeEquivalentTo(first.ToDictionary(kv => kv.Key, kv => kv.Value.PseudonymValue));
        StoredIn(TinyNamespace).Should().HaveCount(ValueCount);
    }

    [Fact]
    public async Task CreateAsync_ManyPseudonymsForOneValueAndOthers_ShouldNeverStoreAPseudonymTwice()
    {
        var sut = CreateSut();

        await sut.CreateAsync(
            TinyMultiPsnNamespace,
            "many",
            150,
            new ClaimsPrincipal(),
            CancellationToken.None
        );
        for (var i = 0; i < 150; i++)
        {
            await sut.CreateAsync(
                TinyMultiPsnNamespace,
                $"value-{i}",
                1,
                new ClaimsPrincipal(),
                CancellationToken.None
            );
        }

        var stored = StoredIn(TinyMultiPsnNamespace);
        stored.Should().HaveCount(300);
        stored
            .Where(p => p.OriginalValue == "many")
            .Select(p => p.SequenceNumber)
            .Should()
            .BeEquivalentTo(Enumerable.Range(0, 150).Select(i => (long)i));
        ShouldAllBeDistinct(stored);
    }

    [Fact]
    public async Task AppendAsync_ManyTimesInATinyNamespace_ShouldNeverStoreAPseudonymTwice()
    {
        var sut = CreateSut();

        for (var i = 0; i < ValueCount; i++)
        {
            await sut.AppendAsync(
                TinyMultiPsnNamespace,
                $"value-{i % 10}",
                null,
                new ClaimsPrincipal(),
                CancellationToken.None
            );
        }

        var stored = StoredIn(TinyMultiPsnNamespace);
        stored.Should().HaveCount(ValueCount);
        ShouldAllBeDistinct(stored);
    }

    [Fact]
    public async Task CreateAsync_InAFullNamespace_ShouldThrowCollisionAndStoreNothing()
    {
        var sut = CreateSut();

        var act = () =>
            sut.CreateAsync(FullNamespace, "new", 1, new ClaimsPrincipal(), CancellationToken.None);

        (await act.Should().ThrowAsync<PseudonymCollisionException>())
            .Which.Kind.Should()
            .Be(VfpsErrorKind.FailedPrecondition);
        StoredIn(FullNamespace)
            .Should()
            .HaveCount(32)
            .And.NotContain(p => p.OriginalValue == "new");
    }

    [Fact]
    public async Task CreateAsync_InAFullNamespace_ForAValueAlreadyStored_ShouldReturnIt()
    {
        var sut = CreateSut();

        var stored = await sut.CreateAsync(
            FullNamespace,
            "original-A",
            1,
            new ClaimsPrincipal(),
            CancellationToken.None
        );

        stored.Should().ContainSingle().Which.PseudonymValue.Should().Be("t_A");
    }

    [Fact]
    public async Task CreateTrustedBatchAsync_InAFullNamespace_ShouldThrowCollisionAndStoreNothing()
    {
        var sut = CreateSut();
        var @namespace = await FindNamespaceAsync(FullNamespace);

        var act = () =>
            sut.CreateTrustedBatchAsync(
                [(@namespace, "original-A"), (@namespace, "new")],
                TestCreator,
                CancellationToken.None
            );

        await act.Should().ThrowAsync<PseudonymCollisionException>();
        StoredIn(FullNamespace)
            .Should()
            .HaveCount(32)
            .And.NotContain(p => p.OriginalValue == "new");
    }

    [Fact]
    public async Task ReverseLookup_AfterCollisions_ShouldMapEveryPseudonymBackToItsOwnValue()
    {
        var sut = CreateSut();
        var @namespace = await FindNamespaceAsync(TinyNamespace);
        await sut.CreateTrustedBatchAsync(
            [.. Enumerable.Range(0, ValueCount).Select(i => (@namespace, $"value-{i}"))],
            TestCreator,
            CancellationToken.None
        );

        foreach (var pseudonym in StoredIn(TinyNamespace))
        {
            var found = await sut.ReverseLookupAsync(
                TinyNamespace,
                pseudonym.PseudonymValue,
                new ClaimsPrincipal(),
                CancellationToken.None
            );
            found!.OriginalValue.Should().Be(pseudonym.OriginalValue);
        }
    }

    /// <summary>
    /// A value-dependent method maps a value to one pseudonym only, so a collision can't be
    /// resolved by generating again. A generator that maps every value to the same pseudonym
    /// stands in for two values a real one happens to map alike.
    /// </summary>
    private PseudonymAppService CreateSutWithConstantValueDependentGenerator()
    {
        var generator = A.Fake<IValueDependentPseudonymGenerator>();
        A.CallTo(() =>
                generator.GeneratePseudonymsAsync(
                    A<IReadOnlyList<string>>._,
                    A<CancellationToken>._
                )
            )
            .ReturnsLazily(
                (IReadOnlyList<string> values, CancellationToken _) =>
                    Task.FromResult<IReadOnlyList<string>>([.. values.Select(_ => "same")])
            );

        InMemoryPseudonymContext.Namespaces.Add(
            TestNamespace("derivedNamespace", length: 4, method: PseudonymGenerationMethod.Voprf)
        );
        InMemoryPseudonymContext.SaveChanges();
        InMemoryPseudonymContext.ChangeTracker.Clear();

        return CreateSut(new PseudonymizationMethodsLookup(generator));
    }

    [Fact]
    public async Task CreateAsync_WithAValueDependentPseudonymTakenByAnotherValue_ShouldThrowCollision()
    {
        var sut = CreateSutWithConstantValueDependentGenerator();
        await sut.CreateAsync(
            "derivedNamespace",
            "first",
            1,
            new ClaimsPrincipal(),
            CancellationToken.None
        );

        var act = () =>
            sut.CreateAsync(
                "derivedNamespace",
                "second",
                1,
                new ClaimsPrincipal(),
                CancellationToken.None
            );

        await act.Should().ThrowAsync<PseudonymCollisionException>();
        StoredIn("derivedNamespace")
            .Should()
            .ContainSingle()
            .Which.OriginalValue.Should()
            .Be("first");
    }

    [Fact]
    public async Task CreateTrustedBatchAsync_WithValueDependentPseudonymsThatCollide_ShouldThrowCollision()
    {
        var sut = CreateSutWithConstantValueDependentGenerator();
        var @namespace = await FindNamespaceAsync("derivedNamespace");

        var act = () =>
            sut.CreateTrustedBatchAsync(
                [(@namespace, "first"), (@namespace, "second")],
                TestCreator,
                CancellationToken.None
            );

        await act.Should().ThrowAsync<PseudonymCollisionException>();
        // The first value's pseudonym went in with the same round trip and stays: it is correct.
        StoredIn("derivedNamespace").Should().ContainSingle();
    }

    [Fact]
    public async Task CreateIfNotExistBatchAsync_WithAPseudonymValueTakenByAnotherKey_ShouldLeaveThatKeyOut()
    {
        var sut = new PseudonymRepository(ContextFactory);

        var upserted = await sut.CreateIfNotExistBatchAsync(
            [
                new Data.Models.Pseudonym
                {
                    NamespaceName = TinyNamespace,
                    OriginalValue = "a",
                    PseudonymValue = "t_XX",
                },
                new Data.Models.Pseudonym
                {
                    NamespaceName = TinyNamespace,
                    OriginalValue = "b",
                    PseudonymValue = "t_XX",
                },
            ],
            null,
            CancellationToken.None
        );

        upserted.Should().ContainSingle().Which.OriginalValue.Should().Be("a");
        StoredIn(TinyNamespace).Should().ContainSingle().Which.OriginalValue.Should().Be("a");
    }

    [Fact]
    public async Task ImportTrustedBatchAsync_WithAPseudonymValueAlreadyTaken_ShouldReportAConflict()
    {
        InMemoryPseudonymContext.Namespaces.Add(
            TestNamespace("importNamespace", length: 4, method: PseudonymGenerationMethod.External)
        );
        InMemoryPseudonymContext.Pseudonyms.Add(
            new Data.Models.Pseudonym
            {
                NamespaceName = "importNamespace",
                OriginalValue = "holder",
                PseudonymValue = "taken",
                CreatedAt = DateTimeOffset.UtcNow,
                LastUpdatedAt = DateTimeOffset.UtcNow,
            }
        );
        InMemoryPseudonymContext.SaveChanges();
        InMemoryPseudonymContext.ChangeTracker.Clear();
        var sut = CreateSut();

        var results = await sut.ImportTrustedBatchAsync(
            await FindNamespaceAsync("importNamespace"),
            [new PseudonymImportEntry("other", "taken")],
            TestCreator,
            CancellationToken.None
        );

        results
            .Should()
            .ContainSingle()
            .Which.Outcome.Should()
            .Be(PseudonymImportOutcome.PseudonymValueConflict);
        StoredIn("importNamespace").Should().ContainSingle();
    }
}
