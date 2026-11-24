using System.Net;
using FSH.Framework.Core.Context;
using FSH.Framework.Core.Exceptions;
using FSH.Modules.Auditing.Contracts;
using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Contracts.v1.Trash;
using FSH.Modules.Authorization.Data;
using FSH.Modules.Authorization.Domain;
using FSH.Modules.Identity.Contracts.Services;
using Microsoft.EntityFrameworkCore;

namespace FSH.Modules.Authorization.Services;

public sealed class TrashLifecycleService(
    AuthorizationDbContext db,
    ICurrentUser currentUser,
    IOrganizationMembershipReader membershipReader,
    IOrganizationAdminReader administratorReader,
    IOrganizationAdminMfaReader mfaReader,
    IFolderAuthorization folderAuthorization,
    IFileManagerTrash files,
    IRelationshipReader relationshipReader,
    IRelationshipWriter relationshipWriter,
    IAuditClient auditClient,
    TimeProvider timeProvider)
{
    public async ValueTask DeleteFolderAsync(
        Guid folderId,
        string? requestedToken,
        CancellationToken cancellationToken)
    {
        AccessContext context = await RequireActiveMemberAsync(cancellationToken).ConfigureAwait(false);
        FolderId id = new(folderId);
        await RequireFolderManagerAsync(context, id, requestedToken, cancellationToken).ConfigureAwait(false);
        List<Folder> allFolders = await LoadFoldersAsync(context.OrganizationId, cancellationToken).ConfigureAwait(false);
        Folder root = allFolders.SingleOrDefault(folder => folder.Id == id)
            ?? throw new NotFoundException("folder not found");
        if (root.IsRoot) throw BadRequest("The organization root cannot be deleted.");
        if (root.IsDeleted) throw new NotFoundException("folder not found");

        HashSet<FolderId> subtreeIds = Subtree(allFolders, id);
        Guid deletionId = Guid.CreateVersion7();
        DateTimeOffset deletedAt = timeProvider.GetUtcNow();
        int folderCount = 0;
        foreach (Folder folder in allFolders.Where(folder => subtreeIds.Contains(folder.Id) && !folder.IsDeleted))
        {
            folder.SoftDelete(context.UserId.Value, deletedAt, deletionId);
            folderCount++;
        }

        Guid[] folderIds = subtreeIds.Select(folderId => folderId.Value).ToArray();
        await files.SoftDeleteFoldersAsync(folderIds, deletionId, deletedAt, context.UserId.Value, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await AuditAsync(
            SecurityAction.ResourceDeleted,
            context,
            AuthorizationObjects.For(id),
            "Succeeded",
            new Dictionary<string, object?> { ["folderCount"] = folderCount },
            cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask RestoreFolderAsync(
        Guid folderId,
        string? requestedToken,
        CancellationToken cancellationToken)
    {
        AccessContext context = await RequireActiveMemberAsync(cancellationToken).ConfigureAwait(false);
        FolderId id = new(folderId);
        await RequireFolderManagerAsync(context, id, requestedToken, cancellationToken).ConfigureAwait(false);
        List<Folder> allFolders = await LoadFoldersAsync(context.OrganizationId, cancellationToken).ConfigureAwait(false);
        Folder root = allFolders.SingleOrDefault(folder => folder.Id == id)
            ?? throw new NotFoundException("folder not found");
        if (!root.IsDeleted || root.DeletionId is not Guid deletionId)
        {
            return;
        }

        if (root.ParentId is FolderId parentId
            && allFolders.SingleOrDefault(folder => folder.Id == parentId)?.IsDeleted == true)
        {
            throw BadRequest("Restore the parent folder before restoring this folder.");
        }

        int folderCount = 0;
        foreach (Folder folder in allFolders.Where(folder => folder.IsDeleted && folder.DeletionId == deletionId))
        {
            folder.Restore();
            folderCount++;
        }

        await files.RestoreDeletionAsync(deletionId, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await AuditAsync(
            SecurityAction.ResourceRestored,
            context,
            AuthorizationObjects.For(id),
            "Succeeded",
            new Dictionary<string, object?> { ["folderCount"] = folderCount },
            cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<TrashPageResponse> ListAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
    {
        AccessContext context = await RequireActiveMemberAsync(cancellationToken).ConfigureAwait(false);
        List<Folder> folders = await db.Folders.AsNoTracking()
            .Where(folder => folder.OrganizationId == context.OrganizationId && folder.IsDeleted && folder.DeletedOnUtc != null)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var items = new List<TrashItemResponse>();
        foreach (Folder folder in folders)
        {
            try
            {
                await folderAuthorization.RequireAsync(
                    folder.Id, AuthorizationPermission.Manage, cancellationToken: cancellationToken).ConfigureAwait(false);
                items.Add(new TrashItemResponse(
                    "Folder", folder.Id.Value, folder.Name, folder.ParentId?.Value, folder.DeletedOnUtc!.Value, null));
            }
            catch (NotFoundException)
            {
                // Deleted resources without current manage access are not disclosed in trash.
            }
        }

        IReadOnlyList<FileTrashItem> fileItems = await files.ListManagedAsync(cancellationToken).ConfigureAwait(false);
        items.AddRange(fileItems.Select(file => new TrashItemResponse(
            "File", file.Id, file.Name, file.ParentFolderId, file.DeletedOnUtc, file.SizeBytes)));

        int page = Math.Max(1, pageNumber);
        int size = Math.Clamp(pageSize, 1, 200);
        TrashItemResponse[] ordered = items
            .OrderByDescending(item => item.DeletedOnUtc)
            .ThenBy(item => item.Id)
            .ToArray();
        return new TrashPageResponse(
            ordered.Skip((page - 1) * size).Take(size).ToArray(),
            page,
            size,
            ordered.LongLength,
            (int)Math.Ceiling(ordered.LongLength / (double)size));
    }

    public async ValueTask<TrashRetentionResponse> GetRetentionAsync(CancellationToken cancellationToken)
    {
        AccessContext context = await RequireActiveMemberAsync(cancellationToken).ConfigureAwait(false);
        OrganizationTrashRetention? retention = await db.OrganizationTrashRetentions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.OrganizationId == context.OrganizationId, cancellationToken).ConfigureAwait(false);
        return new TrashRetentionResponse(retention?.RetentionDays ?? OrganizationTrashRetention.DefaultRetentionDays);
    }

    public async ValueTask<TrashRetentionResponse> UpdateRetentionAsync(
        int retentionDays,
        CancellationToken cancellationToken)
    {
        AccessContext context = await RequireAdministratorWithMfaAsync("TrashRetentionChangeDenied", cancellationToken).ConfigureAwait(false);
        OrganizationTrashRetention? retention = await db.OrganizationTrashRetentions
            .SingleOrDefaultAsync(x => x.OrganizationId == context.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (retention is null)
        {
            retention = OrganizationTrashRetention.CreateDefault(context.OrganizationId);
            db.OrganizationTrashRetentions.Add(retention);
        }

        retention.Update(retentionDays, context.UserId.Value, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await AuditAsync(
            SecurityAction.TrashRetentionChanged,
            context,
            AuthorizationObjects.For(context.OrganizationId),
            "Succeeded",
            new Dictionary<string, object?> { ["retentionDays"] = retentionDays },
            cancellationToken).ConfigureAwait(false);
        return new TrashRetentionResponse(retentionDays);
    }

    public async ValueTask<PurgeExpiredTrashResponse> PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        AccessContext context = await RequireAdministratorWithMfaAsync("TrashPurgeDenied", cancellationToken).ConfigureAwait(false);
        int retentionDays = (await GetRetentionAsync(cancellationToken).ConfigureAwait(false)).RetentionDays;
        DateTimeOffset cutoff = timeProvider.GetUtcNow().AddDays(-retentionDays);
        IReadOnlyList<FileTrashItem> expiredFiles = await files.ListExpiredAsync(cutoff, cancellationToken).ConfigureAwait(false);
        List<Folder> allFolders = await LoadFoldersAsync(context.OrganizationId, cancellationToken).ConfigureAwait(false);
        Folder[] expiredFolders = allFolders
            .Where(folder => folder.IsDeleted && folder.DeletedOnUtc != null && folder.DeletedOnUtc <= cutoff)
            .ToArray();

        AuthorizationObject[] resources = [
            ..expiredFiles.Select(file => AuthorizationObjects.For(new FileId(file.Id))),
            ..expiredFolders.Select(folder => AuthorizationObjects.For(folder.Id)),
        ];
        await RemoveRelationshipsAsync(resources, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<FileTrashItem> purgedFiles = await files.PurgeAsync(
            expiredFiles.Select(file => file.Id).ToArray(), cutoff, cancellationToken).ConfigureAwait(false);
        foreach (Folder folder in expiredFolders
            .OrderByDescending(folder => Depth(folder, allFolders)))
        {
            db.Folders.Remove(folder);
        }

        Guid[] fileIds = purgedFiles.Select(file => file.Id).ToArray();
        Guid[] folderIds = expiredFolders.Select(folder => folder.Id.Value).ToArray();
        await db.ResourceGrants
            .Where(grant =>
                (grant.ResourceType == AuthorizationObjectType.File && fileIds.Contains(grant.ResourceId))
                || (grant.ResourceType == AuthorizationObjectType.Folder && folderIds.Contains(grant.ResourceId)))
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        foreach (FileTrashItem file in purgedFiles)
        {
            await AuditAsync(SecurityAction.ResourcePurged, context, AuthorizationObjects.For(new FileId(file.Id)), "Succeeded", null, cancellationToken).ConfigureAwait(false);
        }

        foreach (Folder folder in expiredFolders)
        {
            await AuditAsync(SecurityAction.ResourcePurged, context, AuthorizationObjects.For(folder.Id), "Succeeded", null, cancellationToken).ConfigureAwait(false);
        }

        return new PurgeExpiredTrashResponse(purgedFiles.Count, expiredFolders.Length);
    }

    private async ValueTask<AccessContext> RequireActiveMemberAsync(CancellationToken cancellationToken)
    {
        string? tenant = currentUser.GetTenant();
        if (string.IsNullOrWhiteSpace(tenant)) throw new NotFoundException("resource not found");
        var context = new AccessContext(new OrganizationId(tenant), new UserId(currentUser.GetUserId().ToString("D")));
        if (!await membershipReader.IsActiveMemberAsync(context.UserId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException("resource not found");
        }

        return context;
    }

    private async ValueTask<AccessContext> RequireAdministratorWithMfaAsync(
        string denialReason,
        CancellationToken cancellationToken)
    {
        AccessContext context = await RequireActiveMemberAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<UserId> administrators = await administratorReader.GetAdministratorIdsAsync(cancellationToken).ConfigureAwait(false);
        bool isAdministrator = administrators.Contains(context.UserId);
        bool enrolled = isAdministrator && await mfaReader.HasCompletedEnrollmentAsync(context.UserId, cancellationToken).ConfigureAwait(false);
        bool completedMfa = currentUser.GetUserClaims()?.Any(claim => claim.Type == "amr" && claim.Value == "mfa") == true;
        if (isAdministrator && enrolled && completedMfa) return context;

        string reason = isAdministrator ? "MfaRequired" : "AdministratorRequired";
        await AuditAsync(
            SecurityAction.PolicyFailed,
            context,
            AuthorizationObjects.For(context.OrganizationId),
            $"{denialReason}:{reason}",
            null,
            cancellationToken).ConfigureAwait(false);
        throw new ForbiddenException("Organization administrator access with MFA is required.");
    }

    private async ValueTask RequireFolderManagerAsync(
        AccessContext context,
        FolderId folderId,
        string? requestedToken,
        CancellationToken cancellationToken)
    {
        try
        {
            AuthorizationToken? token = string.IsNullOrWhiteSpace(requestedToken) ? null : new AuthorizationToken(requestedToken);
            await folderAuthorization.RequireAsync(
                folderId, AuthorizationPermission.Manage, token, cancellationToken).ConfigureAwait(false);
        }
        catch (NotFoundException)
        {
            await AuditAsync(
                SecurityAction.PermissionDenied,
                context,
                AuthorizationObjects.For(folderId),
                "ManageRequired",
                null,
                cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    private async ValueTask RemoveRelationshipsAsync(
        IReadOnlyCollection<AuthorizationObject> resources,
        CancellationToken cancellationToken)
    {
        foreach (AuthorizationObject resource in resources)
        {
            AuthorizationCursor? cursor = null;
            do
            {
                AuthorizationRelationshipPage page = await relationshipReader.ReadAsync(
                    new RelationshipQuery(resource.Type, resource.ObjectId, Limit: 100, Cursor: cursor),
                    cancellationToken).ConfigureAwait(false);
                RelationshipMutation[] mutations = page.Relationships.Select(relationship => RelationshipMutation.Delete(
                    relationship.Resource, relationship.Relation, relationship.Subject)).ToArray();
                if (mutations.Length > 0)
                {
                    await relationshipWriter.WriteAsync(Guid.CreateVersion7(), mutations, cancellationToken).ConfigureAwait(false);
                }

                cursor = page.NextCursor;
            }
            while (cursor is not null);
        }
    }

    private ValueTask<List<Folder>> LoadFoldersAsync(
        OrganizationId organizationId,
        CancellationToken cancellationToken) =>
        new(db.Folders.Where(folder => folder.OrganizationId == organizationId)
            .ToListAsync(cancellationToken));

    private static HashSet<FolderId> Subtree(IReadOnlyCollection<Folder> folders, FolderId rootId)
    {
        var ids = new HashSet<FolderId> { rootId };
        bool added;
        do
        {
            added = false;
            foreach (Folder folder in folders)
            {
                if (folder.ParentId is FolderId parentId && ids.Contains(parentId)) added |= ids.Add(folder.Id);
            }
        }
        while (added);
        return ids;
    }

    private static int Depth(Folder folder, IReadOnlyCollection<Folder> folders)
    {
        int depth = 0;
        Folder? current = folder;
        var visited = new HashSet<FolderId>();
        while (current?.ParentId is FolderId parentId && visited.Add(parentId))
        {
            depth++;
            current = folders.SingleOrDefault(candidate => candidate.Id == parentId);
        }

        return depth;
    }

    private ValueTask AuditAsync(
        SecurityAction action,
        AccessContext context,
        AuthorizationObject resource,
        string reasonCode,
        IReadOnlyDictionary<string, object?>? details,
        CancellationToken cancellationToken)
    {
        var claims = new Dictionary<string, object?>
        {
            ["organizationId"] = context.OrganizationId.Value,
            ["resourceType"] = resource.Type.ToString(),
            ["resourceId"] = resource.ObjectId,
        };
        if (details is not null)
        {
            foreach ((string key, object? value) in details) claims[key] = value;
        }

        return auditClient.WriteSecurityAsync(
            action,
            subjectId: context.UserId.Value,
            authMethod: "SpiceDB",
            reasonCode: reasonCode,
            claims: claims,
            source: "Authorization",
            ct: cancellationToken);
    }

    private static CustomException BadRequest(string message) =>
        new(message, [], HttpStatusCode.BadRequest);

    private sealed record AccessContext(OrganizationId OrganizationId, UserId UserId);
}
