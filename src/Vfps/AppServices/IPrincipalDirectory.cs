using System.Security.Claims;

namespace Vfps.AppServices;

/// <summary>
/// Maps the subjects recorded as creators (<see cref="Data.Models.Pseudonym.CreatedBy"/>) to names
/// a person can read.
/// </summary>
public interface IPrincipalDirectory
{
    /// <summary>
    /// Remembers <paramref name="user"/>'s current display name under their subject. Called
    /// wherever someone stores pseudonyms or starts a batch, so every creator that can appear in
    /// the UI has a name on file. Cheap to call repeatedly: a name already recorded by this
    /// process isn't written again.
    /// </summary>
    Task RecordAsync(ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// The display name for each of <paramref name="subjects"/>; a subject with none on file maps
    /// to itself.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> GetDisplayNamesAsync(
        IEnumerable<string> subjects,
        CancellationToken cancellationToken
    );
}
