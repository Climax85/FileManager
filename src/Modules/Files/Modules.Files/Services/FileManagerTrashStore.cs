using FSH.Framework.Core.Context;
using FSH.Framework.Core.Exceptions;
using FSH.Framework.Quota;
using FSH.Framework.Shared.Quota;
using FSH.Framework.Storage.Services;
using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Files.Contracts;
using FSH.Modules.Files.Data;
using FSH.Modules.Files.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FSH.Modules.Files.Services;

public sealed class FileManagerTrashStore(
    FilesDbContext db,
    FileAccessPolicyRegistry policies,
    ICurrentUser currentUser,
    IStorageService storage,
    IQuotaService quotas,
    ILogger<FileManagerTrashStore> logger) : IFileManagerTrash
{
    public async ValueTask<FileTrashItem> RequireManagedAsync(
        Guid fileId,
        bool includeDeleted,
        CancellationToken cancellationToken = default)
    {
        FileAsset file = await LoadFileManagerFileAsync(fileId, includeDeleted, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("file not found");
        string userId = currentUser.GetUserId().ToString("D");
        var policy = policies.Resolve(file.OwnerType) ?? throw new ForbiddenException("no policy");
        var context = AccessContext(file);
        if (!await policy.CanDeleteAsync(context, userId, cancellationToken).ConfigureAwait(false))
        {
            throw new ForbiddenException("manager access is required");
        }

        return Item(file);
    }

    public async ValueTask SoftDeleteAsync(
        Guid fileId,
        Guid deletionId,
        DateTimeOffset deletedAt,
        string deletedBy,
        CancellationToken cancellationToken = default)
    {
        FileAsset file = await LoadFileManagerFileAsync(fileId, includeDeleted: false, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("file not found");
        file.SoftDelete(deletedBy, deletedAt, deletionId);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask RestoreAsync(Guid fileId, CancellationToken cancellationToken = default)
    {
        FileAsset file = await LoadFileManagerFileAsync(fileId, includeDeleted: true, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("file not found");
        file.Restore();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask SoftDeleteFoldersAsync(
        IReadOnlyCollection<Guid> folderIds,
        Guid deletionId,
        DateTimeOffset deletedAt,
        string deletedBy,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folderIds);
        if (folderIds.Count == 0) return;
        List<FileAsset> files = await db.FileAssets
            .Where(file => (file.OwnerType == "MyFiles" || file.OwnerType == "User")
                && file.ParentFolderId != null
                && folderIds.Contains(file.ParentFolderId.Value))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (FileAsset file in files)
        {
            file.SoftDelete(deletedBy, deletedAt, deletionId);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask RestoreDeletionAsync(Guid deletionId, CancellationToken cancellationToken = default)
    {
        List<FileAsset> files = await db.FileAssets.IgnoreQueryFilters()
            .Where(file => EF.Property<string>(file, "TenantId") == currentUser.GetTenant()
                && (file.OwnerType == "MyFiles" || file.OwnerType == "User") && file.IsDeleted && file.DeletionId == deletionId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (FileAsset file in files)
        {
            file.Restore();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<IReadOnlyList<FileTrashItem>> ListManagedAsync(CancellationToken cancellationToken = default)
    {
        List<FileAsset> files = await db.FileAssets.AsNoTracking().IgnoreQueryFilters()
            .Where(file => EF.Property<string>(file, "TenantId") == currentUser.GetTenant()
                && (file.OwnerType == "MyFiles" || file.OwnerType == "User") && file.IsDeleted && file.DeletedOnUtc != null)
            .OrderByDescending(file => file.DeletedOnUtc)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        string userId = currentUser.GetUserId().ToString("D");
        var items = new List<FileTrashItem>(files.Count);
        foreach (FileAsset file in files)
        {
            var policy = policies.Resolve(file.OwnerType);
            if (policy is not null && await policy.CanDeleteAsync(AccessContext(file), userId, cancellationToken).ConfigureAwait(false))
            {
                items.Add(Item(file));
            }
        }

        return items;
    }

    public async ValueTask<IReadOnlyList<FileTrashItem>> ListExpiredAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default)
    {
        List<FileAsset> files = await db.FileAssets.AsNoTracking().IgnoreQueryFilters()
            .Where(file => EF.Property<string>(file, "TenantId") == currentUser.GetTenant()
                && (file.OwnerType == "MyFiles" || file.OwnerType == "User") && file.IsDeleted && file.DeletedOnUtc != null && file.DeletedOnUtc <= cutoff)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return files.Select(Item).ToArray();
    }

    public async ValueTask<IReadOnlyList<FileTrashItem>> PurgeAsync(
        IReadOnlyCollection<Guid> fileIds,
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileIds);
        if (fileIds.Count == 0) return [];
        List<FileAsset> files = await db.FileAssets.IgnoreQueryFilters()
            .Where(file => EF.Property<string>(file, "TenantId") == currentUser.GetTenant()
                && (file.OwnerType == "MyFiles" || file.OwnerType == "User")
                && fileIds.Contains(file.Id)
                && file.IsDeleted
                && file.DeletedOnUtc != null
                && file.DeletedOnUtc <= cutoff)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (files.Count == 0) return [];
        Guid[] stillDeletedIds = await db.FileAssets.IgnoreQueryFilters()
            .Where(file => fileIds.Contains(file.Id) && file.IsDeleted && file.DeletedOnUtc <= cutoff)
            .Select(file => file.Id)
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        files = [.. files.Where(file => stillDeletedIds.Contains(file.Id))];


        foreach (FileAsset file in files)
        {
            await storage.RemoveAsync(file.StorageKey, cancellationToken).ConfigureAwait(false);
        }

        Guid[] ids = files.Select(file => file.Id).ToArray();
        await db.FileAssets.IgnoreQueryFilters()
            .Where(file => EF.Property<string>(file, "TenantId") == currentUser.GetTenant() && ids.Contains(file.Id)
                && file.IsDeleted && file.DeletedOnUtc != null && file.DeletedOnUtc <= cutoff)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        long totalBytes = files.Sum(file => file.SizeBytes);
        if (totalBytes > 0)
        {
            try
            {
                await quotas.RecordAsync("", QuotaResource.StorageBytes, -totalBytes, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Quota refund failed for {Bytes} bytes", totalBytes);
            }
        }

        return files.Select(Item).ToArray();
    }

    private async ValueTask<FileAsset?> LoadFileManagerFileAsync(
        Guid fileId,
        bool includeDeleted,
        CancellationToken cancellationToken)
    {
        IQueryable<FileAsset> query = db.FileAssets;
        if (includeDeleted) query = query.IgnoreQueryFilters();
        return await query.SingleOrDefaultAsync(
            file => EF.Property<string>(file, "TenantId") == currentUser.GetTenant()
                && file.Id == fileId && (file.OwnerType == "MyFiles" || file.OwnerType == "User"), cancellationToken).ConfigureAwait(false);
    }


    private static FileAccessContext AccessContext(FileAsset file) => new(
        file.Id, file.OwnerType, file.OwnerId, file.CreatedByUserId, (int)file.Visibility, file.AuthorizationToken, file.AuthorizationConfirmed);

    private static FileTrashItem Item(FileAsset file) => new(
        file.Id,
        file.OriginalFileName,
        file.ParentFolderId,
        file.DeletedOnUtc ?? DateTimeOffset.MinValue,
        file.DeletionId,
        file.SizeBytes);
}
