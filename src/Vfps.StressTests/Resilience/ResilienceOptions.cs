using Microsoft.Extensions.Configuration;

namespace Vfps.StressTests.Resilience;

/// <summary>
/// Configuration for one HA resilience run, read from the environment so that
/// <c>tests/chaos/ha/run.sh</c> is the single source of truth for timings - the chaos schedule and
/// the load window have to agree on a clock, and duplicating the durations in two places is the
/// easiest way for them to silently drift apart.
/// </summary>
public sealed record ResilienceOptions
{
    [ConfigurationKeyName("VFPS_GRPC_ADDRESS")]
    public Uri GrpcAddress { get; init; } = new("http://localhost:8081");

    [ConfigurationKeyName("RESILIENCE_NAMESPACE")]
    public string NamespaceName { get; init; } = "resilience";

    /// <summary>
    /// Requests issued per second, held constant for the whole run regardless of how the service is
    /// responding. See <see cref="OpenModelLoadRunner"/> for why this is an open model.
    /// </summary>
    [ConfigurationKeyName("RESILIENCE_RATE_PER_SECOND")]
    public int RatePerSecond { get; init; } = 50;

    public TimeSpan LoadDuration => TimeSpan.FromSeconds(LoadSeconds);

    [ConfigurationKeyName("RESILIENCE_LOAD_SECONDS")]
    public int LoadSeconds { get; init; } = 960;

    /// <summary>
    /// Quiet period between the end of the load window and the verification pass, so that a
    /// just-promoted primary has finished catching up before P2/P3 are judged. Verification failures
    /// are zero-tolerance, so they must never be able to fire on a cluster that is merely still
    /// settling.
    /// </summary>
    public TimeSpan SettleDuration => TimeSpan.FromSeconds(SettleSeconds);

    [ConfigurationKeyName("RESILIENCE_SETTLE_SECONDS")]
    public int SettleSeconds { get; init; } = 60;

    /// <summary>
    /// Deadline applied to every load-phase call, covering the client's whole retry sequence.
    /// <para>
    /// Without one, P1 cannot tell "served in 8ms" from "served in 22 seconds" - vfps answers
    /// both with <c>OK</c>. A database failover then shows up not as failures but as latency, and
    /// the only thing that eventually registers is <see cref="MaxInFlight"/> saturating, which
    /// turns a graded availability measure into a cliff. A deadline is also simply what a real
    /// caller would set: a pseudonymization call that takes twenty seconds has failed, whatever
    /// status code eventually comes back.
    /// </para>
    /// <para>
    /// Keep <c>MaxInFlight</c> comfortably above <c>RatePerSecond * CallDeadline</c>, or the
    /// ceiling starts shedding before the deadline has a chance to fire and the cliff comes back.
    /// </para>
    /// </summary>
    public TimeSpan CallDeadline => TimeSpan.FromSeconds(CallDeadlineSeconds);

    [ConfigurationKeyName("RESILIENCE_CALL_DEADLINE_SECONDS")]
    public int CallDeadlineSeconds { get; init; } = 5;

    /// <summary>
    /// Ceiling on concurrently outstanding calls, as a backstop against unbounded task growth
    /// rather than as a load-management device - <see cref="CallDeadline"/> is what bounds a
    /// stalled call now. Sized well above <c>RatePerSecond * CallDeadline</c> so that shedding
    /// means the harness itself is the bottleneck, which is a test-validity problem and reported
    /// as one.
    /// </summary>
    [ConfigurationKeyName("RESILIENCE_MAX_IN_FLIGHT")]
    public int MaxInFlight { get; init; } = 500;

    [ConfigurationKeyName("RESILIENCE_LEDGER_CAPACITY")]
    public int LedgerCapacity { get; init; } = 2000;

