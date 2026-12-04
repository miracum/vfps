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
public sealed record PseudonymCreator(string Subject, Guid? BatchId = null)
{
    /// <summary>A direct call by <paramref name="user"/>.</summary>
    public static PseudonymCreator For(ClaimsPrincipal user) => new(user.GetSubject());

    /// <summary>A batch, on behalf of the user who started it.</summary>
    public static PseudonymCreator For(Data.Models.PseudonymizationJob job) =>
        new(job.CreatedBy, job.Id);
}
