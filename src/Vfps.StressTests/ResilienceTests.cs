using System.Collections.Concurrent;
using Grpc.Net.Client.Balancer;
using Microsoft.Extensions.DependencyInjection;
using Vfps.PseudonymGenerators;
using Vfps.StressTests.Resilience;

namespace Vfps.StressTests;

/// <summary>
/// The HA chaos test's in-cluster half. Driven by <c>tests/chaos/ha/run.sh</c>, which applies the
/// chaos schedule from outside the cluster while this runs as a Job in its own namespace.
/// </summary>
/// <remarks>
/// Explicit, so a plain <c>dotnet test</c> skips it - it is a quarter-hour scenario that is
/// meaningless without something actively breaking the cluster around it. The Job selects it by
/// this trait plus <c>-explicit only</c>. See <c>website/development/ha-chaos-testing.md</c>.
/// </remarks>
[Trait("Category", "Resilience")]
public class ResilienceTests
{
    /// <summary>
    /// Retries the client exhausts before a call is counted as failed.
    /// <para>
    /// Deliberately retries <see cref="StatusCode.Unavailable"/> and nothing else. In particular
    /// <c>Internal</c> is left out: it is how a genuine server-side fault surfaces, so retrying it
    /// would hide precisely what this test exists to measure.
    /// </para>
    /// <para>
    /// <see cref="StatusCode.DeadlineExceeded"/> is deliberately <em>not</em> retried, even though
    /// it would be safe to - <c>Create</c> is idempotent, so a duplicate attempt returns the same
    /// pseudonym rather than minting a second one. A gRPC deadline covers the whole retry sequence,
    /// so retrying after it expires is impossible anyway, and a call that blew its deadline is a
    /// caller-visible failure that P1 should count rather than paper over.
    /// </para>
    /// </summary>
    private static RetryPolicy LoadRetryPolicy =>
        new()
        {
            MaxAttempts = 5,
            InitialBackoff = TimeSpan.FromMilliseconds(200),
            MaxBackoff = TimeSpan.FromSeconds(5),
            BackoffMultiplier = 2,
            RetryableStatusCodes = { StatusCode.Unavailable },
        };

    /// <summary>
    /// Verification runs after chaos has stopped and the cluster has settled, so it can afford to be
    /// patient. It has to be: P2 and P3 are zero-tolerance assertions, and a false positive caused
    /// by a still-reconnecting channel would be worse than no test at all.
    /// </summary>
    private static RetryPolicy VerifyRetryPolicy =>
        new()
        {
            MaxAttempts = 10,
            InitialBackoff = TimeSpan.FromSeconds(1),
            MaxBackoff = TimeSpan.FromSeconds(10),
            BackoffMultiplier = 2,
            RetryableStatusCodes = { StatusCode.Unavailable },
        };

    /// <summary>
    /// Deadline for one verification call, covering its whole retry sequence - same reasoning as
    /// <see cref="ResilienceOptions.CallDeadline"/> on the load phase. Without this, a call whose
    /// connection hangs rather than erroring (a stale subchannel to a backend chaos already killed,
    /// say) never produces a status for <see cref="VerifyRetryPolicy"/> to react to, and blocks
    /// <c>Parallel.ForEachAsync</c> - and with it the timeline this test only emits afterwards -
    /// forever. Sized well above the retry policy's own worst case (10 attempts, backoff capped at
    /// 10s: 1+2+4+8+10x5 = 65s) so it never fires before genuine retries have had their chance.
    /// </summary>
    private static readonly TimeSpan VerifyCallDeadline = TimeSpan.FromSeconds(90);

    /// <summary>
    /// grpc-dotnet's <c>dns:///</c> resolver never re-resolves on a timer by default - only when a
    /// connection it already holds fails, which a healthy replica's never does. Without this the
    /// replacements the pod-kill scenario creates are never discovered, and the client's view of the
    /// backends only ever shrinks. 15s is the resolver's own floor: it rate-limits re-resolution to
    /// that regardless.
    /// </summary>
    private static readonly TimeSpan DnsRefreshInterval = TimeSpan.FromSeconds(15);

