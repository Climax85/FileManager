using System.Text;
using System.Text.Json;
using FSH.Framework.Core.Context;
using FSH.Framework.Core.Exceptions;
using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Contracts.v1.Discovery;
using FSH.Modules.Authorization.Data;
using FSH.Modules.Identity.Contracts.Services;
using Microsoft.EntityFrameworkCore;

namespace FSH.Modules.Authorization.Services;

public sealed class ResourceDiscoveryService(
    AuthorizationDbContext db,
    ICurrentUser currentUser,
    IOrganizationMembershipReader membershipReader,
    IPermissionChecker permissionChecker,
    IAuthorizationDiscovery authorizationDiscovery,
    IFileDiscoveryMetadata fileMetadata)
{
    public async ValueTask<DiscoveredResourcePage> DiscoverAsync(
        DiscoverResourcesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        string? tenant = currentUser.GetTenant();
        if (string.IsNullOrWhiteSpace(tenant)) throw new NotFoundException("resources not found");
        UserId userId = new(currentUser.GetUserId().ToString("D"));
        if (!await membershipReader.IsActiveMemberAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException("resources not found");
        }

        DiscoveryCursor cursor = DecodeCursor(query.Cursor);
        AuthorizationConsistency? consistency = query.AuthorizationToken is null
            ? AuthorizationConsistency.MinimizeLatency()
            : AuthorizationConsistency.AtLeastAsFresh(new AuthorizationToken(query.AuthorizationToken));
        AuthorizationResourcePage folders = await authorizationDiscovery.LookupResourcesAsync(new LookupResourcesRequest(
            userId, AuthorizationObjectType.Folder, AuthorizationPermission.View, query.PageSize,
            cursor.Folder is null ? null : new AuthorizationCursor(cursor.Folder), consistency), cancellationToken).ConfigureAwait(false);
        AuthorizationResourcePage files = await authorizationDiscovery.LookupResourcesAsync(new LookupResourcesRequest(
            userId, AuthorizationObjectType.File, AuthorizationPermission.View, query.PageSize,
            cursor.File is null ? null : new AuthorizationCursor(cursor.File), consistency), cancellationToken).ConfigureAwait(false);

        AuthorizationObject[] candidates = [.. folders.Resources, .. files.Resources];
        PermissionCheck[] checks = [.. candidates.Select(resource => new PermissionCheck(
            userId, resource, AuthorizationPermission.View, consistency))];
        IReadOnlyList<PermissionCheckResult> authorized = await permissionChecker.CheckBulkAsync(
            new BulkPermissionCheck(checks), cancellationToken).ConfigureAwait(false);
        var allowed = authorized.Where(x => x.IsAllowed)
            .Select(x => (x.Request.Resource.Type, x.Request.Resource.ObjectId))
            .ToHashSet();
        Guid[] folderIds = [.. folders.Resources
            .Where(x => allowed.Contains((x.Type, x.ObjectId)))
            .Select(x => Guid.Parse(x.ObjectId))];
        List<DiscoveredResource> items = await db.Folders.AsNoTracking()
            .Where(x => folderIds.Contains(x.Id.Value) && !x.IsDeleted && x.SynchronizationId != null
                && db.RelationshipSyncs.Any(sync => sync.OperationId == x.SynchronizationId
                    && sync.Status == RelationshipSynchronizationStatus.Confirmed))
            .Select(x => new DiscoveredResource(
                AuthorizationObjectType.Folder, x.Id.Value, x.Name, x.ParentId.HasValue ? x.ParentId.Value.Value : null, x.CreatedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        Guid[] fileIds = [.. files.Resources
            .Where(x => allowed.Contains((x.Type, x.ObjectId)))
            .Select(x => Guid.Parse(x.ObjectId))];
        items.AddRange(await fileMetadata.ReadAsync(fileIds, cancellationToken).ConfigureAwait(false));
        items.InsertRange(0, cursor.Pending ?? []);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            items = [.. items.Where(x => x.Name.Contains(query.Search.Trim(), StringComparison.OrdinalIgnoreCase))];
        }
        DiscoveredResource[] ordered = [.. items
            .GroupBy(x => (x.ResourceType, x.Id))
            .Select(x => x.First())
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Id)];
        DiscoveredResource[] page = [.. ordered.Take(query.PageSize)];
        DiscoveredResource[] remaining = [.. ordered.Skip(query.PageSize)];
        string? nextCursor = EncodeCursor(folders.NextCursor?.Value, files.NextCursor?.Value, remaining);
        string token = files.LookedUpAt?.Value ?? folders.LookedUpAt?.Value ?? query.AuthorizationToken ?? string.Empty;
        return new DiscoveredResourcePage(page, nextCursor, token);
    }

    private static DiscoveryCursor DecodeCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return new DiscoveryCursor(null, null);
        try
        {
            return JsonSerializer.Deserialize<DiscoveryCursor>(Encoding.UTF8.GetString(Convert.FromBase64String(cursor)))
                ?? new DiscoveryCursor(null, null);
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            throw new ArgumentException("Invalid discovery cursor.", nameof(cursor), exception);
        }
    }

    private static string? EncodeCursor(string? folder, string? file, DiscoveredResource[] pending) =>
        folder is null && file is null && pending.Length == 0
            ? null
            : Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new DiscoveryCursor(folder, file, pending))));

    private sealed record DiscoveryCursor(string? Folder, string? File, IReadOnlyList<DiscoveredResource>? Pending = null);
}
