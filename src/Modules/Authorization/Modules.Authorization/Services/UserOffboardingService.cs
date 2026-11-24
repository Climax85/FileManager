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
        CancellationToken cancellationToken = default)
    {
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
        if (mutations.Count == 0) return;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        RelationshipConfirmation confirmation = await relationshipWriter.WriteAsync(
            Guid.CreateVersion7(), mutations, cancellationToken).ConfigureAwait(false);
        foreach (ResourceGrant grant in grants)
        {
            grant.MarkRevoked(confirmation.WrittenAt.Value, now);
        }
        db.OrganizationalUnitMembers.RemoveRange(memberships);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