    /// <summary>
    /// <see cref="SocketsHttpHandler.ConnectTimeout"/> defaults to infinite, so dialling the IP of a
    /// pod that no longer exists waits out the kernel's SYN retries - over two minutes on Linux -
    /// with every call queued behind it. In-cluster connects take milliseconds.
    /// </summary>
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    // Explicit so a plain `dotnet test` - at the solution level or on this project - skips it. It
    // needs a live kind cluster with Chaos Mesh and CloudNativePG standing behind it, and takes the
    // better part of twenty minutes; without this it would be run by accident far more often than on
    // purpose. tests/chaos/ha/run.sh opts in with `-explicit only`.
    [Fact(Explicit = true)]
    public async Task VfpsKeepsEveryPseudonymItPromisedThroughChaos()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = ResilienceOptions.FromEnvironment();
        var ledger = new PseudonymLedger(options.LedgerCapacity);

        // P4 runs inside the same chaos window rather than as a test of its own: the retry that
        // picks a new value after a collision is a second round-trip in the middle of a Create,
        // and a failover landing between the two is exactly the case worth seeing.
        var collisionNamespace =
            $"{options.CollisionNamespacePrefix}-{DateTime.UtcNow:yyyyMMddHHmmss}";
        var collisionCapacity = PseudonymCapacity
            .DistinctValues(
                PseudonymGenerationMethod.FullRandomBase32Encoded,
                options.CollisionPseudonymLength
            )!
            .Value;
        var collisions = new CollisionLedger(
            (int)Math.Min(int.MaxValue, Math.Floor(collisionCapacity * options.CollisionFillRatio))
        );

        Log($"target          {options.GrpcAddress}");
        Log($"namespace       {options.NamespaceName}");
        Log($"offered rate    {options.RatePerSecond}/s for {options.LoadDuration}");
        Log($"settle          {options.SettleDuration}");
        Log($"max outage      {options.MaxOutageSeconds}s");
        Log($"max unavailable {options.MaxUnavailableSeconds:F0}s");
        Log($"call deadline   {options.CallDeadline.TotalSeconds:F0}s");
        Log(
            $"collisions      {collisionNamespace}: Base32 x{options.CollisionPseudonymLength} "
                + $"({collisionCapacity:N0} values), {options.CollisionShare:P0} of the load "
                + $"up to {collisions.Budget:N0} calls ({options.CollisionFillRatio:P0} full)"
        );

        using var loadChannel = CreateChannel(options.GrpcAddress, LoadRetryPolicy);
        using var verifyChannel = CreateChannel(options.GrpcAddress, VerifyRetryPolicy);

        var loadClient = new PseudonymService.PseudonymServiceClient(loadChannel);
        var verifyClient = new PseudonymService.PseudonymServiceClient(verifyChannel);

        await EnsureNamespaceAsync(verifyChannel, options, cancellationToken);
        await CreateCollisionNamespaceAsync(
            verifyChannel,
            collisionNamespace,
            options.CollisionPseudonymLength,
            cancellationToken
        );

        Log("load window starting");
        var report = await OpenModelLoadRunner.RunAsync(
            options,
            async callCancellationToken =>
            {
                var originalValue = Guid.NewGuid().ToString();
                var toCollisionNamespace =
                    Random.Shared.NextDouble() < options.CollisionShare && collisions.TryReserve();

                try
                {
                    var response = await loadClient.CreateAsync(
                        new PseudonymServiceCreateRequest
                        {
                            Namespace = toCollisionNamespace
                                ? collisionNamespace
                                : options.NamespaceName,
                            OriginalValue = originalValue,
                        },
                        deadline: DateTime.UtcNow.Add(options.CallDeadline),
                        cancellationToken: callCancellationToken
                    );

                    // Recorded only on success. The ledger is the set of promises the service
                    // actually made to a caller - a failed call promised nothing, and holding it
                    // against a later failover would be wrong.
                    if (toCollisionNamespace)
                    {
                        collisions.Record(originalValue, response.Pseudonym.PseudonymValue);
                    }
                    else
                    {
                        ledger.Offer(originalValue, response.Pseudonym.PseudonymValue);
                    }

                    return new CallResult(true, null);
                }
                catch (RpcException exception)
                {
                    if (
                        toCollisionNamespace
                        && exception.StatusCode == StatusCode.FailedPrecondition
                    )
                    {
                        collisions.RecordExhausted();
                    }

                    return new CallResult(false, exception.StatusCode);
                }
            },
            Log,
            cancellationToken
        );

