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
            else if (!string.Equals(existing.DisplayName, displayName, StringComparison.Ordinal))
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
            catch (UniqueConstraintException) when (attempt == 0) { }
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
}
