using Mediator;

namespace FSH.Modules.Authorization.Contracts.v1.Trash;

public sealed record DeleteFolderCommand(Guid FolderId, string? AuthorizationToken = null) : ICommand<Unit>;

public sealed record RestoreFolderCommand(Guid FolderId, string? AuthorizationToken = null) : ICommand<Unit>;

public sealed record TrashItemResponse(
    string ResourceType,
    Guid Id,
    string Name,
    Guid? ParentFolderId,
    DateTimeOffset DeletedOnUtc,
    long? SizeBytes);

public sealed record TrashPageResponse(
    IReadOnlyList<TrashItemResponse> Items,
    int PageNumber,
    int PageSize,
    long TotalCount,
    int TotalPages);

public sealed record ListTrashQuery(int PageNumber = 1, int PageSize = 50)
    : IQuery<TrashPageResponse>;

public sealed record TrashRetentionResponse(int RetentionDays);

public sealed record GetTrashRetentionQuery() : IQuery<TrashRetentionResponse>;

public sealed record UpdateTrashRetentionCommand(int RetentionDays) : ICommand<TrashRetentionResponse>;

public sealed record PurgeExpiredTrashResponse(int PurgedFiles, int PurgedFolders);

public sealed record PurgeExpiredTrashCommand() : ICommand<PurgeExpiredTrashResponse>;