        var unavailableSeconds = (report.Failed + report.Shed) / (double)options.RatePerSecond;

        Log(
            $"load window complete: {report.Total} offered, {report.Ok} ok, {report.Failed} failed, "
                + $"{report.Shed} shed ({report.FailureRate:P3})"
        );
        Log(
            $"longest outage: {report.LongestOutageSeconds}s (limit {options.MaxOutageSeconds}s) | "
                + $"total unavailable: {unavailableSeconds:F1}s (limit {options.MaxUnavailableSeconds:F0}s)"
        );

        foreach (
            var (status, count) in report.FailuresByStatus.OrderByDescending(entry => entry.Value)
        )
        {
            Log($"  failures {status, -20} {count}");
        }

        // Shedding is meant to be a backstop. When it dominates, the harness ran out of in-flight
        // slots before the deadline could fire, which says more about how this run was configured
        // than about how vfps behaved - and the budget stops being a measure of the service.
        if (report.Shed > report.Failed)
        {
            Log(
                $"NOTE: shed ({report.Shed}) exceeds failed ({report.Failed}). The in-flight ceiling "
                    + $"({options.MaxInFlight}) was reached before the {options.CallDeadline.TotalSeconds:F0}s "
                    + "call deadline could bound the backlog. Raise RESILIENCE_MAX_IN_FLIGHT above "
                    + $"RatePerSecond x CallDeadline (>= {options.RatePerSecond * options.CallDeadline.TotalSeconds:F0}) "
                    + "before reading the failure rate as a property of the service."
            );
        }

        Log($"settling for {options.SettleDuration} before verification");
        await Task.Delay(options.SettleDuration, cancellationToken);

        var pairs = ledger.Snapshot();
        Log($"verifying {pairs.Count} sampled pseudonyms out of {ledger.TotalSeen} created");

        var (stabilityViolations, lookupViolations, verificationErrors) = await VerifyAsync(
            verifyClient,
            options.NamespaceName,
            options,
            pairs,
            cancellationToken
        );

        var collisionPairs = collisions.Snapshot();
        Log(
            $"verifying all {collisionPairs.Count} pseudonyms in {collisionNamespace} "
                + $"({collisions.Dispatched} calls sent, "
                + $"{collisionPairs.Count / collisionCapacity:P1} of the namespace filled, "
                + $"about {ExpectedRedraws(collisionPairs.Count, collisionCapacity):N0} collisions "
                + "expected on the way)"
        );

        // The same P2/P3 replay, over every pair instead of a sample, so each value the service
        // had to draw again is checked against the original it ended up with.
        var (collisionStability, collisionLookup, collisionErrors) = await VerifyAsync(
            verifyClient,
            collisionNamespace,
            options,
            collisionPairs,
            cancellationToken
        );

        var collisionViolations = new ConcurrentBag<string>(collisions.Violations);
        foreach (var violation in collisionStability.Concat(collisionLookup))
        {
            collisionViolations.Add(violation);
        }

        if (collisions.Exhausted > 0)
        {
            collisionViolations.Add(
                $"{collisions.Exhausted} Create call(s) gave up finding a free pseudonym with the "
                    + $"namespace at most {options.CollisionFillRatio:P0} full"
            );
        }

        await ScanForDuplicatesAsync(
            verifyClient,
            collisionNamespace,
            collisionPairs,
            collisionViolations,
            collisionErrors,
            cancellationToken
        );

