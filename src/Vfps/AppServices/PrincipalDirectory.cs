using System.Collections.Concurrent;
using System.Security.Claims;
using Vfps.Authorization;
using Vfps.Data;

namespace Vfps.AppServices;

/// <inheritdoc/>
public class PrincipalDirectory(IPrincipalRepository repository) : IPrincipalDirectory
{
    // Bounds the "already recorded" memo below. There is one entry per distinct user and service
    // account that wrote through this replica, so the cap is only ever reached by a deployment
    // with far more writers than vfps is used with; clearing then just costs one write per writer.
    private const int MaxRecorded = 10_000;

    private readonly ConcurrentDictionary<string, string> recorded = new(StringComparer.Ordinal);

    /// <summary>
    /// The name shown for <paramref name="user"/>: <c>preferred_username</c> (also what the
    /// OIDC and bearer handlers use as the name claim), then <c>name</c>, then a verified email
    /// address, and the subject itself as a last resort.
    /// </summary>
    public static string GetDisplayName(ClaimsPrincipal user) =>
        NonBlank(user.FindFirstValue("preferred_username"))
        ?? NonBlank(user.FindFirstValue("name"))
        ?? user.GetEmail()
        ?? user.GetSubject();

    /// <inheritdoc/>
    public async Task RecordAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // Nothing to record without a "sub": GetSubject then reports "anonymous", which is what
        // gets stored as the creator and is readable as it is.
        if (NonBlank(user.FindFirstValue("sub")) is not { } subject)
        {
            return;
        }

        var displayName = GetDisplayName(user);
        if (
            recorded.TryGetValue(subject, out var known)
            && string.Equals(known, displayName, StringComparison.Ordinal)
        )
        {
            return;
        }

        await repository.UpsertAsync(subject, displayName, cancellationToken);

        if (recorded.Count >= MaxRecorded)
        {
            recorded.Clear();
        }

        recorded[subject] = displayName;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, string>> GetDisplayNamesAsync(
        IEnumerable<string> subjects,
        CancellationToken cancellationToken
    )
    {
        var distinct = subjects.ToHashSet(StringComparer.Ordinal);
        var stored = await repository.GetDisplayNamesAsync(distinct, cancellationToken);

        return distinct.ToDictionary(
            subject => subject,
            subject => stored.GetValueOrDefault(subject, subject),
            StringComparer.Ordinal
        );
    }

    private static string? NonBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
