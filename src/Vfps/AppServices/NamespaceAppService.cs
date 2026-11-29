using System.Security.Claims;
using EntityFramework.Exceptions.Common;
using Vfps.Authorization;
using Vfps.Data;
using Vfps.Data.Models;
using Vfps.PseudonymGenerators;

namespace Vfps.AppServices;

/// <inheritdoc cref="INamespaceAppService"/>
public class NamespaceAppService(
    INamespaceRepository namespaceRepository,
    IPseudonymCountRepository pseudonymCountRepository,
    INamespacePermissionChecker permissionChecker,
    INamespaceAccessGrantCache grantCache,
    PseudonymizationMethodsLookup methodsLookup
) : INamespaceAppService
{
    /// <inheritdoc/>
    public async Task<Namespace> CreateAsync(
        Namespace namespaceToCreate,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        // Namespace creation has no existing namespace to scope a read/write grant to, so it's
        // gated by admin access only.
        if (!permissionChecker.IsAdmin(user))
        {
            throw new ForbiddenException("Creating a namespace requires admin access.");
        }

        // The Blazor create form marks the name as required, but a submit that raced the form's
        // post-create model reset could still arrive with it cleared - and the gRPC/JSON API has
        // no such check of its own. A nameless namespace is unusable once created: nothing can
        // address it in a URL and no per-namespace access grant can name it.
        if (string.IsNullOrWhiteSpace(namespaceToCreate.Name))
        {
            throw new InvalidArgumentException(
                "A namespace name is required.",
                nameof(namespaceToCreate)
            );
        }

        // An external namespace stores its pseudonyms verbatim, so there is no length to speak of.
        if (
            namespaceToCreate.PseudonymLength <= 0
            && !PseudonymGenerators.PseudonymizationMethodsLookup.IsExternal(
                namespaceToCreate.PseudonymGenerationMethod
            )
        )
        {
            throw new InvalidArgumentException(
                "Pseudonym length must be larger than 0.",
                nameof(namespaceToCreate)
            );
        }

        // A namespace whose method no longer has a generator could never mint a pseudonym, and
        // the failure would otherwise land on whoever first tried to use it rather than on
        // whoever created it. VOPRF is the live case: it is only available where a VOPRF server
        // is configured.
        if (!methodsLookup.IsSupported(namespaceToCreate.PseudonymGenerationMethod))
        {
            throw new PseudonymGenerationMethodNotSupportedException(
                namespaceToCreate.PseudonymGenerationMethod
            );
        }

        // A value-dependent method derives the pseudonym from the original value, so a value has
        // exactly one pseudonym and there is no second distinct one to hand out. Allowing the
        // combination would mean a multi-pseudonym request either failing later or - worse -
        // quietly storing the same value twice under different sequence numbers.
        if (
            namespaceToCreate.AllowsMultiplePseudonyms
            && PseudonymGenerators.PseudonymizationMethodsLookup.IsValueDependent(
                namespaceToCreate.PseudonymGenerationMethod
            )
        )
        {
            throw new InvalidArgumentException(
                $"The '{namespaceToCreate.PseudonymGenerationMethod}' pseudonym generation method "
                    + "derives the pseudonym from the original value, so a value has exactly one "
                    + "pseudonym. It cannot be combined with allowing multiple pseudonyms per "
                    + "original value.",
                nameof(namespaceToCreate)
            );
        }

        // Some generation methods (UUIDs, SHA-256 hex, VOPRF) have no configurable length at all -
        // catch a mismatch here, at namespace creation, rather than leaving it to fail lazily on
        // every subsequent pseudonym creation in this namespace.
        var fixedLength = methodsLookup.GetFixedPseudonymLength(
            namespaceToCreate.PseudonymGenerationMethod
        );
        if (fixedLength is not null && namespaceToCreate.PseudonymLength != fixedLength)
        {
            throw new InvalidArgumentException(
                $"The '{namespaceToCreate.PseudonymGenerationMethod}' pseudonym generation "
                    + $"method requires a pseudonym length of exactly {fixedLength}.",
                nameof(namespaceToCreate)
            );
        }

        // Caught here, at namespace creation, rather than leaving an invalid pattern to fail
        // lazily on every subsequent pseudonym creation in this namespace. The admin UI shows the
        // very same verdict live as the pattern is typed (see Namespaces.razor), so reaching this
        // from there means the field was never touched after going bad - or the call came from
        // gRPC, which has no such field to type into.
        var patternError = OriginalValueValidation.DescribePatternError(
            namespaceToCreate.OriginalValueValidationRegex
        );
        if (patternError is not null)
        {
            throw new InvalidArgumentException(
                $"The original value validation regex '{namespaceToCreate.OriginalValueValidationRegex}' "
                    + $"is not a valid regular expression: {patternError}",
                nameof(namespaceToCreate)
            );
        }

        // A validation mode with nothing to validate against is a configuration mistake - caught
        // here rather than silently doing nothing on every subsequent pseudonym create.
        // Fully qualified: a `using Vfps.Protos` here would make the unqualified `Namespace`
        // used throughout this file ambiguous with the generated proto message of the same name.
        if (
            namespaceToCreate.ParentValidationMode != Protos.ParentValidationMode.Unspecified
            && string.IsNullOrEmpty(namespaceToCreate.ParentName)
        )
        {
            throw new InvalidArgumentException(
                "A parent validation mode requires a parent namespace to validate against.",
                nameof(namespaceToCreate)
            );
        }

        if (!string.IsNullOrEmpty(namespaceToCreate.ParentName))
        {
            // Can't happen today - the parent has to exist already, and this namespace doesn't
            // yet - but checked explicitly so a future relaxation of the set-once-at-creation
            // rule can't silently introduce a one-node cycle.
            if (namespaceToCreate.ParentName == namespaceToCreate.Name)
            {
                throw new InvalidArgumentException(
                    "A namespace cannot be its own parent.",
                    nameof(namespaceToCreate)
                );
            }

            if (
                await namespaceRepository.FindAsync(namespaceToCreate.ParentName, cancellationToken)
                is null
            )
            {
                throw new NamespaceNotFoundException(namespaceToCreate.ParentName);
            }
        }

        var now = DateTimeOffset.UtcNow;
        namespaceToCreate.CreatedAt = now;
        namespaceToCreate.LastUpdatedAt = now;

        try
        {
            await namespaceRepository.CreateAsync(namespaceToCreate, cancellationToken);
        }
        catch (UniqueConstraintException)
        {
            throw new NamespaceAlreadyExistsException(namespaceToCreate.Name);
        }

        return namespaceToCreate;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Namespace>> GetAllAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        var namespaces = await namespaceRepository.GetAllAsync(cancellationToken);

        // No single target namespace to gate GetAll on - filter the result set per-row against
        // the caller's resolved grants instead. Resolved once up front rather than per row: every
        // row would otherwise re-resolve the same caller against the same grant set.
        var permissions = await permissionChecker.ResolveAsync(user, cancellationToken);
        return [.. namespaces.Where(n => permissions.HasReadAccess(n.Name))];
    }

    /// <inheritdoc/>
    public async Task<Namespace> GetAsync(
        string namespaceName,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        var @namespace =
            await namespaceRepository.FindAsync(namespaceName, cancellationToken)
            ?? throw new NamespaceNotFoundException(namespaceName);

        if (!await permissionChecker.HasReadAccessAsync(user, namespaceName, cancellationToken))
        {
            throw new ForbiddenException(
                $"Read access to namespace '{namespaceName}' is required."
            );
        }

        return @namespace;
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(
        string namespaceName,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        // Same reasoning as CreateAsync - once the namespace is gone there's no per-namespace
        // write grant left to check, so this is gated by admin access only.
        if (!permissionChecker.IsAdmin(user))
        {
            throw new ForbiddenException("Deleting a namespace requires admin access.");
        }

        if (await namespaceRepository.FindAsync(namespaceName, cancellationToken) is null)
        {
            throw new NamespaceNotFoundException(namespaceName);
        }

        // Refused rather than cascaded: deleting a parent would otherwise destroy every
        // pseudonymization level built on top of it. The self-referencing foreign key is
        // ON DELETE RESTRICT too, so this check is about returning a clear error rather than a
        // raw constraint violation - the database is what actually holds the line under a race.
        if (await namespaceRepository.HasChildrenAsync(namespaceName, cancellationToken))
        {
            throw new NamespaceHasChildrenException(namespaceName);
        }

        await namespaceRepository.DeleteAsync(namespaceName, cancellationToken);

        // The namespace's grants went with it through ON DELETE CASCADE, but the cached snapshot
        // still holds them. Without this, a namespace re-created under the same name within
        // Authorization:GrantCacheDuration would inherit its predecessor's grants on this replica
        // - exactly what the cascade exists to prevent. Other replicas still serve their snapshot
        // until it expires, the same bound as for any other grant change.
        grantCache.Invalidate();
    }

    /// <inheritdoc/>
    public async Task<Namespace> UpdateAsync(
        string namespaceName,
        string? description,
        string? originalValueValidationRegex,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        // Gated like CreateAsync and DeleteAsync rather than by a namespace-scoped write grant:
        // write access is about pseudonyms, while this changes the namespace itself.
        if (!permissionChecker.IsAdmin(user))
        {
            throw new ForbiddenException("Editing a namespace requires admin access.");
        }

        // The same check as CreateAsync's, for the same reason.
        var patternError = OriginalValueValidation.DescribePatternError(
            originalValueValidationRegex
        );
        if (patternError is not null)
        {
            throw new InvalidArgumentException(
                $"The original value validation regex '{originalValueValidationRegex}' "
                    + $"is not a valid regular expression: {patternError}",
                nameof(originalValueValidationRegex)
            );
        }

        if (
            !await namespaceRepository.UpdateAsync(
                namespaceName,
                description,
                originalValueValidationRegex,
                DateTimeOffset.UtcNow,
                cancellationToken
            )
        )
        {
            throw new NamespaceNotFoundException(namespaceName);
        }

        return await namespaceRepository.FindAsync(namespaceName, cancellationToken)
            ?? throw new NamespaceNotFoundException(namespaceName);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Namespace>> ListChildrenAsync(
        string namespaceName,
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        if (await namespaceRepository.FindAsync(namespaceName, cancellationToken) is null)
        {
            throw new NamespaceNotFoundException(namespaceName);
        }

        var permissions = await permissionChecker.ResolveAsync(user, cancellationToken);
        if (!permissions.HasReadAccess(namespaceName))
        {
            throw new ForbiddenException(
                $"Read access to namespace '{namespaceName}' is required."
            );
        }

        var children = await namespaceRepository.ListChildrenAsync(
            namespaceName,
            cancellationToken
        );

        // Filtered per-row, exactly as GetAllAsync does - a caller who can read the parent but
        // not a given child simply doesn't see that child.
        return [.. children.Where(n => permissions.HasReadAccess(n.Name))];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PseudonymCount>> GetPseudonymCountsAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken
    )
    {
        var counts = await pseudonymCountRepository.ListAsync(cancellationToken);

        var permissions = await permissionChecker.ResolveAsync(user, cancellationToken);
        return [.. counts.Where(c => permissions.HasReadAccess(c.NamespaceName))];
    }
}
