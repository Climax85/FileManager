using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Contracts.v1.Discovery;
using FSH.Modules.Files.Contracts.v1.DTOs;
using FSH.Modules.Files.Data;
using FSH.Modules.Files.Domain;
using Microsoft.EntityFrameworkCore;

namespace FSH.Modules.Files.Services;

public sealed class FileDiscoveryMetadata(FilesDbContext db) : IFileDiscoveryMetadata
{
    public async ValueTask<IReadOnlyList<DiscoveredResource>> ReadAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0) return [];
        return await db.FileAssets.AsNoTracking()
            .Where(x => ids.Contains(x.Id)
                && (x.OwnerType == "MyFiles" || x.OwnerType == "User")
                && x.Status == FileAssetStatus.Available
                && x.ScanStatus == ScanStatus.Clean
                && x.AuthorizationSynchronizationStatus == RelationshipSynchronizationStatus.Confirmed)
            .Select(x => new DiscoveredResource(
                AuthorizationObjectType.File, x.Id, x.OriginalFileName, x.ParentFolderId, x.CreatedAtUtc))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
