using System.Security.Claims;
using Vfps.Data.Models;

namespace Vfps.AppServices;

/// <summary>
/// Namespace operations shared by the gRPC adapter (<see cref="Services.NamespaceService"/>) and
/// Blazor Server components, so business logic and authorization live in exactly one place
/// regardless of caller. Every method takes the caller's <see cref="ClaimsPrincipal"/> explicitly
/// (rather than resolving "current user" ambiently) since it needs to work identically whether
/// the caller is a gRPC request or a Blazor Server component.
/// </summary>
public interface INamespaceAppService
{
    /// <summary>
    /// Creates the given namespace. <paramref name="namespaceToCreate"/> only needs
    /// Name/Description/PseudonymGenerationMethod/PseudonymLength/PseudonymPrefix/PseudonymSuffix/
    /// OriginalValueValidationRegex populated - CreatedAt/LastUpdatedAt are set here. Requires
    /// admin access.
    /// </summary>
    /// <exception cref="InvalidArgumentException">
    /// <see cref="Namespace.PseudonymLength"/> is invalid for the chosen generation method,
    /// <see cref="Namespace.OriginalValueValidationRegex"/> is set but not a valid regular
    /// expression, <see cref="Namespace.ParentName"/> is the namespace's own name, or
    /// <see cref="Namespace.ParentValidationMode"/> is set without a
    /// <see cref="Namespace.ParentName"/>.
    /// </exception>
    /// <exception cref="NamespaceNotFoundException">
    /// <see cref="Namespace.ParentName"/> is set but no such namespace exists.
    /// </exception>
    Task<Namespace> CreateAsync(
        Namespace namespaceToCreate,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Lists namespaces the caller has read access to (all of them, if admin). Namespace
    /// cardinality is expected to stay low (unlike pseudonyms), so this intentionally isn't
    /// paginated.
    /// </summary>
    Task<IReadOnlyList<Namespace>> GetAllAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>Gets a single namespace by name. Requires read access to that namespace.</summary>
    /// <exception cref="NamespaceNotFoundException">No namespace named <paramref name="namespaceName"/> exists.</exception>
    Task<Namespace> GetAsync(
        string namespaceName,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Deletes a namespace and every pseudonym it contains. Requires admin access - there's no
    /// existing namespace-scoped write grant to check once it's gone, same reasoning as
    /// <see cref="CreateAsync"/>.
    /// </summary>
    /// <exception cref="NamespaceNotFoundException">No namespace named <paramref name="namespaceName"/> exists.</exception>
    /// <exception cref="NamespaceHasChildrenException">
    /// The namespace still has child namespaces, which must be deleted first.
    /// </exception>
    Task DeleteAsync(
        string namespaceName,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Replaces a namespace's description and original value validation regex, the only parts of
    /// a namespace that can change after creation. Null removes either. Requires admin access,
    /// like creating and deleting.
    ///
    /// A changed regex only governs original values new to the namespace: values that already
    /// have a pseudonym stay resolvable even if they no longer match (see
    /// <see cref="IPseudonymAppService.ResolveAsync"/>).
    /// </summary>
    /// <exception cref="NamespaceNotFoundException">No namespace named <paramref name="namespaceName"/> exists.</exception>
    /// <exception cref="InvalidArgumentException">
    /// <paramref name="originalValueValidationRegex"/> is set but not a valid regular expression.
    /// </exception>
    Task<Namespace> UpdateAsync(
        string namespaceName,
        string? description,
        string? originalValueValidationRegex,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Lists the direct children of a namespace - those whose <see cref="Namespace.ParentName"/>
    /// is <paramref name="namespaceName"/>. Non-recursive: callers wanting a full subtree call
    /// this once per level. Requires read access to the parent namespace; the returned children
    /// are additionally filtered to those the caller can read, exactly as
    /// <see cref="GetAllAsync"/> does.
    /// </summary>
    /// <exception cref="NamespaceNotFoundException">No namespace named <paramref name="namespaceName"/> exists.</exception>
    Task<IReadOnlyList<Namespace>> ListChildrenAsync(
        string namespaceName,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// The periodically recomputed pseudonym count of every namespace the caller has read access
    /// to, filtered per-row exactly as <see cref="GetAllAsync"/> does - a count says that a
    /// namespace exists, so one the caller can't read must not show up here either.
    ///
    /// A stored snapshot, not a live count (see <see cref="Metrics.PseudonymCountMetrics"/>): each
    /// row's <see cref="PseudonymCount.ComputedAt"/> says how current it is, and a namespace that
    /// hasn't been counted yet - or none, before the first recompute - simply has no row.
    /// </summary>
    Task<IReadOnlyList<PseudonymCount>> GetPseudonymCountsAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    );
}

/// <summary>
/// Thrown when creating a namespace whose name already exists. Apart from its description and
/// validation regex, a namespace is immutable by design - callers must delete and re-create
/// instead.
/// </summary>
public class NamespaceAlreadyExistsException(string namespaceName)
    : VfpsException(
        VfpsErrorKind.AlreadyExists,
        $"A namespace named '{namespaceName}' already exists."
    )
{
    public string NamespaceName { get; } = namespaceName;

    public override IReadOnlyDictionary<string, string> Details =>
        new Dictionary<string, string> { ["Namespace"] = NamespaceName };
}

/// <summary>
/// Thrown when deleting a namespace that still has child namespaces. Deleting it would strand
/// (or, with a cascading constraint, silently destroy) every pseudonymization level below it, so
/// the children have to be deleted explicitly first.
/// </summary>
public class NamespaceHasChildrenException(string namespaceName)
    : VfpsException(
        VfpsErrorKind.FailedPrecondition,
        $"The namespace '{namespaceName}' still has child namespaces and cannot be deleted. "
            + "Delete its children first."
    )
{
    public string NamespaceName { get; } = namespaceName;

    public override IReadOnlyDictionary<string, string> Details =>
        new Dictionary<string, string> { ["Namespace"] = NamespaceName };
}
