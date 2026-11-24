using FSH.Modules.Authorization.Contracts.v1.Trash;
using FSH.Modules.Authorization.Services;
using Mediator;

namespace FSH.Modules.Authorization.Features.v1.Trash;

public sealed class DeleteFolderCommandHandler(TrashLifecycleService service)
    : ICommandHandler<DeleteFolderCommand, Unit>
{
    public async ValueTask<Unit> Handle(DeleteFolderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await service.DeleteFolderAsync(command.FolderId, command.AuthorizationToken, cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

public sealed class RestoreFolderCommandHandler(TrashLifecycleService service)
    : ICommandHandler<RestoreFolderCommand, Unit>
{
    public async ValueTask<Unit> Handle(RestoreFolderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await service.RestoreFolderAsync(command.FolderId, command.AuthorizationToken, cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

public sealed class ListTrashQueryHandler(TrashLifecycleService service)
    : IQueryHandler<ListTrashQuery, TrashPageResponse>
{
    public async ValueTask<TrashPageResponse> Handle(ListTrashQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await service.ListAsync(query.PageNumber, query.PageSize, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class GetTrashRetentionQueryHandler(TrashLifecycleService service)
    : IQueryHandler<GetTrashRetentionQuery, TrashRetentionResponse>
{
    public async ValueTask<TrashRetentionResponse> Handle(GetTrashRetentionQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await service.GetRetentionAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class UpdateTrashRetentionCommandHandler(TrashLifecycleService service)
    : ICommandHandler<UpdateTrashRetentionCommand, TrashRetentionResponse>
{
    public async ValueTask<TrashRetentionResponse> Handle(UpdateTrashRetentionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await service.UpdateRetentionAsync(command.RetentionDays, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class PurgeExpiredTrashCommandHandler(TrashLifecycleService service)
    : ICommandHandler<PurgeExpiredTrashCommand, PurgeExpiredTrashResponse>
{
    public async ValueTask<PurgeExpiredTrashResponse> Handle(PurgeExpiredTrashCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await service.PurgeExpiredAsync(cancellationToken).ConfigureAwait(false);
    }
}
