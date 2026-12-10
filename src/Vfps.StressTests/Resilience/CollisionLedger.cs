using System.Collections.Concurrent;

namespace Vfps.StressTests.Resilience;

/// <summary>
/// Every pseudonym the service handed out in the short-pseudonym collision namespace, kept in full
/// rather than sampled: P4 is about pairs of rows, and a sample would miss most of the pairs.
/// </summary>
/// <remarks>
/// The namespace is sized so pseudonym values collide often, and the service has to pick another
/// value each time. A collision it handles badly shows up in one of three places:
/// <list type="bullet">
/// <item>the same pseudonym handed to two different original values (seen here, live);</item>
/// <item>a pseudonym that resolves to the wrong original value later (the verification pass);</item>
/// <item>a pseudonym value stored twice in the namespace (the full List scan).</item>
/// </list>
/// </remarks>
public sealed class CollisionLedger(int budget)
{
    private readonly ConcurrentDictionary<string, string> originalByPseudonym = new(
        StringComparer.Ordinal
    );
    private readonly ConcurrentBag<string> violations = [];
    private long dispatched;
    private long exhausted;

    /// <summary>
    /// The most calls this run sends to the namespace. Every call can create at most one row, so
    /// this also caps the fill ratio, whatever happens to calls that failed.
    /// </summary>
    public int Budget => budget;

    public long Dispatched => Math.Min(Interlocked.Read(ref dispatched), budget);

    /// <summary>
    /// Calls rejected because the service ran out of attempts to find a free value
    /// (<c>FailedPrecondition</c>). The budget keeps the fill ratio at or below the warning
    /// threshold, so even one of these points to a retry loop that gives up too early.
    /// </summary>
    public long Exhausted => Interlocked.Read(ref exhausted);

    public int Count => originalByPseudonym.Count;

    public IReadOnlyCollection<string> Violations => violations;

    /// <summary>Claims one call from the budget. False once the budget is used up.</summary>
    public bool TryReserve() => Interlocked.Increment(ref dispatched) <= budget;

    public void Record(string originalValue, string pseudonymValue)
    {
        var holder = originalByPseudonym.GetOrAdd(pseudonymValue, originalValue);
        if (!string.Equals(holder, originalValue, StringComparison.Ordinal))
        {
            violations.Add(
                $"'{pseudonymValue}' was issued for both '{holder}' and '{originalValue}'"
            );
        }
    }

    public void RecordExhausted() => Interlocked.Increment(ref exhausted);

    public IReadOnlyList<PseudonymPair> Snapshot() =>
        [.. originalByPseudonym.Select(entry => new PseudonymPair(entry.Value, entry.Key))];
}
