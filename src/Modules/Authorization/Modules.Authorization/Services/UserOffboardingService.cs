using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Data;
using FSH.Modules.Authorization.Domain;
using Microsoft.EntityFrameworkCore;

namespace FSH.Modules.Authorization.Services;

public sealed class UserOffboardingService(
    AuthorizationDbContext db,
    IRelationshipWriter relationshipWriter,
    TimeProvider timeProvider) : IUserOffboarding
{
    public async ValueTask OffboardAsync(
        OrganizationId organizationId,
        UserId userId,
        Guid? operationId = null,
        CancellationToken cancellationToken = default)
    {
        Guid syncOperationId = operationId ?? Guid.CreateVersion7();
        RelationshipSynchronization? sync = await db.RelationshipSyncs
            .SingleOrDefaultAsync(x => x.OperationId == syncOperationId, cancellationToken).ConfigureAwait(false);
        if (sync is null)
        {
            sync = RelationshipSynchronization.Pending(syncOperationId, organizationId);
            db.RelationshipSyncs.Add(sync);
        }
        sync.MarkFailed($"offboarding:{userId.Value}");

        List<ResourceGrant> grants = await db.ResourceGrants
            .Where(x => x.OrganizationId == organizationId
                && x.SubjectType == AuthorizationObjectType.User
                && x.SubjectId == userId.Value
                && x.Status != ResourceGrantStatus.Revoked)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        List<OrganizationalUnitMember> memberships = await db.OrganizationalUnitMembers
            .Where(x => x.OrganizationId == organizationId && x.UserId == userId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        DateTimeOffset now = timeProvider.GetUtcNow();
        var mutations = new List<RelationshipMutation>();
        foreach (ResourceGrant grant in grants)
        {
            grant.BeginRevocation(Guid.CreateVersion7(), now);
            mutations.Add(grant.RevocationMutation());
        }
        foreach (OrganizationalUnitMember membership in memberships)
        {
            mutations.Add(RelationshipMutation.Delete(
                AuthorizationObjects.For(membership.UnitId),
                AuthorizationRelation.DirectMember,
                AuthorizationSubjects.For(userId)));
        }
        if (mutations.Count == 0)
        {
            db.RelationshipSyncs.Remove(sync);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        RelationshipConfirmation confirmation = await relationshipWriter.WriteAsync(
            syncOperationId, mutations, cancellationToken).ConfigureAwait(false);
        foreach (ResourceGrant grant in grants)
        {
            grant.MarkRevoked(confirmation.WrittenAt.Value, now);
        }
        sync.MarkConfirmed(confirmation.WrittenAt.Value);
        db.OrganizationalUnitMembers.RemoveRange(memberships);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
