using EntityFramework.Exceptions.Common;
using Microsoft.EntityFrameworkCore;
using Vfps.Data.Models;

namespace Vfps.Data;

/// <inheritdoc/>
public class PrincipalRepository(IDbContextFactory<PseudonymContext> contextFactory)
    : IPrincipalRepository
{
    /// <inheritdoc/>
    public async Task UpsertAsync(
        string subject,
        string displayName,
        bool replaceExisting,
        CancellationToken cancellationToken
    )
    {
        // Two attempts: the only way the first fails is a concurrent call inserting the same
        // subject between this one's read and its insert, and the second then finds that row.
        for (var attempt = 0; ; attempt++)
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            var existing = await context
                .Principals.AsTracking()
                .FirstOrDefaultAsync(p => p.Subject == subject, cancellationToken);

            if (existing is null)
            {
                context.Principals.Add(
                    new Principal
                    {
                        Subject = subject,
                        DisplayName = displayName,
                        LastUpdatedAt = DateTimeOffset.UtcNow,
                    }
                );
            }
            else if (
                !string.Equals(existing.DisplayName, displayName, StringComparison.Ordinal)
                && (replaceExisting || existing.DisplayName == subject)
            )
            {
                existing.DisplayName = displayName;
                existing.LastUpdatedAt = DateTimeOffset.UtcNow;
            }
            else
            {
                return;
            }

            try
            {
                await context.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (UniqueConstraintException) when (attempt == 0)
            {
                // A concurrent call stored the same row first: the next attempt reads it.
                continue;
            }
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, string>> GetDisplayNamesAsync(
        IReadOnlyCollection<string> subjects,
        CancellationToken cancellationToken
    )
    {
        if (subjects.Count == 0)
        {
            return new Dictionary<string, string>();
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context
            .Principals.AsNoTracking()
            .Where(p => subjects.Contains(p.Subject))
            .ToDictionaryAsync(p => p.Subject, p => p.DisplayName, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<long> GetOrCreateCreatorIdAsync(
        string subject,
        Guid? batchId,
        CancellationToken cancellationToken
    )
    {
        // Two attempts, for the same reason as UpsertAsync: a concurrent call can only win the
        // insert once, and the second attempt then finds its row. Read first because nearly every
        // call that gets this far (past the directory's cache) is for a creator already stored.
        for (var attempt = 0; ; attempt++)
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            var existing = await context
                .Creators.AsNoTracking()
                .Where(c =>
                    batchId == null
                        ? c.BatchId == null && c.Subject == subject
                        : c.BatchId == batchId
                )
                .Select(c => (long?)c.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (existing is { } id)
            {
                return id;
            }

            var creator = new Creator { Subject = subject, BatchId = batchId };
            context.Creators.Add(creator);
            try
            {
                await context.SaveChangesAsync(cancellationToken);
                return creator.Id;
            }
            catch (UniqueConstraintException) when (attempt == 0)
            {
                // A concurrent call stored the same row first: the next attempt reads it.
                continue;
            }
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<long, CreatorDescription>> DescribeCreatorsAsync(
        IReadOnlyCollection<long> creatorIds,
        CancellationToken cancellationToken
    )
    {
        if (creatorIds.Count == 0)
        {
            return new Dictionary<long, CreatorDescription>();
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await (
            from creator in context.Creators.AsNoTracking()
            where creatorIds.Contains(creator.Id)
            join principal in context.Principals.AsNoTracking()
                on creator.Subject equals principal.Subject
                into principals
            from principal in principals.DefaultIfEmpty()
            select new
            {
                creator.Id,
                Description = new CreatorDescription(
                    creator.Subject,
                    principal == null ? null : principal.DisplayName,
                    creator.BatchId
                ),
            }
        ).ToDictionaryAsync(c => c.Id, c => c.Description, cancellationToken);
    }
}
