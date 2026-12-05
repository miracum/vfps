using System.Security.Claims;

namespace Vfps.AppServices;

/// <summary>
/// Turns who is storing pseudonyms into the id recorded on them
/// (<see cref="Data.Models.Pseudonym.CreatedById"/>), and that id back into something a person can
/// read.
/// </summary>
public interface IPrincipalDirectory
{
    /// <summary>
    /// The name a browser sign-in carries, stored for <paramref name="user"/>'s subject whatever
    /// was on file before. Called when someone signs in, since that is the one principal sure to
    /// carry the IdP's full set of name claims.
    /// </summary>
    Task RecordSignInAsync(ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// Stores <paramref name="user"/>'s display name only if none is on file yet, or only their
    /// subject is: an API call's bearer or access token often carries fewer name claims than a
    /// sign-in, so it must not replace what <see cref="RecordSignInAsync"/> stored. Records
    /// nothing for a principal with no name claim at all. Called wherever someone starts or
    /// deletes a batch, so the batch page can name them; storing pseudonyms directly records it
    /// through <see cref="GetCreatorIdAsync"/>. Cheap to call repeatedly: a name already recorded by this
    /// process isn't written again.
    /// </summary>
    Task RecordAsync(ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// The id to store as <see cref="Data.Models.Pseudonym.CreatedById"/> for
    /// <paramref name="creator"/>, created on first use, recording the caller's name as
    /// <see cref="RecordAsync"/> does if <paramref name="creator"/> carries one. Cached for the
    /// life of the process, so a batch or a caller pays for the lookup once rather than per write.
    /// </summary>
    Task<long> GetCreatorIdAsync(PseudonymCreator creator, CancellationToken cancellationToken);

    /// <summary>
    /// The display name for each of <paramref name="subjects"/>; a subject with none on file maps
    /// to itself.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> DescribeSubjectsAsync(
        IEnumerable<string> subjects,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// How each of <paramref name="creatorIds"/> is shown: the display name on file for its
    /// subject, or the subject itself if there is none, and its batch if it is one.
    /// </summary>
    Task<IReadOnlyDictionary<long, CreatorDisplay>> DescribeCreatorsAsync(
        IEnumerable<long> creatorIds,
        CancellationToken cancellationToken
    );
}

/// <summary>A creator as the UI shows it - see <see cref="IPrincipalDirectory.DescribeCreatorsAsync"/>.</summary>
public record CreatorDisplay(string Name, Guid? BatchId);
