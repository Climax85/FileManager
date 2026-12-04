using FSH.Modules.Authorization.Contracts.v1.Trash;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace FSH.Modules.Authorization.Features.v1.Trash;

public static class DeleteFolderEndpoint
{
    internal static RouteHandlerBuilder MapDeleteFolderEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("/folders/{id:guid}", async (
                Guid id,
                [FromHeader(Name = "X-Authz-Token")] string? authorizationToken,
                IMediator mediator,
                CancellationToken cancellationToken) =>
            {
                await mediator.Send(new DeleteFolderCommand(id, authorizationToken), cancellationToken);
                return Results.NoContent();
            })
            .WithName("DeleteAuthorizationFolder")
            .WithSummary("Soft-delete a folder and its contents as a manager")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

    internal static RouteHandlerBuilder MapRestoreFolderEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/folders/{id:guid}/restore", async (
                Guid id,
                [FromHeader(Name = "X-Authz-Token")] string? authorizationToken,
                IMediator mediator,
                CancellationToken cancellationToken) =>
            {
                await mediator.Send(new RestoreFolderCommand(id, authorizationToken), cancellationToken);
                return Results.NoContent();
            })
            .WithName("RestoreAuthorizationFolder")
            .WithSummary("Restore a folder and its contents with grants intact")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

    internal static RouteHandlerBuilder MapListTrashEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/trash", async (
                int? pageNumber,
                int? pageSize,
                IMediator mediator,
                CancellationToken cancellationToken) =>
                Results.Ok(await mediator.Send(new ListTrashQuery(pageNumber ?? 1, pageSize ?? 50), cancellationToken)))
            .WithName("ListAuthorizationTrash")
            .WithSummary("List manageable deleted files and folders")
            .Produces<TrashPageResponse>();

    internal static RouteHandlerBuilder MapGetTrashRetentionEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/organization/trash-retention", async (IMediator mediator, CancellationToken cancellationToken) =>
                Results.Ok(await mediator.Send(new GetTrashRetentionQuery(), cancellationToken)))
            .WithName("GetTrashRetention")
            .WithSummary("Get the organization trash retention period")
            .Produces<TrashRetentionResponse>();

    internal static RouteHandlerBuilder MapUpdateTrashRetentionEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("/organization/trash-retention", async (
                UpdateTrashRetentionCommand command,
                IMediator mediator,
                CancellationToken cancellationToken) =>
                Results.Ok(await mediator.Send(command, cancellationToken)))
            .WithName("UpdateTrashRetention")
            .WithSummary("Configure retention without automatically purging existing trash")
            .Produces<TrashRetentionResponse>()
            .Produces(StatusCodes.Status403Forbidden);

    internal static RouteHandlerBuilder MapPurgeExpiredTrashEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/trash/purge", async (IMediator mediator, CancellationToken cancellationToken) =>
                Results.Ok(await mediator.Send(new PurgeExpiredTrashCommand(), cancellationToken)))
            .WithName("PurgeExpiredTrash")
            .WithSummary("Explicitly purge expired trash as an organization administrator with MFA")
            .Produces<PurgeExpiredTrashResponse>()
            .Produces(StatusCodes.Status403Forbidden);
}
