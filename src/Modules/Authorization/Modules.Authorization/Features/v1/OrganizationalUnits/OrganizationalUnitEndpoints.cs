using FSH.Modules.Authorization.Contracts.v1.OrganizationalUnits;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace FSH.Modules.Authorization.Features.v1.OrganizationalUnits;

public static class CreateOrganizationalUnitEndpoint
{
    internal static RouteHandlerBuilder MapCreateOrganizationalUnitEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/units", async (
                [FromBody] CreateOrganizationalUnitRequest request,
                HttpContext httpContext,
                IMediator mediator,
                CancellationToken cancellationToken) =>
            {
                OrganizationalUnitResponse unit = await mediator.Send(
                    new CreateOrganizationalUnitCommand(request.Name, request.Type, request.ParentId), cancellationToken);
                httpContext.Response.Headers["X-Authz-Token"] = unit.AuthorizationToken;
                return Results.Created($"/api/v1/authorization/units/{unit.Id}", unit);
            })
            .WithName("CreateOrganizationalUnit")
            .WithSummary("Create an organizational unit or typed cost center")
            .Produces<OrganizationalUnitResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status503ServiceUnavailable);
}

public static class ChangeOrganizationalUnitParentEndpoint
{
    internal static RouteHandlerBuilder MapChangeOrganizationalUnitParentEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("/units/{unitId:guid}/parent", async (
                Guid unitId,
                [FromBody] ChangeOrganizationalUnitParentRequest request,
                HttpContext httpContext,
                IMediator mediator,
                CancellationToken cancellationToken) =>
            {
                OrganizationalUnitResponse unit = await mediator.Send(
                    new ChangeOrganizationalUnitParentCommand(unitId, request.ParentId), cancellationToken);
                httpContext.Response.Headers["X-Authz-Token"] = unit.AuthorizationToken;
                return Results.Ok(unit);
            })
            .WithName("ChangeOrganizationalUnitParent")
            .WithSummary("Move an organizational unit without cycles or cross-organization parents")
            .Produces<OrganizationalUnitResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status503ServiceUnavailable);
}

public static class AddOrganizationalUnitMemberEndpoint
{
    internal static RouteHandlerBuilder MapAddOrganizationalUnitMemberEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("/units/{unitId:guid}/members/{userId}", async (
                Guid unitId,
                string userId,
                HttpContext httpContext,
                IMediator mediator,
                CancellationToken cancellationToken) =>
            {
                OrganizationalUnitResponse unit = await mediator.Send(
                    new AddOrganizationalUnitMemberCommand(unitId, userId), cancellationToken);
                httpContext.Response.Headers["X-Authz-Token"] = unit.AuthorizationToken;
                return Results.Ok(unit);
            })
            .WithName("AddOrganizationalUnitMember")
            .WithSummary("Add a direct member to an organizational unit")
            .Produces<OrganizationalUnitResponse>()
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status503ServiceUnavailable);
}

public static class RemoveOrganizationalUnitMemberEndpoint
{
    internal static RouteHandlerBuilder MapRemoveOrganizationalUnitMemberEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("/units/{unitId:guid}/members/{userId}", async (
                Guid unitId,
                string userId,
                HttpContext httpContext,
                IMediator mediator,
                CancellationToken cancellationToken) =>
            {
                OrganizationalUnitResponse unit = await mediator.Send(
                    new RemoveOrganizationalUnitMemberCommand(unitId, userId), cancellationToken);
                httpContext.Response.Headers["X-Authz-Token"] = unit.AuthorizationToken;
                return Results.Ok(unit);
            })
            .WithName("RemoveOrganizationalUnitMember")
            .WithSummary("Remove a direct member and all inherited unit access")
            .Produces<OrganizationalUnitResponse>()
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status503ServiceUnavailable);
}
