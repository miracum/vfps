using System.Security.Claims;
using Vfps.Authorization;

namespace Vfps.AppServices;

/// <summary>
/// Who a write stores pseudonyms on behalf of - recorded on them as
/// <see cref="Data.Models.Pseudonym.CreatedById"/>, through
/// <see cref="IPrincipalDirectory.GetCreatorIdAsync"/>.
/// The Trusted methods of <see cref="IPseudonymAppService"/> take one explicitly, since they have
/// no caller of their own to read it from.
/// </summary>
/// <param name="Subject">The <c>sub</c> of the user or service account responsible.</param>
/// <param name="BatchId">The batch doing the storing, if it is one; <paramref name="Subject"/> is then whoever started it.</param>
/// <param name="User">
/// The caller, for a direct call: <see cref="IPrincipalDirectory.GetCreatorIdAsync"/> then also
/// records their current name. A batch has none - its starter's name was recorded when they
/// started it.
/// </param>
public sealed record PseudonymCreator(
    string Subject,
    Guid? BatchId = null,
    ClaimsPrincipal? User = null
)
{
    /// <summary>A direct call by <paramref name="user"/>.</summary>
    public static PseudonymCreator For(ClaimsPrincipal user) => new(user.GetSubject(), User: user);

    /// <summary>A batch, on behalf of the user who started it.</summary>
    public static PseudonymCreator For(Data.Models.PseudonymizationJob job) =>
        new(job.CreatedBy, job.Id);
}
