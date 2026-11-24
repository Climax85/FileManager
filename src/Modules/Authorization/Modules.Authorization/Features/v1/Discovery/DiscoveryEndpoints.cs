using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

using FSH.Modules.Authorization.Contracts.v1.Discovery;
using FSH.Modules.Authorization.Services;
using Mediator;

namespace FSH.Modules.Authorization.Features.v1.Discovery;

public sealed class DiscoverResourcesQueryHandler(ResourceDiscoveryService service)
    : IQueryHandler<DiscoverResourcesQuery, DiscoveredResourcePage>
{
    public async ValueTask<DiscoveredResourcePage> Handle(DiscoverResourcesQuery query, CancellationToken cancellationToken) =>
        await service.DiscoverAsync(query, cancellationToken).ConfigureAwait(false);
}

public sealed class DiscoverResourcesQueryValidator : AbstractValidator<DiscoverResourcesQuery>
{
    public DiscoverResourcesQueryValidator()
    {
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Search).MaximumLength(256);
    }
}

public static class GetSharedResourcesEndpoint
{
    internal static RouteHandlerBuilder MapGetSharedResourcesEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/shared-with-me", async (
                string? cursor,
                int? pageSize,
                [FromHeader(Name = "X-Authz-Token")] string? authorizationToken,
                IMediator mediator,
                CancellationToken cancellationToken) =>
                Results.Ok(await mediator.Send(new DiscoverResourcesQuery(null, cursor, pageSize ?? 50, authorizationToken), cancellationToken)))
            .WithName("GetSharedResources")
            .WithSummary("List authorized files and folders shared with the current user")
            .Produces<DiscoveredResourcePage>();

    internal static RouteHandlerBuilder MapSearchResourcesEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/search", async (
                string query,
                string? cursor,
                int? pageSize,
                [FromHeader(Name = "X-Authz-Token")] string? authorizationToken,
                IMediator mediator,
                CancellationToken cancellationToken) =>
                Results.Ok(await mediator.Send(new DiscoverResourcesQuery(query, cursor, pageSize ?? 50, authorizationToken), cancellationToken)))
            .WithName("SearchAuthorizationResources")
            .WithSummary("Search authorized file and folder metadata without exact totals")
            .Produces<DiscoveredResourcePage>();
}
