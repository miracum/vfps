using Vfps.Data.Models;

namespace Vfps.Data;

/// <summary>Storage for <see cref="Principal"/> - see <see cref="AppServices.IPrincipalDirectory"/> for the cached front.</summary>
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
}
