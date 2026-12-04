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

    private readonly ConcurrentDictionary<(string Subject, Guid? BatchId), long> creatorIdCache =
        new();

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
    public async Task<long> GetCreatorIdAsync(
        PseudonymCreator creator,
        CancellationToken cancellationToken
    )
    {
        if (creator.User is { } user)
        {
            await RecordAsync(user, cancellationToken);
        }

        var key = (creator.Subject, creator.BatchId);
        if (creatorIdCache.TryGetValue(key, out var id))
        {
            return id;
        }

        id = await repository.GetOrCreateCreatorIdAsync(
            creator.Subject,
            creator.BatchId,
            cancellationToken
        );

        // Same bound as the name memo: a creator per batch means this one grows with every batch
        // run, so it can reach the cap in a long-lived process where the other never would.
        if (creatorIdCache.Count >= MaxRecorded)
        {
            creatorIdCache.Clear();
        }

        creatorIdCache[key] = id;
        return id;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, string>> DescribeSubjectsAsync(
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

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<long, CreatorDisplay>> DescribeCreatorsAsync(
        IEnumerable<long> creatorIds,
        CancellationToken cancellationToken
    )
    {
        var described = await repository.DescribeCreatorsAsync(
            creatorIds.ToHashSet(),
            cancellationToken
        );

        return described.ToDictionary(
            c => c.Key,
            c => new CreatorDisplay(c.Value.DisplayName ?? c.Value.Subject, c.Value.BatchId)
        );
    }

    private static string? NonBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