    /// <summary>
    /// P1, primary gate: the longest run of consecutive seconds in which load was offered and
    /// nothing succeeded.
    /// <para>
    /// Deliberately a duration rather than a failure rate. A rate is a function of run length, so
    /// the same single failover scores 9.5% across a six-minute run and 3.4% across a
    /// seventeen-minute one - identical behaviour, opposite verdicts, decided only by which
    /// scenario set happened to run. "No disruption blacks the service out for longer than N
    /// seconds" holds its meaning across both, and is the number an operator actually cares about.
    /// </para>
    /// </summary>
    // Provisional, from two observed CI runs (16s longest outage, 34s total across the trimmed
    // two-disruption set) with roughly 2x headroom. Revisit as runs accumulate - but keep them as
    // durations, not rates. MaxOutage is the same for every scenario set, which is the point of it
    // being a duration. MaxUnavailable is not: it grows with the number of disruptions, so its
    // default is sized for the full weekly set and the workflow tightens it for the trimmed
    // pull-request run.
    [ConfigurationKeyName("RESILIENCE_MAX_OUTAGE_SECONDS")]
    public int MaxOutageSeconds { get; init; } = 30;

    /// <summary>
    /// P1, secondary gate: total failure-equivalent seconds (failed plus shed, over the offered
    /// rate) across the whole run.
    /// <para>
    /// Catches what <see cref="MaxOutageSeconds"/> cannot - a service that is chronically flaky
    /// rather than briefly and completely down, where scattered failures never black out a whole
    /// second. Scales with the number of disruptive scenarios, so the weekly run is given a larger
    /// allowance than a trimmed pull-request run.
    /// </para>
    /// </summary>
    [ConfigurationKeyName("RESILIENCE_MAX_UNAVAILABLE_SECONDS")]
    public double MaxUnavailableSeconds { get; init; } = 150;

    [ConfigurationKeyName("RESILIENCE_VERIFY_CONCURRENCY")]
    public int VerificationConcurrency { get; init; } = 16;

    /// <summary>
    /// Prefix of the P4 collision namespace. Each run appends a timestamp and starts from an empty
    /// namespace, so leftovers from an earlier run on the same cluster cannot push it past
    /// <see cref="CollisionFillRatio"/>.
    /// </summary>
    [ConfigurationKeyName("RESILIENCE_COLLISION_NAMESPACE")]
    public string CollisionNamespacePrefix { get; init; } = "resilience-collisions";

    /// <summary>
    /// Length of the Base32 pseudonyms in the collision namespace. 3 gives 32,768 values, small
    /// enough that a run collides hundreds of times.
    /// </summary>
    [ConfigurationKeyName("RESILIENCE_COLLISION_PSEUDONYM_LENGTH")]
    public uint CollisionPseudonymLength { get; init; } = 3;

    /// <summary>Share of the offered load sent to the collision namespace while its budget lasts.</summary>
    [ConfigurationKeyName("RESILIENCE_COLLISION_SHARE")]
    public double CollisionShare { get; init; } = 0.25;

    /// <summary>
    /// How full the collision namespace may get. Defaults to the threshold at which the UI starts
    /// warning, which is the fullest a namespace is expected to run in practice. Each Create there
    /// collides with probability equal to the fill ratio, and the service gives up after ten tries,
    /// so a call should practically never fail here (0.25^10, about one in a million).
    /// </summary>
    [ConfigurationKeyName("RESILIENCE_COLLISION_FILL_RATIO")]
    public double CollisionFillRatio { get; init; } =
        PseudonymGenerators.PseudonymCapacity.WarningFillRatio;

    /// <summary>
    /// Binds every property from the environment variable named in its
    /// <see cref="ConfigurationKeyNameAttribute"/>, keeping the initializer when the variable is
    /// unset. A value that does not parse fails the run instead of quietly falling back to the
    /// default, which would run a different experiment than the one asked for.
    /// </summary>
    public static ResilienceOptions FromEnvironment() =>
        new ConfigurationBuilder().AddEnvironmentVariables().Build().Get<ResilienceOptions>()
        ?? new ResilienceOptions();
}
