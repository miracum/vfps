using Hl7.Fhir.Model;
using Vfps.AppServices;
using Vfps.Fhir.Mii;

namespace Vfps.Fhir;

/// <summary>
/// The FHIR error a refusal from the app services is answered with - the one place the FHIR APIs
/// decide this, shared by the original <see cref="FhirController"/> and every version of the MII
/// API: a version changes how the operations' parameters are shaped, not what a missing namespace
/// or a refused permission means. Anything that isn't a <see cref="VfpsException"/> - a bug, an
/// unreachable database - is not mapped here and is left to propagate.
/// </summary>
internal static class AppServiceErrors
{
    public static FhirOperationResult Map(VfpsException exception)
    {
        var (statusCode, issueType) = exception switch
        {
            // 422 rather than the 400 its kind would suggest: the request is well-formed, the
            // value just fails a rule its namespace enforces - the same answer as the other rules
            // below, which is what a FHIR client tells apart from a malformed request.
            OriginalValueValidationException => (
                StatusCodes.Status422UnprocessableEntity,
                OperationOutcome.IssueType.BusinessRule
            ),
            _ => exception.Kind switch
            {
                VfpsErrorKind.InvalidArgument => (
                    StatusCodes.Status400BadRequest,
                    OperationOutcome.IssueType.Invalid
                ),
                VfpsErrorKind.NotFound => (
                    StatusCodes.Status404NotFound,
                    OperationOutcome.IssueType.NotFound
                ),
                VfpsErrorKind.Forbidden => (
                    StatusCodes.Status403Forbidden,
                    OperationOutcome.IssueType.Forbidden
                ),
                VfpsErrorKind.AlreadyExists => (
                    StatusCodes.Status409Conflict,
                    OperationOutcome.IssueType.Conflict
                ),
                // Every rule a namespace enforces on a request that is itself well-formed - a
                // value missing from its parent, settings that don't allow what was asked.
                VfpsErrorKind.FailedPrecondition => (
                    StatusCodes.Status422UnprocessableEntity,
                    OperationOutcome.IssueType.BusinessRule
                ),
                VfpsErrorKind.Internal => (
                    StatusCodes.Status500InternalServerError,
                    OperationOutcome.IssueType.Exception
                ),
                _ => throw new ArgumentOutOfRangeException(nameof(exception), exception.Kind, null),
            },
        };

        return FhirOperationResult.Error(statusCode, issueType, exception.Message);
    }
}
