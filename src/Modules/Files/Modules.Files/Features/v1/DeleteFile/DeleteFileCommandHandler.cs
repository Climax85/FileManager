using FSH.Framework.Core.Context;
using FSH.Framework.Core.Exceptions;
using FSH.Modules.Auditing.Contracts;
using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Files.Contracts;
using FSH.Modules.Files.Contracts.v1.Commands;
using FSH.Modules.Files.Data;
using FSH.Modules.Files.Services;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace FSH.Modules.Files.Features.v1.DeleteFile;

public sealed class DeleteFileCommandHandler(
    FilesDbContext db,
    FileAccessPolicyRegistry policies,
    ICurrentUser currentUser,
    IFileManagerTrash fileManagerTrash,
    IAuditClient auditClient,
    TimeProvider timeProvider)
    : ICommandHandler<DeleteFileCommand, Unit>
{
    public async ValueTask<Unit> Handle(DeleteFileCommand cmd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cmd);

        var f = await db.FileAssets
            .FirstOrDefaultAsync(x => x.Id == cmd.FileAssetId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException("file not found");

        string userId = currentUser.GetUserId().ToString("D");
        if (f.OwnerType is "MyFiles" or "User")
        {
            try
            {
                await fileManagerTrash.RequireManagedAsync(f.Id, includeDeleted: false, cancellationToken).ConfigureAwait(false);
            }
            catch (ForbiddenException)
            {
                await AuditAsync(SecurityAction.PermissionDenied, userId, f.Id, "ManageRequired", cancellationToken).ConfigureAwait(false);
                throw;
            }

            await fileManagerTrash.SoftDeleteAsync(
                f.Id, Guid.CreateVersion7(), timeProvider.GetUtcNow(), userId, cancellationToken).ConfigureAwait(false);
            await AuditAsync(SecurityAction.ResourceDeleted, userId, f.Id, "Succeeded", cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }

        var policy = policies.Resolve(f.OwnerType)
            ?? throw new ForbiddenException("no policy");
        var ctx = new FileAccessContext(f.Id, f.OwnerType, f.OwnerId, f.CreatedByUserId, (int)f.Visibility, f.AuthorizationToken, f.AuthorizationConfirmed);
        if (!await policy.CanDeleteAsync(ctx, userId, cancellationToken).ConfigureAwait(false))
        {
            throw new ForbiddenException("not allowed to delete this file");
        }

        // Preserve specialized module lifecycle behavior outside the File Manager.
        db.FileAssets.Remove(f);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    private ValueTask AuditAsync(
        SecurityAction action,
        string userId,
        Guid fileId,
        string reasonCode,
        CancellationToken cancellationToken) =>
        auditClient.WriteSecurityAsync(
            action,
            subjectId: userId,
            authMethod: "SpiceDB",
            reasonCode: reasonCode,
            claims: new Dictionary<string, object?> { ["resourceType"] = "File", ["resourceId"] = fileId },
            source: "Files",
            ct: cancellationToken);
}
