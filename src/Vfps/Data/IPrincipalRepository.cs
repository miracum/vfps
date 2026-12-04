using Vfps.Data.Models;

namespace Vfps.Data;

/// <summary>
/// Storage for <see cref="Principal"/> and <see cref="Creator"/> - see
/// <see cref="AppServices.IPrincipalDirectory"/> for the cached front.
/// </summary>
public interface IPrincipalRepository
{
    /// <summary>
    /// Stores <paramref name="displayName"/> for <paramref name="subject"/>, inserting the row or
    /// updating it if the name changed. Safe against a concurrent call for the same subject.
    /// </summary>
    Task UpsertAsync(string subject, string displayName, CancellationToken cancellationToken);

    /// <summary>The stored display names of whichever of <paramref name="subjects"/> have one.</summary>
    Task<IReadOnlyDictionary<string, string>> GetDisplayNamesAsync(
        IReadOnlyCollection<string> subjects,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// The id of the <see cref="Creator"/> row for <paramref name="subject"/> calling directly
    /// (<paramref name="batchId"/> null) or for batch <paramref name="batchId"/>, adding the row
    /// if there isn't one yet. Safe against a concurrent call for the same creator.
    /// </summary>
    Task<long> GetOrCreateCreatorIdAsync(
        string subject,
        Guid? batchId,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Each of <paramref name="creatorIds"/> that exists, with its subject, its batch, and the
    /// display name on file for the subject (null if none).
    /// </summary>
    Task<IReadOnlyDictionary<long, CreatorDescription>> DescribeCreatorsAsync(
        IReadOnlyCollection<long> creatorIds,
        CancellationToken cancellationToken
    );
}

/// <summary>One <see cref="Creator"/> as <see cref="IPrincipalRepository.DescribeCreatorsAsync"/> reports it.</summary>
public record CreatorDescription(string Subject, string? DisplayName, Guid? BatchId);
