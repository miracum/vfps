using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Vfps.AppServices;
using Vfps.Protos;

namespace Vfps.Services;

/// <inheritdoc/>
public class ProjectService(IProjectAppService projectAppService)
    : Protos.ProjectService.ProjectServiceBase
{
    /// <inheritdoc/>
    public override async Task<ProjectServiceCreateResponse> Create(
        ProjectServiceCreateRequest request,
        ServerCallContext context
    )
    {
        var projectToCreate = new Data.Models.Project
        {
            Name = request.Name,
            Description = request.HasDescription ? request.Description : null,
        };

        var created = await projectAppService.CreateAsync(
            projectToCreate,
            context.GetUser(),
            context.CancellationToken
        );

        return new ProjectServiceCreateResponse { Project = ToProto(created) };
    }

    /// <inheritdoc/>
    public override async Task<ProjectServiceGetResponse> Get(
        ProjectServiceGetRequest request,
        ServerCallContext context
    )
    {
        var project = await projectAppService.GetAsync(
            request.Name,
            context.GetUser(),
            context.CancellationToken
        );

        return new ProjectServiceGetResponse { Project = ToProto(project) };
    }

    /// <inheritdoc/>
    public override async Task<ProjectServiceListResponse> List(
        ProjectServiceListRequest request,
        ServerCallContext context
    )
    {
        var projects = await projectAppService.GetAllAsync(
            context.GetUser(),
            context.CancellationToken
        );

        var response = new ProjectServiceListResponse();
        response.Projects.AddRange(projects.Select(ToProto));

        return response;
    }

    /// <inheritdoc/>
    public override async Task<ProjectServiceUpdateResponse> Update(
        ProjectServiceUpdateRequest request,
        ServerCallContext context
    )
    {
        var changes = request.Project ?? new Project();
        if (string.IsNullOrEmpty(changes.Name))
        {
            throw new RpcException(
                new Status(StatusCode.InvalidArgument, "project.name is required.")
            );
        }

        var paths = UpdateMasks.Resolve(request.UpdateMask, changes, UpdatableFields);

        // Whatever the mask leaves out keeps its stored value. Read first even when the mask
        // covers everything, so a missing project is NOT_FOUND before anything else.
        var current = await projectAppService.GetAsync(
            changes.Name,
            context.GetUser(),
            context.CancellationToken
        );

        var updated = await projectAppService.UpdateAsync(
            changes.Name,
            paths.Contains("description")
                ? (changes.HasDescription ? changes.Description : null)
                : current.Description,
            context.GetUser(),
            context.CancellationToken
        );

        return new ProjectServiceUpdateResponse { Project = ToProto(updated) };
    }

    /// <inheritdoc/>
    public override async Task<ProjectServiceDeleteResponse> Delete(
        ProjectServiceDeleteRequest request,
        ServerCallContext context
    )
    {
        await projectAppService.DeleteAsync(
            request.Name,
            context.GetUser(),
            context.CancellationToken
        );

        return new ProjectServiceDeleteResponse();
    }

    /// <inheritdoc/>
    public override async Task<ProjectServiceAddNamespaceResponse> AddNamespace(
        ProjectServiceAddNamespaceRequest request,
        ServerCallContext context
    )
    {
        await projectAppService.AddNamespaceAsync(
            request.Name,
            request.Namespace,
            context.GetUser(),
            context.CancellationToken
        );

        return new ProjectServiceAddNamespaceResponse();
    }

    /// <inheritdoc/>
    public override async Task<ProjectServiceRemoveNamespaceResponse> RemoveNamespace(
        ProjectServiceRemoveNamespaceRequest request,
        ServerCallContext context
    )
    {
        await projectAppService.RemoveNamespaceAsync(
            request.Name,
            request.Namespace,
            context.GetUser(),
            context.CancellationToken
        );

        return new ProjectServiceRemoveNamespaceResponse();
    }

    // What Update can change - see UpdateMasks. A project's name is its identity, and its
    // namespaces change through AddNamespace and RemoveNamespace.
    private static readonly string[] UpdatableFields = ["description"];

    private static Project ToProto(Data.Models.Project project)
    {
        var proto = new Project
        {
            Name = project.Name,
            Meta = new Meta
            {
                CreatedAt = Timestamp.FromDateTimeOffset(project.CreatedAt),
                LastUpdatedAt = Timestamp.FromDateTimeOffset(project.LastUpdatedAt),
            },
        };

        // Absent rather than empty for a NULL column, and never assigned null: the generated
        // setter rejects it - see NamespaceService.ToProto.
        if (project.Description is not null)
        {
            proto.Description = project.Description;
        }

        proto.NamespaceNames.AddRange(
            project.Memberships.Select(m => m.NamespaceName).Order(StringComparer.Ordinal)
        );

        return proto;
    }
}