        foreach (var error in collisionErrors)
        {
            verificationErrors.Add(error);
        }

        EmitTimeline(report);
        ReportViolations("P2 pseudonym stability", stabilityViolations);
        ReportViolations("P3 reverse lookup", lookupViolations);
        ReportViolations("P4 pseudonym uniqueness", collisionViolations);
        ReportViolations("verification errors", verificationErrors);

        // Guards against a vacuous pass. A run in which everything was shed, or the namespace was
        // never usable, would otherwise sail through P2 and P3 with an empty ledger and report
        // success for a cluster that served nothing at all.
        report
            .Ok.Should()
            .BeGreaterThan(0, "the run has to have served real traffic to mean anything");
        pairs.Should().NotBeEmpty("verification over an empty ledger proves nothing");
        collisionPairs
            .Should()
            .NotBeEmpty("P4 needs pseudonyms in the collision namespace to check anything");

        // P2 and P3 first: an availability breach is a bad day, but a pseudonym that changed
        // identity is silent data corruption, and it is the more important thing to see in the log.
        stabilityViolations
            .Should()
            .BeEmpty(
                "re-creating an original value must return the pseudonym the service already handed "
                    + "out - a different one means the original write was lost and the subject has "
                    + "silently been split in two"
            );

        lookupViolations
            .Should()
            .BeEmpty("a pseudonym the service issued must still resolve to its original value");

        collisionViolations
            .Should()
            .BeEmpty(
                "a pseudonym belongs to exactly one original value - one shared by two means two "
                    + "subjects have silently been merged into one"
            );

        verificationErrors
            .Should()
            .BeEmpty(
                "verification runs after chaos has stopped, so it should not be failing calls"
            );

        // Primary: how long was it flat out? A single failover of a single-primary PostgreSQL costs
        // an outage by construction - the gate is on that outage staying bounded, not on it being
        // absent.
        report
            .LongestOutageSeconds.Should()
            .BeLessThanOrEqualTo(
                options.MaxOutageSeconds,
                "a disruption should not black the service out for longer than this "
                    + "({0} offered, {1} ok, {2} failed, {3} shed)",
                report.Total,
                report.Ok,
                report.Failed,
                report.Shed
            );

