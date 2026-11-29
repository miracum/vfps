using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Vfps.AppServices;
using Vfps.Protos;

namespace Vfps.Services;

/// <inheritdoc/>
public class PseudonymService(IPseudonymAppService pseudonymAppService)
    : Protos.PseudonymService.PseudonymServiceBase
{
    /// <inheritdoc/>
    public override async Task<PseudonymServiceCreateResponse> Create(
        PseudonymServiceCreateRequest request,
        ServerCallContext context
    )
    {
        var count = request.HasCount ? request.Count : 1;

        var upsertedPseudonyms = await pseudonymAppService.CreateAsync(
            request.Namespace,
            request.OriginalValue,
            count,
            context.GetUser(),
            context.CancellationToken
        );

        var response = new PseudonymServiceCreateResponse
        {
            Pseudonym = ToProto(upsertedPseudonyms[0]),
        };
        response.Pseudonyms.AddRange(upsertedPseudonyms.Select(ToProto));
        return response;
    }

    /// <inheritdoc/>
    public override async Task<PseudonymServiceAppendResponse> Append(
        PseudonymServiceAppendRequest request,
        ServerCallContext context
    )
    {
        // Unset and empty are the same thing in proto3: no request id, so no retry protection.
        Guid? requestId = null;
        if (request.RequestId.Length > 0)
        {
            if (!Guid.TryParse(request.RequestId, out var parsed))
            {
                throw new RpcException(
                    new Status(
                        StatusCode.InvalidArgument,
                        "request_id must be a UUID, e.g. 0b9a5e8c-6f0e-4f53-9c66-0f3c1e2a7d41."
                    )
                );
            }

            requestId = parsed;
        }

        var appended = await pseudonymAppService.AppendAsync(
            request.Namespace,
            request.OriginalValue,
            requestId,
            context.GetUser(),
            context.CancellationToken
        );

        return new PseudonymServiceAppendResponse { Pseudonym = ToProto(appended) };
    }

    /// <inheritdoc/>
    public override async Task<PseudonymServiceImportResponse> Import(
        PseudonymServiceImportRequest request,
        ServerCallContext context
    )
    {
        var imported = await pseudonymAppService.ImportAsync(
            request.Namespace,
            request.OriginalValue,
            request.PseudonymValue,
            context.GetUser(),
            context.CancellationToken
        );

        return new PseudonymServiceImportResponse { Pseudonym = ToProto(imported) };
    }

    /// <inheritdoc/>
    public override async Task<PseudonymServiceResolveResponse> Resolve(
        PseudonymServiceResolveRequest request,
        ServerCallContext context
    )
    {
        var pseudonyms = await pseudonymAppService.ResolveAsync(
            request.Namespace,
            request.OriginalValue,
            context.GetUser(),
            context.CancellationToken
        );

        if (pseudonyms.Count == 0)
        {
            // Deliberately without the original value in the trailing metadata, unlike Get's
            // "Pseudonym" entry above: a pseudonym is safe to echo back to a caller who already
            // sent it, an original value is the thing this service exists to keep out of logs and
            // error paths. The namespace alone is enough to tell the two 404s apart.
            var metadata = new Metadata { { "Namespace", request.Namespace } };

            throw new RpcException(
                new Status(
                    StatusCode.NotFound,
                    "No pseudonym exists in the namespace for the requested original value."
                ),
                metadata
            );
        }

        var response = new PseudonymServiceResolveResponse { Pseudonym = ToProto(pseudonyms[0]) };
        response.Pseudonyms.AddRange(pseudonyms.Select(ToProto));
        return response;
    }

    private static Pseudonym ToProto(Data.Models.Pseudonym pseudonym) =>
        new()
        {
            Namespace = pseudonym.NamespaceName,
            OriginalValue = pseudonym.OriginalValue,
            PseudonymValue = pseudonym.PseudonymValue,
            SequenceNumber = pseudonym.SequenceNumber,
            Meta = new Meta
            {
                CreatedAt = Timestamp.FromDateTimeOffset(pseudonym.CreatedAt),
                LastUpdatedAt = Timestamp.FromDateTimeOffset(pseudonym.LastUpdatedAt),
            },
        };

    /// <inheritdoc/>
    public override async Task<PseudonymServiceGetResponse> Get(
        PseudonymServiceGetRequest request,
        ServerCallContext context
    )
    {
        var pseudonym = await pseudonymAppService.ReverseLookupAsync(
            request.Namespace,
            request.PseudonymValue,
            context.GetUser(),
            context.CancellationToken
        );

        if (pseudonym is null)
        {
            var metadata = new Metadata
            {
                { "Namespace", request.Namespace },
                { "Pseudonym", request.PseudonymValue },
            };

            throw new RpcException(
                new Status(
                    StatusCode.NotFound,
                    "The requested pseudonym does not exist in the namespace."
                ),
                metadata
            );
        }

        return new PseudonymServiceGetResponse { Pseudonym = ToProto(pseudonym) };
    }

    /// <inheritdoc/>
    public override async Task<PseudonymServiceListResponse> List(
        PseudonymServiceListRequest request,
        ServerCallContext context
    )
    {
        var page = await pseudonymAppService.ListAsync(
            request.Namespace,
            request.PageSize,
            request.PageToken,
            request.IncludeTotalSize,
            context.GetUser(),
            context.CancellationToken
        );

        var response = new PseudonymServiceListResponse
        {
            Namespace = request.Namespace,
            NextPageToken = page.NextPageToken ?? string.Empty,
        };

        // OriginalValue is intentionally never set here - List never exposes it, by design.
        // See PseudonymAppService.ListAsync / PseudonymSummaryDto.
        response.Pseudonyms.AddRange(
            page.Items.Select(p => new Pseudonym
            {
                Namespace = p.NamespaceName,
                PseudonymValue = p.PseudonymValue,
                Meta = new Meta
                {
                    CreatedAt = Timestamp.FromDateTimeOffset(p.CreatedAt),
                    LastUpdatedAt = Timestamp.FromDateTimeOffset(p.LastUpdatedAt),
                },
            })
        );

        if (page.TotalSize.HasValue)
        {
            response.TotalSize = page.TotalSize.Value;
        }

        return response;
    }
}
