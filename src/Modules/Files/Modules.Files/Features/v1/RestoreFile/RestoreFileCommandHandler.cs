using FSH.Framework.Core.Context;
using FSH.Framework.Core.Exceptions;
using FSH.Modules.Auditing.Contracts;
using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Files.Contracts.v1.Commands;
using FSH.Modules.Files.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace FSH.Modules.Files.Features.v1.RestoreFile;

public sealed class RestoreFileCommandHandler(
    FilesDbContext db,
    ICurrentUser currentUser,
    IFileManagerTrash fileManagerTrash,
    IAuditClient auditClient)
    : ICommandHandler<RestoreFileCommand, Unit>
{
    public async ValueTask<Unit> Handle(RestoreFileCommand cmd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cmd);

        // IgnoreQueryFilters because the SoftDelete filter would otherwise hide the row.
        var f = await db.FileAssets
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == cmd.FileAssetId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException("file not found");

        if (f.OwnerType is "MyFiles" or "User")
        {
            string userId = currentUser.GetUserId().ToString("D");
            try
            {
                await fileManagerTrash.RequireManagedAsync(f.Id, includeDeleted: true, cancellationToken).ConfigureAwait(false);
            }
            catch (ForbiddenException)
            {
                await AuditAsync(SecurityAction.PermissionDenied, userId, f.Id, "ManageRequired", cancellationToken).ConfigureAwait(false);
                throw;
            }

            await fileManagerTrash.RestoreAsync(f.Id, cancellationToken).ConfigureAwait(false);
            await AuditAsync(SecurityAction.ResourceRestored, userId, f.Id, "Succeeded", cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }

        if (!f.IsDeleted)
        {
            return Unit.Value; // Preserve specialized module idempotent restore behavior.
        }

        f.Restore();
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
