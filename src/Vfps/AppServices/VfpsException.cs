namespace Vfps.AppServices;

/// <summary>
/// What kind of refusal a <see cref="VfpsException"/> is, independent of the protocol it is
/// reported over. Each surface - gRPC (and the REST API transcoded from it), the FHIR APIs, the
/// admin UI - translates a kind into its own status in exactly one place, so a new exception only
/// has to pick its kind to be reported correctly everywhere.
/// </summary>
public enum VfpsErrorKind
{
    /// <summary>The request itself is malformed - a blank value, an invalid pattern.</summary>
    InvalidArgument,

    /// <summary>Something the request names doesn't exist.</summary>
    NotFound,

    /// <summary>The caller isn't allowed to do this.</summary>
    Forbidden,

    /// <summary>What the request would create already exists, or contradicts what is stored.</summary>
    AlreadyExists,

    /// <summary>
    /// The request is well-formed, but the current state or configuration doesn't allow it - a
    /// namespace that doesn't permit multiple pseudonyms, a batch that hasn't finished yet.
    /// </summary>
    FailedPrecondition,

    /// <summary>The server couldn't complete a valid request.</summary>
    Internal,
}

/// <summary>
/// The base of every exception the app services throw to refuse a request. Anything that is not a
/// <see cref="VfpsException"/> is, by construction, unexpected - a bug or an unavailable
/// dependency - and is left to propagate as one rather than being reported as the caller's fault.
/// </summary>
public abstract class VfpsException(
    VfpsErrorKind kind,
    string message,
    Exception? innerException = null
) : Exception(message, innerException)
{
    private static readonly IReadOnlyDictionary<string, string> NoDetails =
        new Dictionary<string, string>();

    public VfpsErrorKind Kind { get; } = kind;

    /// <summary>
    /// Identifiers a client may want to read without parsing the message, e.g. the namespace a
    /// request named - sent as gRPC response trailers. Never includes original values, which a
    /// response must not echo back.
    /// </summary>
    public virtual IReadOnlyDictionary<string, string> Details => NoDetails;
}

/// <summary>
/// A request argument the app services reject - the deliberate counterpart of an
/// <see cref="ArgumentException"/>, which from here on only signals a bug. Keeping the two apart is
/// what lets every surface report this one as the caller's mistake without also blaming the caller
/// for an <see cref="ArgumentException"/> thrown by a bug somewhere in the framework.
/// </summary>
public class InvalidArgumentException(
    string message,
    string? parameterName = null,
    Exception? innerException = null
) : VfpsException(VfpsErrorKind.InvalidArgument, message, innerException)
{
    /// <summary>The parameter that was rejected, if the refusal is about a single one.</summary>
    public string? ParameterName { get; } = parameterName;
}
