using System.ComponentModel.DataAnnotations;

namespace Vfps.Data.Models;

/// <summary>
/// The readable name last seen for an authenticated subject - what lets the UI show who stored a
/// pseudonym (<see cref="Creator.Subject"/>) instead of an IdP's opaque <c>sub</c>.
/// </summary>
/// <remarks>
/// A lookup table rather than a name copied onto every pseudonym: the pseudonyms table is by far
/// the largest, and a person renamed at the IdP then shows under their current name everywhere.
/// Rows are written when someone signs in (see
/// <see cref="AppServices.IPrincipalDirectory.RecordSignInAsync"/>), and filled in, if missing,
/// whenever someone stores pseudonyms or starts a batch. Nothing references this table by foreign key - a subject
/// without a row here is simply shown as itself.
/// </remarks>
public class Principal
{
    /// <summary>The <c>sub</c> claim, exactly as <see cref="Authorization.ClaimsPrincipalExtensions.GetSubject"/> returns it.</summary>
    [Key]
    public required string Subject { get; set; }

    /// <summary>The display name from the most recent sign-in - see <see cref="AppServices.PrincipalDirectory.GetDisplayName"/>.</summary>
    public required string DisplayName { get; set; }

    /// <summary>When <see cref="DisplayName"/> was last written.</summary>
    public DateTimeOffset LastUpdatedAt { get; set; }
}
