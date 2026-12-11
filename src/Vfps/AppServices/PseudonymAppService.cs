using System.Diagnostics.Metrics;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Vfps.Authorization;
using Vfps.Data;
using Vfps.Protos;
using Vfps.PseudonymGenerators;

namespace Vfps.AppServices;

/// <inheritdoc cref="IPseudonymAppService"/>
public class PseudonymAppService(
    INamespaceRepository namespaceRepository,
    IPseudonymRepository pseudonymRepository,
    INamespacePermissionChecker permissionChecker,
    PseudonymizationMethodsLookup methodsLookup,
    IDataProtectionProvider dataProtectionProvider,
    IPrincipalDirectory principalDirectory,
    IPseudonymCountRepository pseudonymCountRepository
) : IPseudonymAppService
{
    private const int DefaultPageSize = 25;

    /// <summary>
    /// The largest page <see cref="ListAsync"/> returns; a larger page_size is lowered to this
    /// rather than refused (AIP-158). Without a ceiling, any caller with read access could ask
    /// for int.MaxValue rows and have the whole namespace - hundreds of millions of rows at the
    /// scale the keyset index is built for - loaded into one request's memory. Matches the batch
    /// listing's limit.
    /// </summary>
    public const int MaxPageSize = 1000;

    /// <summary>
    /// Data Protection purpose for <see cref="ListAsync"/>'s page tokens. The namespace name is
    /// added as a sub-purpose on top, so a token only ever decrypts for the namespace it was
    /// issued for. Changing this string invalidates every token in circulation - harmless, since
    /// a token only lives as long as one client's walk through a listing, but not free.
    /// </summary>
    private const string PageTokenPurpose = "Vfps.AppServices.PseudonymAppService.ListPageToken";

    /// <summary>
    /// The most pseudonyms a single Create may ask to store for one original value. Every
    /// sequence number up to the requested count becomes a four-parameter row of one upsert
    /// statement (see <see cref="PseudonymRepository.BuildSetUpsertSql"/>), and Postgres accepts
    /// at most 65,535 bind parameters per statement, which puts the hard ceiling at 16,383.
    /// </summary>
    public const long MaxCount = 10_000;

    /// <inheritdoc/>
    public async Task<Data.Models.Namespace> GetNamespaceForWriteAsync(
        string namespaceName,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        // Checked before the lookup, so a caller without access can't tell an existing namespace
        // from a missing one.
        if (!await permissionChecker.HasWriteAccessAsync(user, namespaceName, cancellationToken))
        {
            throw new ForbiddenException(
                $"Write access to namespace '{namespaceName}' is required."
            );
        }

        return await namespaceRepository.FindAsync(namespaceName, cancellationToken)
            ?? throw new NamespaceNotFoundException(namespaceName);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Data.Models.Pseudonym>> CreateAsync(
        string namespaceName,
        string originalValue,
        long count,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        var @namespace = await GetNamespaceForWriteAsync(namespaceName, user, cancellationToken);

        return await CreateTrustedAsync(
            @namespace,
            originalValue,
            count,
            PseudonymCreator.For(user),
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Data.Models.Pseudonym>> ResolveAsync(
        string namespaceName,
        string originalValue,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        // Write access, not read - see the interface for why looking a mapping up is gated as
        // though it were creating one.
        var @namespace = await GetNamespaceForWriteAsync(namespaceName, user, cancellationToken);

        return await ResolveTrustedAsync(@namespace, originalValue, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Data.Models.Pseudonym>> ResolveTrustedAsync(
        Data.Models.Namespace @namespace,
        string originalValue,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(originalValue))
        {
            throw new InvalidArgumentException(
                "The original value must not be blank.",
                nameof(originalValue)
            );
        }

        var stored = await FindStoredAsync(@namespace, originalValue, cancellationToken);

        // A value with nothing stored that doesn't match the pattern is rejected as invalid
        // rather than reported as merely absent - it could never be stored as things stand. One
        // that is stored is returned regardless: the pattern can be edited after the namespace
        // was created, and only governs values new to it (see ValidateOriginalValueAsync).
        if (stored.Count == 0 && !MatchesOriginalValueValidation(@namespace, originalValue))
        {
            throw new OriginalValueValidationException(
                @namespace.Name,
                @namespace.OriginalValueValidationRegex!
            );
        }

        return stored;
    }

    // Bounded retries against concurrent appends for the same original value, each of which can
    // claim the sequence number this one picked, and against a generated pseudonym that is
    // already taken in the namespace. A lost attempt costs one more round trip and no extra read:
    // the set it returns already holds the winner's row, so the next attempt picks the number
    // after it, with a freshly generated value. As many as MaxCollisionAttempts, so an append
    // holds up in a filling namespace exactly as long as a Create does.
    private const int MaxAppendAttempts = MaxCollisionAttempts;

    /// <inheritdoc/>
    public async Task<Data.Models.Pseudonym> AppendAsync(
        string namespaceName,
        string originalValue,
        Guid? requestId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        var @namespace = await GetNamespaceForWriteAsync(namespaceName, user, cancellationToken);

        return await AppendTrustedAsync(
            @namespace,
            originalValue,
            requestId,
            PseudonymCreator.For(user),
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<Data.Models.Pseudonym> AppendTrustedAsync(
        Data.Models.Namespace @namespace,
        string originalValue,
        Guid? requestId,
        PseudonymCreator creator,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(originalValue))
        {
            throw new InvalidArgumentException(
                "The original value must not be blank.",
                nameof(originalValue)
            );
        }

        EnsureGeneratesPseudonyms(@namespace);

        // The value-dependent check is the same belt-and-braces guard CreateTrustedAsync has:
        // namespace creation already refuses to pair such a method with AllowsMultiplePseudonyms,
        // and a value-dependent method could only ever "append" the pseudonym already stored.
        if (
            !@namespace.AllowsMultiplePseudonyms
            || PseudonymizationMethodsLookup.IsValueDependent(@namespace.PseudonymGenerationMethod)
        )
        {
            throw new MultiplePseudonymsNotAllowedException(@namespace.Name);
        }

        // A retry of a call that already went through. Checked before validating the value:
        // the earlier call validated it, and the value now has a pseudonym, which is all the
        // validations below would have it need.
        if (
            requestId is { } id
            && await FindAppendedByRequestIdAsync(@namespace, originalValue, id, cancellationToken)
                is { } earlier
        )
        {
            return earlier;
        }

        await ValidateOriginalValueAsync(@namespace, originalValue, cancellationToken);
        await ValidateParentAsync(@namespace, [originalValue], cancellationToken);

        var stored = await pseudonymRepository.FindAllByOriginalValueAsync(
            @namespace.Name,
            originalValue,
            cancellationToken
        );

        var createdById = await principalDirectory.GetCreatorIdAsync(creator, cancellationToken);

        for (var attempt = 0; attempt < MaxAppendAttempts; attempt++)
        {
            var candidate = new Data.Models.Pseudonym
            {
                NamespaceName = @namespace.Name,
                OriginalValue = originalValue,
                PseudonymValue = GenerateUniquePseudonymValue(
                    @namespace,
                    stored.Select(p => p.PseudonymValue).ToHashSet(StringComparer.Ordinal)
                ),
                SequenceNumber = stored.Count == 0 ? 0 : stored.Max(p => p.SequenceNumber) + 1,
                AppendRequestId = requestId,
            };

            stored = await pseudonymRepository.CreateSetIfNotExistAsync(
                @namespace,
                [candidate],
                createdById,
                cancellationToken
            );

            // Matched on the value as well as the sequence number: a concurrent append that won
            // the same sequence number stored a row there too, just not this one.
            var appended = stored.FirstOrDefault(p =>
                p.SequenceNumber == candidate.SequenceNumber
                && p.PseudonymValue == candidate.PseudonymValue
            );
            if (appended is not null)
            {
                return appended;
            }

            // Another attempt with the same request id - a retry racing the call it retries - may
            // have stored its pseudonym between the check above and this insert, which the unique
            // index on the request id turns this one away for. Answer with what that attempt
            // stored. Otherwise the candidate lost its sequence number to a concurrent append, or
            // its value was already taken: the next attempt tries again with a fresh one of each.
            if (
                requestId is { } retriedId
                && await FindAppendedByRequestIdAsync(
                    @namespace,
                    originalValue,
                    retriedId,
                    cancellationToken
                )
                    is { } racing
            )
            {
                return racing;
            }

            // A sequence number nobody else won, yet nothing stored there: the value was taken.
            if (!stored.Any(p => p.SequenceNumber == candidate.SequenceNumber))
            {
                RecordCollisions(@namespace, 1);
            }
        }

        throw new PseudonymUpsertFailedException(@namespace.Name);
    }

    /// <summary>
    /// The pseudonym an earlier Append with <paramref name="requestId"/> stored, if there was
    /// one - provided it was for the same original value. One stored for another value is a
    /// client error, and is reported without revealing anything about it.
    /// </summary>
    private async Task<Data.Models.Pseudonym?> FindAppendedByRequestIdAsync(
        Data.Models.Namespace @namespace,
        string originalValue,
        Guid requestId,
        CancellationToken cancellationToken
    )
    {
        var earlier = await pseudonymRepository.FindByAppendRequestIdAsync(
            @namespace.Name,
            requestId,
            cancellationToken
        );

        if (
            earlier is not null
            && !string.Equals(earlier.OriginalValue, originalValue, StringComparison.Ordinal)
        )
        {
            throw new AppendRequestIdConflictException(@namespace.Name, requestId);
        }

        return earlier;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Data.Models.Pseudonym>> CreateTrustedAsync(
        Data.Models.Namespace @namespace,
        string originalValue,
        long count,
        PseudonymCreator creator,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(originalValue))
        {
            throw new InvalidArgumentException(
                "The original value must not be blank.",
                nameof(originalValue)
            );
        }

        EnsureGeneratesPseudonyms(@namespace);

        if (count is < 1 or > MaxCount)
        {
            throw new InvalidArgumentException(
                $"count must be between 1 and {MaxCount}.",
                nameof(count)
            );
        }

        if (count > 1 && !@namespace.AllowsMultiplePseudonyms)
        {
            throw new MultiplePseudonymsNotAllowedException(@namespace.Name);
        }

        await ValidateOriginalValueAsync(@namespace, originalValue, cancellationToken);

        // Checked before anything is looked up or stored, so a value missing from the parent is
        // rejected the same way whether or not a pseudonym for it happens to exist already.
        await ValidateParentAsync(@namespace, [originalValue], cancellationToken);

        List<Data.Models.Pseudonym> candidates;

        if (PseudonymizationMethodsLookup.IsValueDependent(@namespace.PseudonymGenerationMethod))
        {
            // Exactly one pseudonym exists for a given value under a value-dependent method, so
            // there is no growing to do and nothing to retry against a collision. Namespace
            // creation refuses to pair such a method with AllowsMultiplePseudonyms, which is what
            // keeps count above 1 from reaching here; the guard stays because an existing
            // namespace's method could change meaning under a future migration, and silently
            // storing the same value twice under different sequence numbers would be worse than
            // failing.
            if (count > 1)
            {
                throw new MultiplePseudonymsNotAllowedException(@namespace.Name);
            }

            // Looked up before generating, unlike the random methods below: evaluating a
            // value-dependent method is a round trip to the VOPRF server, which a value that's
            // already stored shouldn't pay for.
            var existing = await FindStoredAsync(@namespace, originalValue, cancellationToken);
            if (existing.Count > 0)
            {
                return existing;
            }

            candidates =
            [
                new Data.Models.Pseudonym
                {
                    NamespaceName = @namespace.Name,
                    OriginalValue = originalValue,
                    PseudonymValue = await GenerateFromValueAsync(
                        @namespace,
                        originalValue,
                        cancellationToken
                    ),
                    SequenceNumber = 0,
                },
            ];
        }
        else
        {
            // A candidate for every sequence number up to count, not just the missing ones:
            // CreateSetIfNotExistAsync keeps whichever are already stored and returns the whole
            // stored set in the same round trip, so there's no need to read what's there first.
            // That also keeps grow-to-N idempotent - a count at or below what's already stored
            // inserts nothing, and existing pseudonyms are never regenerated or truncated.
            // Candidates are kept unique among themselves here; CreateSetIfNotExistAsync skips any
            // whose value is already taken in the namespace, which the loop below regenerates.
            var knownPseudonymValues = new HashSet<string>(StringComparer.Ordinal);
            // The cast is safe: count is at most MaxCount.
            candidates = new List<Data.Models.Pseudonym>((int)count);
            for (long sequenceNumber = 0; sequenceNumber < count; sequenceNumber++)
            {
                candidates.Add(
                    new Data.Models.Pseudonym
                    {
                        NamespaceName = @namespace.Name,
                        OriginalValue = originalValue,
                        PseudonymValue = GenerateUniquePseudonymValue(
                            @namespace,
                            knownPseudonymValues
                        ),
                        SequenceNumber = sequenceNumber,
                    }
                );
            }
        }

        var createdById = await principalDirectory.GetCreatorIdAsync(creator, cancellationToken);
        var isValueDependent = PseudonymizationMethodsLookup.IsValueDependent(
            @namespace.PseudonymGenerationMethod
        );

        for (var attempt = 1; ; attempt++)
        {
            var stored = await pseudonymRepository.CreateSetIfNotExistAsync(
                @namespace,
                candidates,
                createdById,
                cancellationToken
            );

            // Every sequence number below count must be stored, not merely count rows: a skipped
            // candidate leaves a gap, and the set can also hold sequence numbers at or above count
            // (from an earlier, larger Create, or an import).
            var storedSequenceNumbers = stored.Select(p => p.SequenceNumber).ToHashSet();
            var missing = candidates
                .Where(c => !storedSequenceNumbers.Contains(c.SequenceNumber))
                .ToList();
            if (missing.Count == 0)
            {
                return stored;
            }

            // A missing candidate's pseudonym value was already taken in the namespace - by
            // another original value, or by this one under another sequence number - and the
            // repository has already ridden out a concurrent writer racing the same key. A
            // value-dependent method would only produce the same pseudonym again.
            if (isValueDependent || attempt >= MaxCollisionAttempts)
            {
                throw new PseudonymCollisionException(@namespace.Name, isValueDependent);
            }

            RecordCollisions(@namespace, missing.Count);

            // Only the missing sequence numbers are sent again, each with a fresh value that
            // differs from every one stored for this original value and every one tried so far.
            var knownPseudonymValues = stored
                .Select(p => p.PseudonymValue)
                .Concat(candidates.Select(c => c.PseudonymValue))
                .ToHashSet(StringComparer.Ordinal);
            candidates =
            [
                .. missing.Select(c => new Data.Models.Pseudonym
                {
                    NamespaceName = c.NamespaceName,
                    OriginalValue = c.OriginalValue,
                    PseudonymValue = GenerateUniquePseudonymValue(@namespace, knownPseudonymValues),
                    SequenceNumber = c.SequenceNumber,
                }),
            ];
        }
    }

    /// <summary>
    /// How many times a generated pseudonym that turned out to be taken in its namespace is
    /// replaced by a fresh one before the call gives up with a
    /// <see cref="PseudonymCollisionException"/>. Each attempt fails with a probability of about
    /// the namespace's fill ratio - its pseudonym count over the number of distinct pseudonyms its
    /// method and length allow - so giving up takes that ratio to the tenth power: one in a
    /// billion at 12.5% full, one in a thousand at half full.
    /// </summary>
    internal const int MaxCollisionAttempts = 10;

    private static readonly Counter<long> PseudonymCollisions = Program.Meter.CreateCounter<long>(
        "vfps.pseudonym.collisions",
        unit: "{pseudonym}",
        description: "Number of generated pseudonyms that were already taken in their namespace and had to be generated again."
    );

    private static void RecordCollisions(Data.Models.Namespace @namespace, int count) =>
        PseudonymCollisions.Add(
            count,
            new KeyValuePair<string, object?>("namespace", @namespace.Name)
        );

    /// <summary>
    /// Resolves every held-back value-dependent entry in as few round trips as possible.
    /// </summary>
    /// <remarks>
    /// Deduplicated by original value rather than by (namespace, value): the generator's output
    /// depends only on the value, so the same value needed by two namespaces costs one evaluation
    /// and differs only in the prefix and suffix each namespace adds afterwards.
    /// </remarks>
    private async Task GenerateDeferredAsync(
        List<(
            (string Namespace, string OriginalValue) Key,
            Data.Models.Namespace Namespace
        )> deferred,
        Dictionary<(string Namespace, string OriginalValue), Data.Models.Pseudonym> distinctByKey,
        CancellationToken cancellationToken
    )
    {
        using var activity = Program.ActivitySource.StartActivity("GeneratePseudonymBatchDerived");

        var distinctValues = new List<string>();
        var indexByValue = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, _) in deferred)
        {
            if (indexByValue.TryAdd(key.OriginalValue, distinctValues.Count))
            {
                distinctValues.Add(key.OriginalValue);
            }
        }

        activity?.SetTag("DistinctValueCount", distinctValues.Count);

        // Every value-dependent method shares the one generator, so this is a single call
        // regardless of how many namespaces the chunk spans.
        var generator = methodsLookup.GetValueDependentGenerator(
            deferred[0].Namespace.PseudonymGenerationMethod
        );
        var generated = await generator.GeneratePseudonymsAsync(distinctValues, cancellationToken);

        if (generated.Count != distinctValues.Count)
        {
            throw new PseudonymUpsertFailedException(deferred[0].Namespace.Name);
        }

        foreach (var (key, @namespace) in deferred)
        {
            var value = generated[indexByValue[key.OriginalValue]];

            distinctByKey[key] = new Data.Models.Pseudonym
            {
                NamespaceName = @namespace.Name,
                OriginalValue = key.OriginalValue,
                PseudonymValue = @namespace.PseudonymPrefix + value + @namespace.PseudonymSuffix,
            };
        }
    }

    /// <summary>
    /// One pseudonym derived from the original value itself, by whatever service backs the
    /// namespace's method. Unlike the random generators this can fail for reasons unrelated to
    /// the value - the VOPRF server being unreachable, or answering under a key the configured
    /// public key does not verify - and those failures propagate rather than being retried here.
    /// </summary>
    private async Task<string> GenerateFromValueAsync(
        Data.Models.Namespace @namespace,
        string originalValue,
        CancellationToken cancellationToken
    )
    {
        using var activity = Program.ActivitySource.StartActivity("GeneratePseudonym");
        activity?.SetTag("Method", @namespace.PseudonymGenerationMethod.ToString());

        var generator = methodsLookup.GetValueDependentGenerator(
            @namespace.PseudonymGenerationMethod
        );
        var generated = await generator.GeneratePseudonymsAsync([originalValue], cancellationToken);

        return @namespace.PseudonymPrefix + generated[0] + @namespace.PseudonymSuffix;
    }

    // Bounded retries against an in-batch collision - astronomically unlikely for any registered
    // (all non-deterministic) generator at a realistic length, but a real possibility now that
    // several values are generated for the same original value in one call, rather than each
    // value being generated independently across the whole table.
    private const int MaxGenerationAttempts = 5;

    private string GenerateUniquePseudonymValue(
        Data.Models.Namespace @namespace,
        HashSet<string> knownPseudonymValues
    )
    {
        for (var attempt = 0; attempt < MaxGenerationAttempts; attempt++)
        {
            string pseudonymValue;
            using (var activity = Program.ActivitySource.StartActivity("GeneratePseudonym"))
            {
                activity?.SetTag("Method", @namespace.PseudonymGenerationMethod.ToString());
                pseudonymValue = methodsLookup.Generate(
                    @namespace.PseudonymGenerationMethod,
                    @namespace.PseudonymLength
                );
            }
            pseudonymValue =
                @namespace.PseudonymPrefix + pseudonymValue + @namespace.PseudonymSuffix;

            if (knownPseudonymValues.Add(pseudonymValue))
            {
                return pseudonymValue;
            }
        }

        throw new PseudonymUpsertFailedException(@namespace.Name);
    }

    /// <inheritdoc/>
    public async Task<
        IReadOnlyDictionary<(string Namespace, string OriginalValue), Data.Models.Pseudonym>
    > CreateTrustedBatchAsync(
        IReadOnlyList<(Data.Models.Namespace Namespace, string OriginalValue)> requests,
        PseudonymCreator creator,
        CancellationToken cancellationToken
    )
    {
        if (requests.Count == 0)
        {
            return new Dictionary<(string, string), Data.Models.Pseudonym>();
        }

        // Before the generation loop rather than after it: the parent-existence check has to
        // run - and reject - before any pseudonym is generated. One round trip per distinct
        // validating parent namespace rather than one per row: a CSV chunk is typically thousands
        // of rows against a handful of namespaces. Blank values are excluded so they still fail
        // with the blank-value InvalidArgumentException below rather than being reported as missing
        // from the parent.
        foreach (var group in requests.GroupBy(r => r.Namespace.Name, StringComparer.Ordinal))
        {
            await ValidateParentAsync(
                group.First().Namespace,
                [
                    .. group
                        .Select(r => r.OriginalValue)
                        .Where(v => !string.IsNullOrWhiteSpace(v))
                        .Distinct(StringComparer.Ordinal),
                ],
                cancellationToken
            );
        }

        await ValidateOriginalValuesAsync(requests, cancellationToken);

        // Dedupe up front - a CSV chunk routinely repeats the same value (e.g. a patient ID
        // column), and there's no reason to generate a candidate pseudonym or send a duplicate
        // row over the wire more than once per chunk. The first candidate generated for a given
        // key wins; duplicates just look it up once resolved below.
        var distinctByKey =
            new Dictionary<(string Namespace, string OriginalValue), Data.Models.Pseudonym>();

        // Deferred entries are not in distinctByKey yet, so they need their own set to dedupe
        // against - a CSV chunk repeats the same value constantly.
        var deferredKeys = new HashSet<(string Namespace, string OriginalValue)>();

        // One span for the whole batch's generation, tagged with how many values it covered -
        // deliberately not one per value as the single-value path does (see
        // GenerateUniquePseudonymValue). This loop runs once per CSV chunk, so at the default
        // batch size a per-value span would be a thousand spans per chunk and millions over a
        // large job: enough to swamp the collector, and enough to make the job's own trace
        // unreadable, all to time an in-memory call that has never been the thing worth looking
        // at here. The aggregate is what that question actually needs, and the per-method
        // breakdown already exists as a continuously-run microbenchmark (Vfps.Benchmarks).
        // Value-dependent methods are held back from the loop below and resolved together
        // afterwards: their generator talks to another service, and a call per value would turn
        // one chunk into a thousand round trips.
        var deferred =
            new List<(
                (string Namespace, string OriginalValue) Key,
                Data.Models.Namespace Namespace
            )>();

        using (var activity = Program.ActivitySource.StartActivity("GeneratePseudonymBatch"))
        {
            foreach (var (@namespace, originalValue) in requests)
            {
                if (string.IsNullOrWhiteSpace(originalValue))
                {
                    throw new InvalidArgumentException(
                        "The original value must not be blank.",
                        nameof(requests)
                    );
                }

                EnsureGeneratesPseudonyms(@namespace);

                var key = (@namespace.Name, originalValue);
                if (distinctByKey.ContainsKey(key) || deferredKeys.Contains(key))
                {
                    continue;
                }

                if (
                    PseudonymizationMethodsLookup.IsValueDependent(
                        @namespace.PseudonymGenerationMethod
                    )
                )
                {
                    deferredKeys.Add(key);
                    deferred.Add((key, @namespace));
                    continue;
                }

                var pseudonymValue = methodsLookup.Generate(
                    @namespace.PseudonymGenerationMethod,
                    @namespace.PseudonymLength
                );
                pseudonymValue =
                    @namespace.PseudonymPrefix + pseudonymValue + @namespace.PseudonymSuffix;

                // SequenceNumber left at its default (0) - this batch path always targets the first
                // pseudonym for an original value, same as CreateTrustedAsync's single-value overload.
                // For a multi-psn namespace that already has additional (sequence > 0) pseudonyms
                // stored via the dedicated count-aware create path, those are left untouched; this
                // path only ever creates/reads sequence 0.
                distinctByKey[key] = new Data.Models.Pseudonym
                {
                    NamespaceName = @namespace.Name,
                    OriginalValue = originalValue,
                    PseudonymValue = pseudonymValue,
                };
            }

            activity?.SetTag("GeneratedCount", distinctByKey.Count);
        }

        if (deferred.Count > 0)
        {
            await GenerateDeferredAsync(deferred, distinctByKey, cancellationToken);
        }

        var createdById = await principalDirectory.GetCreatorIdAsync(creator, cancellationToken);
        var namespaceByName = requests
            .Select(r => r.Namespace)
            .DistinctBy(n => n.Name, StringComparer.Ordinal)
            .ToDictionary(n => n.Name, StringComparer.Ordinal);

        var result = new Dictionary<(string, string), Data.Models.Pseudonym>();
        var pending = distinctByKey;
        for (var attempt = 1; ; attempt++)
        {
            var upserted = await pseudonymRepository.CreateIfNotExistBatchAsync(
                [.. pending.Values],
                createdById,
                cancellationToken
            );

            foreach (var pseudonym in upserted)
            {
                var key = (pseudonym.NamespaceName, pseudonym.OriginalValue);
                result[key] = pseudonym;
                pending.Remove(key);
            }

            if (pending.Count == 0)
            {
                return result;
            }

            // What's left had its pseudonym value taken - by a value stored earlier, or by
            // another row of this very batch, which two random draws can produce as well. The
            // repository has already ridden out a concurrent writer racing the same key. Every
            // such key gets a fresh value and the lot goes round again, still as one round trip;
            // the database, not a set kept here, is what decides whether a value is free.
            foreach (var (key, collided) in pending)
            {
                var @namespace = namespaceByName[key.Namespace];
                var isValueDependent = PseudonymizationMethodsLookup.IsValueDependent(
                    @namespace.PseudonymGenerationMethod
                );
                if (isValueDependent || attempt >= MaxCollisionAttempts)
                {
                    throw new PseudonymCollisionException(@namespace.Name, isValueDependent);
                }

                RecordCollisions(@namespace, 1);
                collided.PseudonymValue =
                    @namespace.PseudonymPrefix
                    + methodsLookup.Generate(
                        @namespace.PseudonymGenerationMethod,
                        @namespace.PseudonymLength
                    )
                    + @namespace.PseudonymSuffix;
            }
        }
    }

    /// <inheritdoc/>
    public async Task<Data.Models.Pseudonym> ImportAsync(
        string namespaceName,
        string originalValue,
        string pseudonymValue,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        if (!await permissionChecker.HasWriteAccessAsync(user, namespaceName, cancellationToken))
        {
            throw new ForbiddenException(
                $"Write access to namespace '{namespaceName}' is required."
            );
        }

        var @namespace =
            await namespaceRepository.FindAsync(namespaceName, cancellationToken)
            ?? throw new NamespaceNotFoundException(namespaceName);

        if (!PseudonymizationMethodsLookup.IsExternal(@namespace.PseudonymGenerationMethod))
        {
            throw new NamespaceNotExternalException(@namespace.Name);
        }

        // Checked here rather than left to ImportTrustedBatchAsync, which treats a blank value as
        // a caller bug and throws the same InvalidArgumentException - but this is the API boundary, so
        // the parameter name in the message should be the one the caller can act on.
        if (string.IsNullOrWhiteSpace(originalValue))
        {
            throw new InvalidArgumentException(
                "The original value must not be blank.",
                nameof(originalValue)
            );
        }

        if (string.IsNullOrWhiteSpace(pseudonymValue))
        {
            throw new InvalidArgumentException(
                "The pseudonym value must not be blank.",
                nameof(pseudonymValue)
            );
        }

        var result = (
            await ImportTrustedBatchAsync(
                @namespace,
                [new PseudonymImportEntry(originalValue, pseudonymValue)],
                PseudonymCreator.For(user),
                cancellationToken
            )
        )[0];

        switch (result.Outcome)
        {
            case PseudonymImportOutcome.Imported:
            case PseudonymImportOutcome.AlreadyPresent:
                break;
            case PseudonymImportOutcome.InvalidOriginalValue:
                throw new OriginalValueValidationException(
                    @namespace.Name,
                    @namespace.OriginalValueValidationRegex!
                );
            case PseudonymImportOutcome.ParentValueMissing:
                throw new ParentPseudonymNotFoundException(@namespace.Name, @namespace.ParentName!);
            default:
                throw new PseudonymConflictException(@namespace.Name, result.Outcome);
        }

        var stored = await pseudonymRepository.FindAllByOriginalValueAsync(
            @namespace.Name,
            originalValue,
            cancellationToken
        );

        return stored.FirstOrDefault(p =>
                string.Equals(p.PseudonymValue, pseudonymValue, StringComparison.Ordinal)
            ) ?? throw new PseudonymUpsertFailedException(@namespace.Name);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PseudonymImportResult>> ImportTrustedBatchAsync(
        Data.Models.Namespace @namespace,
        IReadOnlyList<PseudonymImportEntry> entries,
        PseudonymCreator creator,
        CancellationToken cancellationToken
    )
    {
        if (entries.Count == 0)
        {
            return [];
        }

        // Blank values are the caller's bug rather than a data problem to report per row - the
        // import job runner drops blank/placeholder cells before ever getting here (see
        // CsvPseudonymizationJobRunner.IsMissingValue), so reaching this means something else
        // built the batch wrong. Same reasoning as CreateTrustedBatchAsync's own blank check.
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.OriginalValue))
            {
                throw new InvalidArgumentException(
                    "The original value must not be blank.",
                    nameof(entries)
                );
            }

            if (string.IsNullOrWhiteSpace(entry.PseudonymValue))
            {
                throw new InvalidArgumentException(
                    "The pseudonym value must not be blank.",
                    nameof(entries)
                );
            }
        }

        var distinctOriginalValues = entries
            .Select(e => e.OriginalValue)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Held from the first read of what's stored until the insert has landed: every row below
        // is classified against that stored state, which is only still true at write time if no
        // other import into this namespace - on this replica or any other - wrote in between.
        // Without it, two imports could both find the same pseudonym value free and both store it
        // for different original values, leaving its reverse lookup ambiguous; or, in a multi-psn
        // namespace, both pick the same next sequence number for one original value.
        await using var importLock = await pseudonymRepository.AcquireImportLockAsync(
            @namespace.Name,
            cancellationToken
        );

        // Everything already stored for the original values this batch touches, so each row can
        // be classified against it without a round trip of its own. Also seeds the next free
        // sequence number per original value for a multi-psn namespace: one past the highest one
        // stored.
        var storedPseudonymValuesByOriginal = new Dictionary<string, HashSet<string>>(
            StringComparer.Ordinal
        );
        var nextSequenceByOriginal = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (
            var stored in await pseudonymRepository.FindAllByOriginalValuesAsync(
                @namespace.Name,
                distinctOriginalValues,
                cancellationToken
            )
        )
        {
            if (!storedPseudonymValuesByOriginal.TryGetValue(stored.OriginalValue, out var values))
            {
                values = [with(StringComparer.Ordinal)];
                storedPseudonymValuesByOriginal[stored.OriginalValue] = values;
            }

            values.Add(stored.PseudonymValue);
            nextSequenceByOriginal[stored.OriginalValue] =
                Math.Max(
                    nextSequenceByOriginal.GetValueOrDefault(stored.OriginalValue),
                    stored.SequenceNumber
                ) + 1;
        }

        // Which of the pseudonym values being imported are already in use in this namespace.
        // Deliberately only asks *whether* they exist rather than what they map to: knowing which
        // original value holds one is a reverse lookup, and this path is gated on write access.
        var takenPseudonymValues = await pseudonymRepository.FilterExistingPseudonymValuesAsync(
            @namespace.Name,
            [.. entries.Select(e => e.PseudonymValue).Distinct(StringComparer.Ordinal)],
            cancellationToken
        );

        var missingFromParent = await FindValuesMissingFromParentAsync(
            @namespace,
            distinctOriginalValues,
            cancellationToken
        );

        // Captured before the loop below adds this batch's own values to the dictionary: only a
        // value that was already stored is exempt from the validation regex.
        var alreadyStoredOriginalValues = storedPseudonymValuesByOriginal.Keys.ToHashSet(
            StringComparer.Ordinal
        );

        var outcomes = new PseudonymImportOutcome?[entries.Count];
        var candidates = new List<Data.Models.Pseudonym>();
        var candidateEntryIndexes = new List<int>();
        var claimedPseudonymValues = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < entries.Count; i++)
        {
            var (originalValue, pseudonymValue) = entries[i];

            if (missingFromParent.Contains(originalValue))
            {
                outcomes[i] = PseudonymImportOutcome.ParentValueMissing;
                continue;
            }

            if (
                !alreadyStoredOriginalValues.Contains(originalValue)
                && !MatchesOriginalValueValidation(@namespace, originalValue)
            )
            {
                outcomes[i] = PseudonymImportOutcome.InvalidOriginalValue;
                continue;
            }

            if (!storedPseudonymValuesByOriginal.TryGetValue(originalValue, out var knownForValue))
            {
                knownForValue = [with(StringComparer.Ordinal)];
                storedPseudonymValuesByOriginal[originalValue] = knownForValue;
            }

            // Checked before anything else below, so re-running the same import file - or a file
            // repeating the same pair - is a clean no-op rather than a pile of conflicts.
            if (knownForValue.Contains(pseudonymValue))
            {
                outcomes[i] = PseudonymImportOutcome.AlreadyPresent;
                continue;
            }

            var nextSequence = nextSequenceByOriginal.GetValueOrDefault(originalValue);
            if (nextSequence > 0 && !@namespace.AllowsMultiplePseudonyms)
            {
                outcomes[i] = PseudonymImportOutcome.OriginalValueConflict;
                continue;
            }

            // Both halves of the same rule: the pseudonym is already in the namespace, or an
            // earlier row in this very batch just claimed it for a different original value.
            // Either way storing it would leave two original values behind one pseudonym, making
            // that pseudonym's reverse lookup ambiguous.
            if (
                takenPseudonymValues.Contains(pseudonymValue)
                || !claimedPseudonymValues.Add(pseudonymValue)
            )
            {
                outcomes[i] = PseudonymImportOutcome.PseudonymValueConflict;
                continue;
            }

            knownForValue.Add(pseudonymValue);
            nextSequenceByOriginal[originalValue] = nextSequence + 1;
            candidateEntryIndexes.Add(i);
            candidates.Add(
                new Data.Models.Pseudonym
                {
                    NamespaceName = @namespace.Name,
                    OriginalValue = originalValue,
                    PseudonymValue = pseudonymValue,
                    SequenceNumber = nextSequence,
                }
            );
        }

        if (candidates.Count > 0)
        {
            var createdById = await principalDirectory.GetCreatorIdAsync(
                creator,
                cancellationToken
            );
            var upserted = await pseudonymRepository.CreateIfNotExistBatchAsync(
                candidates,
                createdById,
                cancellationToken
            );
            var storedByKey = upserted.ToDictionary(
                p => (p.OriginalValue, p.SequenceNumber),
                p => p.PseudonymValue
            );

            for (var c = 0; c < candidates.Count; c++)
            {
                var candidate = candidates[c];

                // The upsert never overwrites, so a concurrent writer that got to this exact key
                // first leaves it returning *their* value instead of ours - report the collision
                // rather than claiming an import that didn't happen. A key with nothing returned
                // at all lost its pseudonym value instead: a Create, which doesn't take the import
                // lock, stored it for another original value after it was found free above.
                outcomes[candidateEntryIndexes[c]] = storedByKey.TryGetValue(
                    (candidate.OriginalValue, candidate.SequenceNumber),
                    out var storedValue
                )
                    ? string.Equals(storedValue, candidate.PseudonymValue, StringComparison.Ordinal)
                        ? PseudonymImportOutcome.Imported
                        : PseudonymImportOutcome.OriginalValueConflict
                    : PseudonymImportOutcome.PseudonymValueConflict;
            }
        }

        return
        [
            .. entries.Select(
                (entry, i) =>
                    new PseudonymImportResult(
                        entry,
                        outcomes[i]
                            // Unreachable: every branch of the loop above assigns an outcome, and
                            // every index it skipped is covered by candidateEntryIndexes. Asserted
                            // rather than defaulted, so a future edit that misses a path shows up
                            // as a failed job instead of a silent "Imported" for a row that never
                            // was.
                            ?? throw new InvalidOperationException(
                                $"Import entry {i} was left unclassified."
                            )
                    )
            ),
        ];
    }

    /// <inheritdoc/>
    public async Task<PseudonymPageDto> ListAsync(
        string namespaceName,
        int pageSize,
        string? pageToken,
        bool includeTotalSize,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        var _ =
            await namespaceRepository.FindAsync(namespaceName, cancellationToken)
            ?? throw new NamespaceNotFoundException(namespaceName);
        if (!await permissionChecker.HasReadAccessAsync(user, namespaceName, cancellationToken))
        {
            throw new ForbiddenException(
                $"Read access to namespace '{namespaceName}' is required."
            );
        }

        var effectivePageSize = pageSize <= 0 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);
        var cursor = DecodeCursor(namespaceName, pageToken);

        var pseudonyms = await pseudonymRepository.ListByNamespaceAsync(
            namespaceName,
            cursor,
            effectivePageSize,
            cancellationToken
        );

        // Same "did we get a full page" heuristic as before this rewrite: if fewer than a full
        // page came back there's no next page. Imprecise only when the total count is an exact
        // multiple of the page size (one extra empty-result round trip) - an existing, accepted
        // trade-off, not a new one.
        string? nextPageToken = null;
        if (pseudonyms.Count == effectivePageSize)
        {
            var last = pseudonyms[^1];
            nextPageToken = EncodeCursor(
                namespaceName,
                new PseudonymPageCursor(last.CreatedAt, last.OriginalValue, last.SequenceNumber)
            );
        }

        long? totalSize = includeTotalSize
            ? await pseudonymRepository.CountByNamespaceAsync(namespaceName, cancellationToken)
            : null;

        var items = pseudonyms
            .Select(p => new PseudonymSummaryDto(
                p.NamespaceName,
                p.PseudonymValue,
                p.CreatedAt,
                p.LastUpdatedAt
            ))
            .ToList();

        return new PseudonymPageDto(items, nextPageToken, totalSize);
    }

    /// <inheritdoc/>
    public async Task<PseudonymSearchPageDto> SearchAsync(
        string namespaceName,
        string? searchText,
        int skip,
        int take,
        bool includeTotalCount,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        var _ =
            await namespaceRepository.FindAsync(namespaceName, cancellationToken)
            ?? throw new NamespaceNotFoundException(namespaceName);
        // Both checks come from one resolve: read gates the search at all, reverse-lookup
        // decides whether the original values are included in what comes back.
        var permissions = await permissionChecker.ResolveAsync(user, cancellationToken);
        if (!permissions.HasReadAccess(namespaceName))
        {
            throw new ForbiddenException(
                $"Read access to namespace '{namespaceName}' is required."
            );
        }

        var canRevealOriginalValues = permissions.HasReverseLookupAccess(namespaceName);
        var effectiveTake = take <= 0 ? DefaultPageSize : take;
        var isUnfiltered = string.IsNullOrWhiteSpace(searchText);

        var (pseudonyms, totalCount) = await pseudonymRepository.SearchByNamespaceAsync(
            namespaceName,
            searchText,
            canRevealOriginalValues,
            Math.Max(skip, 0),
            effectiveTake,
            // The unfiltered list's total is CountAsync's, which for a large namespace doesn't
            // count at all.
            includeTotalCount && !isUnfiltered,
            cancellationToken
        );
        if (includeTotalCount && isUnfiltered)
        {
            totalCount = await CountForDisplayAsync(namespaceName, cancellationToken);
        }

        // One lookup for the whole page: a page rarely holds more than a couple of creators.
        var creators = await principalDirectory.DescribeCreatorsAsync(
            pseudonyms.Select(p => p.CreatedById).OfType<long>(),
            cancellationToken
        );

        var items = pseudonyms
            .Select(p =>
            {
                var createdBy = p.CreatedById is { } id ? creators.GetValueOrDefault(id) : null;
                return new PseudonymSearchItemDto(
                    p.NamespaceName,
                    p.PseudonymValue,
                    canRevealOriginalValues ? p.OriginalValue : null,
                    p.CreatedAt,
                    p.LastUpdatedAt,
                    createdBy?.Name,
                    createdBy?.BatchId
                );
            })
            .ToList();

        return new PseudonymSearchPageDto(items, totalCount);
    }

    /// <summary>
    /// From how many pseudonyms on, as last stored by the recompute behind the pseudonym count
    /// metric, <see cref="CountAsync"/> returns that stored count instead of counting. A count
    /// reads the whole namespace: 3s for 100 million pseudonyms on an idle server, 15s to over
    /// 30s while they were being created at full speed (website/benchmarks.md). The stored
    /// count is free to read, and at most one recompute interval old. Below this, a count takes
    /// tens of milliseconds at most and is exact, which matters most while a namespace is still
    /// small: one created minutes ago has no stored count yet, or a stored count of zero.
    /// </summary>
    internal const long StoredCountThreshold = 1_000_000;

    /// <inheritdoc/>
    public async Task<long> CountAsync(
        string namespaceName,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        // removing the `var _` causes: "error CS0201: Only assignment, call, increment, decrement,
        //  await, and new object expressions can be used as a statement"
        var _ =
            await namespaceRepository.FindAsync(namespaceName, cancellationToken)
            ?? throw new NamespaceNotFoundException(namespaceName);
        if (!await permissionChecker.HasReadAccessAsync(user, namespaceName, cancellationToken))
        {
            throw new ForbiddenException(
                $"Read access to namespace '{namespaceName}' is required."
            );
        }

        return await CountForDisplayAsync(namespaceName, cancellationToken);
    }

    private async Task<long> CountForDisplayAsync(
        string namespaceName,
        CancellationToken cancellationToken
    )
    {
        var stored = await pseudonymCountRepository.FindAsync(namespaceName, cancellationToken);
        return stored is { Count: >= StoredCountThreshold }
            ? stored.Count
            : await pseudonymRepository.CountByNamespaceAsync(namespaceName, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Data.Models.Pseudonym?> ReverseLookupAsync(
        string namespaceName,
        string pseudonymValue,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        if (
            !await permissionChecker.HasReverseLookupAccessAsync(
                user,
                namespaceName,
                cancellationToken
            )
        )
        {
            throw new ForbiddenException(
                $"Reverse-lookup access to namespace '{namespaceName}' is required."
            );
        }

        return await pseudonymRepository.FindByPseudonymValueAsync(
            namespaceName,
            pseudonymValue,
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<
        IReadOnlyDictionary<(string Namespace, string PseudonymValue), Data.Models.Pseudonym>
    > ReverseLookupTrustedBatchAsync(
        IReadOnlyList<(Data.Models.Namespace Namespace, string PseudonymValue)> requests,
        CancellationToken cancellationToken
    )
    {
        var resolved =
            new Dictionary<(string Namespace, string PseudonymValue), Data.Models.Pseudonym>();

        if (requests.Count == 0)
        {
            return resolved;
        }

        // One round trip per distinct namespace rather than per value: the lookup is
        // namespace-scoped (it rides the (namespace_name, pseudonym_value) index), so a chunk
        // touching a single namespace - the overwhelmingly common case - costs exactly one.
        // Distinct values only, so a value repeated across the chunk is not asked for twice.
        foreach (var group in requests.GroupBy(r => r.Namespace.Name, StringComparer.Ordinal))
        {
            var values = group
                .Select(r => r.PseudonymValue)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            foreach (
                var pseudonym in await pseudonymRepository.FindAllByPseudonymValuesAsync(
                    group.Key,
                    values,
                    cancellationToken
                )
            )
            {
                // A namespace cannot hold the same pseudonym value twice - the unique index on
                // (namespace_name, pseudonym_value) sees to that - so the first row for a key is
                // the only one.
                resolved[(group.Key, pseudonym.PseudonymValue)] = pseudonym;
            }
        }

        return resolved;
    }

    /// <inheritdoc/>
    public async Task<
        IReadOnlyDictionary<(string Namespace, string OriginalValue), Data.Models.Pseudonym>
    > ResolveTrustedBatchAsync(
        IReadOnlyList<(Data.Models.Namespace Namespace, string OriginalValue)> requests,
        CancellationToken cancellationToken
    )
    {
        var resolved =
            new Dictionary<(string Namespace, string OriginalValue), Data.Models.Pseudonym>();

        if (requests.Count == 0)
        {
            return resolved;
        }

        // Structurally identical to ReverseLookupTrustedBatchAsync above, down to the grouping and
        // the absent-means-not-found contract - only the index it rides and the column it matches
        // on differ.
        foreach (var group in requests.GroupBy(r => r.Namespace.Name, StringComparer.Ordinal))
        {
            var values = group
                .Select(r => r.OriginalValue)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            foreach (
                var pseudonym in (
                    await pseudonymRepository.FindAllByOriginalValuesAsync(
                        group.Key,
                        values,
                        cancellationToken
                    )
                ).Where(pseudonym => pseudonym.SequenceNumber == 0)
            )
            {
                // Sequence 0 only. A multi-psn namespace returns every stored sequence number for
                // an original value, and the one a pseudonymizing job substitutes into a cell is
                // the first - matching the single-value CreateTrustedAsync overload the create
                // path uses. TryAdd rather than the indexer keeps that first-wins regardless of
                // the ordering the repository returned.
                resolved.TryAdd((group.Key, pseudonym.OriginalValue), pseudonym);
            }
        }

        return resolved;
    }

    /// <summary>
    /// Every pseudonym stored for <paramref name="originalValue"/>, ordered by sequence number. A
    /// namespace that allows only one pseudonym per value can hold nothing but the sequence-0 row,
    /// and that row never changes once stored - so for such a namespace this goes through the one
    /// lookup the pseudonym cache (Pseudonymization:Caching:Pseudonyms) can safely serve.
    /// </summary>
    private async Task<IReadOnlyList<Data.Models.Pseudonym>> FindStoredAsync(
        Data.Models.Namespace @namespace,
        string originalValue,
        CancellationToken cancellationToken
    )
    {
        if (@namespace.AllowsMultiplePseudonyms)
        {
            return await pseudonymRepository.FindAllByOriginalValueAsync(
                @namespace.Name,
                originalValue,
                cancellationToken
            );
        }

        var first = await pseudonymRepository.FindFirstByOriginalValueAsync(
            @namespace,
            originalValue,
            cancellationToken
        );
        return first is null ? [] : [first];
    }

    /// <summary>
    /// Enforces the namespace's <see cref="Data.Models.Namespace.OriginalValueValidationRegex"/>
    /// on a value about to be pseudonymized. The pattern governs which values are admitted into
    /// the namespace, not which ones already in it stay reachable: it can be edited after the
    /// namespace was created, and a value stored under an earlier pattern must keep resolving to
    /// its pseudonym rather than start failing validation. So a value that doesn't match is only
    /// rejected when nothing is stored for it - a lookup paid only on that mismatch path.
    /// </summary>
    private async Task ValidateOriginalValueAsync(
        Data.Models.Namespace @namespace,
        string originalValue,
        CancellationToken cancellationToken
    )
    {
        if (MatchesOriginalValueValidation(@namespace, originalValue))
        {
            return;
        }

        var stored = await FindStoredAsync(@namespace, originalValue, cancellationToken);
        if (stored.Count == 0)
        {
            throw new OriginalValueValidationException(
                @namespace.Name,
                @namespace.OriginalValueValidationRegex!
            );
        }
    }

    /// <summary>
    /// <see cref="ValidateOriginalValueAsync"/> for a whole batch: one lookup per namespace for
    /// just the values that don't match its pattern, rather than one per value. Throws for the
    /// first value, in request order, that neither matches nor is already stored. Blank values are
    /// skipped so they still fail with CreateTrustedBatchAsync's own blank-value check.
    /// </summary>
    private async Task ValidateOriginalValuesAsync(
        IReadOnlyList<(Data.Models.Namespace Namespace, string OriginalValue)> requests,
        CancellationToken cancellationToken
    )
    {
        var mismatches = requests
            .Where(r =>
                !string.IsNullOrWhiteSpace(r.OriginalValue)
                && !MatchesOriginalValueValidation(r.Namespace, r.OriginalValue)
            )
            .ToList();

        if (mismatches.Count == 0)
        {
            return;
        }

        var storedByNamespace = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var group in mismatches.GroupBy(r => r.Namespace.Name, StringComparer.Ordinal))
        {
            var stored = await pseudonymRepository.FindAllByOriginalValuesAsync(
                group.Key,
                [.. group.Select(r => r.OriginalValue).Distinct(StringComparer.Ordinal)],
                cancellationToken
            );
            storedByNamespace[group.Key] = stored
                .Select(p => p.OriginalValue)
                .ToHashSet(StringComparer.Ordinal);
        }

        foreach (var (@namespace, originalValue) in mismatches)
        {
            if (!storedByNamespace[@namespace.Name].Contains(originalValue))
            {
                throw new OriginalValueValidationException(
                    @namespace.Name,
                    @namespace.OriginalValueValidationRegex!
                );
            }
        }
    }

    /// <summary>
    /// The pattern check of <see cref="ValidateOriginalValueAsync"/> on its own, without the
    /// stored-value exemption or the exception - callers that already know what's stored (Resolve,
    /// the import path) apply the exemption themselves, and the import path reports a rejected
    /// value as one row's outcome rather than failing the whole batch.
    /// </summary>
    private static bool MatchesOriginalValueValidation(
        Data.Models.Namespace @namespace,
        string originalValue
    )
    {
        var pattern = @namespace.OriginalValueValidationRegex;
        if (string.IsNullOrEmpty(pattern))
        {
            return true;
        }

        try
        {
            return OriginalValueValidation.IsMatch(pattern, originalValue);
        }
        catch (RegexMatchTimeoutException ex)
        {
            throw new OriginalValueValidationTimeoutException(@namespace.Name, pattern, ex);
        }
    }

    /// <summary>
    /// Enforces a child namespace's <see cref="Data.Models.Namespace.ParentValidationMode"/>: every
    /// original value must already exist as a pseudonym value in the parent namespace. A no-op for
    /// a root namespace, or one that doesn't opt in - so the extra round trip is only paid by the
    /// namespaces that asked for it.
    /// </summary>
    private async Task ValidateParentAsync(
        Data.Models.Namespace @namespace,
        IReadOnlyCollection<string> originalValues,
        CancellationToken cancellationToken
    )
    {
        var missing = await FindValuesMissingFromParentAsync(
            @namespace,
            originalValues,
            cancellationToken
        );

        if (missing.Count > 0)
        {
            throw new ParentPseudonymNotFoundException(@namespace.Name, @namespace.ParentName!);
        }
    }

    /// <summary>
    /// The <see cref="ValidateParentAsync"/> check without the exception: which of
    /// <paramref name="originalValues"/> are not present as pseudonym values in the parent
    /// namespace, empty when the namespace doesn't opt in. Split out for
    /// <see cref="ImportTrustedBatchAsync"/>, which reports a missing parent value as one row's
    /// outcome instead of failing every row in the batch alongside it.
    /// </summary>
    private async Task<IReadOnlySet<string>> FindValuesMissingFromParentAsync(
        Data.Models.Namespace @namespace,
        IReadOnlyCollection<string> originalValues,
        CancellationToken cancellationToken
    )
    {
        if (
            @namespace.ParentValidationMode != ParentValidationMode.EnsureExists
            || string.IsNullOrEmpty(@namespace.ParentName)
            || originalValues.Count == 0
        )
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var existing = await pseudonymRepository.FilterExistingPseudonymValuesAsync(
            @namespace.ParentName,
            originalValues,
            cancellationToken
        );

        // Membership rather than a count comparison, so a caller passing the same value twice
        // can't be mistaken for a missing one.
        return originalValues
            .Where(value => !existing.Contains(value))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Create and Append generate pseudonyms, which an External namespace must never contain
    /// next to the third-party ones it exists to hold.
    /// </summary>
    private static void EnsureGeneratesPseudonyms(Data.Models.Namespace @namespace)
    {
        if (PseudonymizationMethodsLookup.IsExternal(@namespace.PseudonymGenerationMethod))
        {
            throw new PseudonymGenerationMethodNotSupportedException(
                @namespace.PseudonymGenerationMethod
            );
        }
    }

    /// <summary>
    /// The page token's protector, scoped to one namespace. The cursor has to carry the last
    /// row's original value - (created_at, original_value, sequence_number) is the only unique
    /// ordering the keyset index supports, pseudonym_value not being unique - and List requires
    /// only read access, which does not include seeing original values. Handed out as readable
    /// protobuf, every token would reveal the original value behind the last pseudonym on its
    /// page, and a page size of 1 would turn read access into a full reverse lookup. Encrypted
    /// and authenticated with the deployment's shared key ring, the token is opaque to the
    /// client and cannot be forged, while any replica can still read it back.
    /// </summary>
    private IDataProtector PageTokenProtector(string namespaceName) =>
        dataProtectionProvider.CreateProtector(PageTokenPurpose, namespaceName);

    private PseudonymPageCursor? DecodeCursor(string namespaceName, string? pageToken)
    {
        if (string.IsNullOrEmpty(pageToken))
        {
            return null;
        }

        try
        {
            var token = PseudonymListPaginationToken.Parser.ParseFrom(
                PageTokenProtector(namespaceName).Unprotect(WebEncoders.Base64UrlDecode(pageToken))
            );

            return new PseudonymPageCursor(
                token.CreatedAt.ToDateTimeOffset(),
                token.OriginalValue,
                token.SequenceNumber
            );
        }
        catch (Exception ex)
            when (ex is FormatException or CryptographicException or InvalidProtocolBufferException)
        {
            // One answer for all of them - malformed, tampered with, issued for another namespace,
            // or encrypted under a key that has since left the ring: the caller restarts the
            // listing either way.
            throw new InvalidArgumentException(
                "The page token is not valid.",
                nameof(pageToken),
                ex
            );
        }
    }

    private string EncodeCursor(string namespaceName, PseudonymPageCursor cursor)
    {
        var token = new PseudonymListPaginationToken
        {
            CreatedAt = Timestamp.FromDateTimeOffset(cursor.CreatedAt),
            OriginalValue = cursor.OriginalValue,
            SequenceNumber = cursor.SequenceNumber,
        };

        return WebEncoders.Base64UrlEncode(
            PageTokenProtector(namespaceName).Protect(token.ToByteArray())
        );
    }
}
