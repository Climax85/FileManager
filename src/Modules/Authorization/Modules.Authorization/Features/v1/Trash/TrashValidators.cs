using FluentValidation;
using FSH.Modules.Authorization.Contracts.v1.Trash;

namespace FSH.Modules.Authorization.Features.v1.Trash;

public sealed class DeleteFolderCommandValidator : AbstractValidator<DeleteFolderCommand>
{
    public DeleteFolderCommandValidator() => RuleFor(x => x.FolderId).NotEmpty();
}

public sealed class RestoreFolderCommandValidator : AbstractValidator<RestoreFolderCommand>
{
    public RestoreFolderCommandValidator() => RuleFor(x => x.FolderId).NotEmpty();
}

public sealed class ListTrashQueryValidator : AbstractValidator<ListTrashQuery>
{
    public ListTrashQueryValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThan(0);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
    }
}

public sealed class UpdateTrashRetentionCommandValidator : AbstractValidator<UpdateTrashRetentionCommand>
{
    public UpdateTrashRetentionCommandValidator() => RuleFor(x => x.RetentionDays).InclusiveBetween(1, 3650);
}
public sealed class PurgeExpiredTrashCommandValidator : AbstractValidator<PurgeExpiredTrashCommand> { }
