using Mediator;

namespace FSH.Modules.Authorization.Contracts.v1.Discovery;

public sealed record DiscoverResourcesQuery(
    string? Search,
    string? Cursor,
    int PageSize = 50,
    string? AuthorizationToken = null) : IQuery<DiscoveredResourcePage>;

public sealed record DiscoveredResource(
    AuthorizationObjectType ResourceType,
    Guid Id,
    string Name,
    Guid? ParentId,
    DateTimeOffset CreatedAt);

public sealed record DiscoveredResourcePage(
    IReadOnlyList<DiscoveredResource> Items,
    string? NextCursor,
    string AuthorizationToken);

public interface IFileDiscoveryMetadata
{
    ValueTask<IReadOnlyList<DiscoveredResource>> ReadAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default);
}