        // Secondary: chronic flakiness that never blacks out a whole second, and so never shows up
        // in the gate above.
        unavailableSeconds
            .Should()
            .BeLessThanOrEqualTo(
                options.MaxUnavailableSeconds,
                "total time the service was in effect not serving, across every scenario"
            );
    }

    private static async Task<(
        ConcurrentBag<string> Stability,
        ConcurrentBag<string> Lookup,
        ConcurrentBag<string> Errors
    )> VerifyAsync(
        PseudonymService.PseudonymServiceClient client,
        string namespaceName,
        ResilienceOptions options,
        IReadOnlyList<PseudonymPair> pairs,
        CancellationToken cancellationToken
    )
    {
        var stability = new ConcurrentBag<string>();
        var lookup = new ConcurrentBag<string>();
        var errors = new ConcurrentBag<string>();

        await Parallel.ForEachAsync(
            pairs,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = options.VerificationConcurrency,
                CancellationToken = cancellationToken,
            },
            async (pair, itemCancellationToken) =>
            {
                // P2. Create is idempotent, so this must return the existing pseudonym rather than
                // generate a new one. A new one means the row backing it is gone.
                try
                {
                    var recreated = await client.CreateAsync(
                        new PseudonymServiceCreateRequest
                        {
                            Namespace = namespaceName,
                            OriginalValue = pair.OriginalValue,
                        },
                        deadline: DateTime.UtcNow.Add(VerifyCallDeadline),
                        cancellationToken: itemCancellationToken
                    );

                    if (
                        !string.Equals(
                            recreated.Pseudonym.PseudonymValue,
                            pair.PseudonymValue,
                            StringComparison.Ordinal
                        )
                    )
                    {
                        stability.Add(
                            $"{pair.OriginalValue}: issued '{pair.PseudonymValue}', "
                                + $"now re-creates as '{recreated.Pseudonym.PseudonymValue}'"
                        );
                    }
                }
                catch (RpcException exception)
                {
                    errors.Add($"Create({pair.OriginalValue}) failed: {exception.StatusCode}");
                }

                // P3. The reverse lookup has to survive too - a partially replicated row or a
                // diverged index would show up here and nowhere else.
                try
                {
                    var fetched = await client.GetAsync(
                        new PseudonymServiceGetRequest
                        {
                            Namespace = namespaceName,
                            PseudonymValue = pair.PseudonymValue,
                        },
                        deadline: DateTime.UtcNow.Add(VerifyCallDeadline),
                        cancellationToken: itemCancellationToken
                    );

                    if (
                        !string.Equals(
                            fetched.Pseudonym.OriginalValue,
                            pair.OriginalValue,
                            StringComparison.Ordinal
                        )
                    )
                    {
                        lookup.Add(
                            $"{pair.PseudonymValue}: resolves to '{fetched.Pseudonym.OriginalValue}', "
                                + $"expected '{pair.OriginalValue}'"
                        );
                    }
                }
                catch (RpcException exception) when (exception.StatusCode == StatusCode.NotFound)
                {
                    lookup.Add($"{pair.PseudonymValue}: NotFound - the pseudonym no longer exists");
                }
                catch (RpcException exception)
                {
                    errors.Add($"Get({pair.PseudonymValue}) failed: {exception.StatusCode}");
                }
            }
        );

        return (stability, lookup, errors);
    }

    private static async Task EnsureNamespaceAsync(
        GrpcChannel channel,
        ResilienceOptions options,
        CancellationToken cancellationToken
    )
    {
        var namespaces = new NamespaceService.NamespaceServiceClient(channel);

        try
        {
            await namespaces.CreateAsync(
                new NamespaceServiceCreateRequest
                {
                    Name = options.NamespaceName,
                    PseudonymGenerationMethod =
                        PseudonymGenerationMethod.SecureRandomBase64UrlEncoded,
                    PseudonymLength = 32,
                    PseudonymPrefix = "res-",
                },
                cancellationToken: cancellationToken
            );
            Log($"created namespace {options.NamespaceName}");
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.AlreadyExists)
        {
            // Re-runs against a surviving cluster are fine: original values are fresh GUIDs every
            // time, so an existing namespace carries no state this run can collide with.
            Log($"namespace {options.NamespaceName} already exists, continuing");
        }
    }

    /// <summary>
    /// Reads back every pseudonym stored in the collision namespace. The reverse lookup checks the
    /// values callers were given; this catches a value stored twice, which a caller may never have
    /// seen - for instance from a call that committed but then blew its deadline.
    /// </summary>
    private static async Task ScanForDuplicatesAsync(
        PseudonymService.PseudonymServiceClient client,
        string namespaceName,
        IReadOnlyList<PseudonymPair> issued,
        ConcurrentBag<string> violations,
        ConcurrentBag<string> errors,
        CancellationToken cancellationToken
    )
    {
        var timesStored = new Dictionary<string, int>(StringComparer.Ordinal);
        var pageToken = string.Empty;

        try
        {
            do
            {
                var page = await client.ListAsync(
                    new PseudonymServiceListRequest
                    {
                        Namespace = namespaceName,
                        PageSize = 1000,
                        PageToken = pageToken,
                    },
                    deadline: DateTime.UtcNow.Add(VerifyCallDeadline),
                    cancellationToken: cancellationToken
                );

                foreach (var pseudonym in page.Pseudonyms)
                {
                    timesStored[pseudonym.PseudonymValue] =
                        timesStored.GetValueOrDefault(pseudonym.PseudonymValue) + 1;
                }

                pageToken = page.NextPageToken;
            } while (!string.IsNullOrEmpty(pageToken));
        }
        catch (RpcException exception)
        {
            errors.Add($"List({namespaceName}) failed: {exception.StatusCode}");
            return;
        }

        foreach (var (value, count) in timesStored.Where(entry => entry.Value > 1))
        {
            violations.Add($"'{value}' is stored {count} times");
        }

        // Fewer rows than promises means a pseudonym was handed out and then lost; Get should have
        // caught it already, but a mismatch here is cheap to report.
        var missing = issued.Count(pair => !timesStored.ContainsKey(pair.PseudonymValue));
        if (missing > 0)
        {
            violations.Add($"{missing} issued pseudonym(s) are not in the namespace listing");
        }

        Log(
            $"listed {timesStored.Values.Sum()} rows, {timesStored.Count} distinct values, "
                + $"{issued.Count} issued to callers"
        );
    }

    /// <summary>
    /// How many draws the service should have had to throw away to store <paramref name="stored"/>
    /// random values out of <paramref name="capacity"/>: the expected total draws, -M·ln(1 - n/M),
    /// minus the n that were kept. Logged so a run that collided far less than this - meaning the
    /// namespace was not as small as intended - is visible.
    /// </summary>
    private static double ExpectedRedraws(int stored, double capacity) =>
        -capacity * Math.Log(1 - stored / capacity) - stored;

    private static async Task CreateCollisionNamespaceAsync(
        GrpcChannel channel,
        string namespaceName,
        uint pseudonymLength,
        CancellationToken cancellationToken
    )
    {
        var namespaces = new NamespaceService.NamespaceServiceClient(channel);
        await namespaces.CreateAsync(
            new NamespaceServiceCreateRequest
            {
                Name = namespaceName,
                PseudonymGenerationMethod = PseudonymGenerationMethod.FullRandomBase32Encoded,
                PseudonymLength = pseudonymLength,
                Description = "HA chaos test: pseudonyms short enough to collide (P4)",
            },
            cancellationToken: cancellationToken
        );
        Log($"created namespace {namespaceName}");
    }

    private static GrpcChannel CreateChannel(Uri address, RetryPolicy retryPolicy) =>
        GrpcChannel.ForAddress(
            address,
            new GrpcChannelOptions
            {
                Credentials = ChannelCredentials.Insecure,
                UnsafeUseInsecureChannelCallCredentials = true,
                HttpHandler = new SocketsHttpHandler { ConnectTimeout = ConnectTimeout },
                DisposeHttpClient = true,
                ServiceProvider = new ServiceCollection()
                    .AddSingleton<ResolverFactory>(new DnsResolverFactory(DnsRefreshInterval))
                    .BuildServiceProvider(),
                MaxRetryAttempts = retryPolicy.MaxAttempts,
                ServiceConfig = new ServiceConfig
                {
                    // Without this the channel is pick_first: every call goes to whichever replica
                    // answered first, and a pod-kill that misses that one replica tests nothing.
                    LoadBalancingConfigs = { new RoundRobinConfig() },
                    MethodConfigs =
                    {
                        new MethodConfig
                        {
                            Names = { MethodName.Default },
                            RetryPolicy = retryPolicy,
                        },
                    },
                },
            }
        );

    /// <summary>
    /// Written to stdout between markers so <c>run.sh</c> can lift it straight out of the Job's pod
    /// logs into a CI artifact - no shared volume, and nothing to clean up afterwards.
    /// </summary>
    private static void EmitTimeline(LoadReport report)
    {
        Console.WriteLine("----BEGIN TIMELINE CSV----");
        Console.Write(report.TimelineCsv);
        Console.WriteLine("----END TIMELINE CSV----");
    }

    private static void ReportViolations(string label, ConcurrentBag<string> violations)
    {
        if (violations.IsEmpty)
        {
            Log($"{label}: clean");
            return;
        }

        Log($"{label}: {violations.Count} violation(s)");
        foreach (var violation in violations.Take(50))
        {
            Log($"  {violation}");
        }
    }

    private static void Log(string message) => Console.WriteLine($"[resilience] {message}");
}
