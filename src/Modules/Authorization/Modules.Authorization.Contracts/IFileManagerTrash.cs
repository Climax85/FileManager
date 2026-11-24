namespace FSH.Modules.Authorization.Contracts;

public sealed record FileTrashItem(
    Guid Id,
    string Name,
    Guid? ParentFolderId,
    DateTimeOffset DeletedOnUtc,
    Guid? DeletionId,
    long SizeBytes);

/// <summary>File Manager-owned trash persistence. Specialized Catalog, Tickets, and Chat files are excluded.</summary>
public interface IFileManagerTrash
{
    ValueTask<FileTrashItem> RequireManagedAsync(
        Guid fileId,
        bool includeDeleted,
        CancellationToken cancellationToken = default);

    ValueTask SoftDeleteAsync(
        Guid fileId,
        Guid deletionId,
        DateTimeOffset deletedAt,
        string deletedBy,
        CancellationToken cancellationToken = default);

    ValueTask RestoreAsync(Guid fileId, CancellationToken cancellationToken = default);

    ValueTask SoftDeleteFoldersAsync(
        IReadOnlyCollection<Guid> folderIds,
        Guid deletionId,
        DateTimeOffset deletedAt,
        string deletedBy,
        CancellationToken cancellationToken = default);

    ValueTask RestoreDeletionAsync(Guid deletionId, CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<FileTrashItem>> ListManagedAsync(CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<FileTrashItem>> ListExpiredAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<FileTrashItem>> PurgeAsync(
        IReadOnlyCollection<Guid> fileIds,
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default);
}
