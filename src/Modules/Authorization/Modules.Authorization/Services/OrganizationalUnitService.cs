using System.Net;
using FSH.Framework.Core.Context;
using FSH.Framework.Core.Exceptions;
using FSH.Framework.Eventing.Outbox;
using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Contracts.Events;
using FSH.Modules.Authorization.Contracts.v1.OrganizationalUnits;
using FSH.Modules.Authorization.Data;
using FSH.Modules.Authorization.Domain;
using FSH.Modules.Identity.Contracts.Services;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;

namespace FSH.Modules.Authorization.Services;

public sealed class OrganizationalUnitService(
    AuthorizationDbContext db,
    ICurrentUser currentUser,
    IOrganizationMembershipReader membershipReader,
    IOrganizationAdminReader administrators,
    IOrganizationAdminMfaReader mfaReader,
    OrganizationalUnitHierarchy hierarchy,
    IRelationshipWriter relationshipWriter,
    EfCoreOutboxStore<AuthorizationDbContext> outbox,
    TimeProvider timeProvider)
{
    public async ValueTask<OrganizationalUnitResponse> CreateAsync(
        CreateOrganizationalUnitCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        OrganizationId organizationId = await RequireAdministratorAsync(cancellationToken).ConfigureAwait(false);
        OrganizationalUnitId? parentId = command.ParentId is Guid id ? new OrganizationalUnitId(id) : null;
        await hierarchy.EnsureValidParentAsync(organizationId, null, parentId, cancellationToken).ConfigureAwait(false);

        Guid operationId = Guid.CreateVersion7();
        var unit = OrganizationalUnit.Create(
            OrganizationalUnitId.New(), organizationId, command.Name, command.Type, parentId, timeProvider.GetUtcNow());
        RelationshipSynchronization sync = RelationshipSynchronization.Pending(operationId, organizationId);
        List<RelationshipMutation> mutations =
        [
            RelationshipMutation.Touch(
                AuthorizationObjects.For(unit.Id), AuthorizationRelation.Organization,
                new AuthorizationSubject(AuthorizationObjects.For(organizationId))),
        ];
        if (parentId is OrganizationalUnitId parent)
        {
            mutations.Add(RelationshipMutation.Touch(
                AuthorizationObjects.For(parent), AuthorizationRelation.ChildUnit,
                AuthorizationSubjects.For(unit.Id)));
        }

        db.OrganizationalUnits.Add(unit);
        await PersistAsync(sync, mutations, cancellationToken).ConfigureAwait(false);
        RelationshipConfirmation confirmation = await ConfirmAsync(sync, mutations, cancellationToken).ConfigureAwait(false);
        return Response(unit, confirmation.WrittenAt.Value);
    }

    public async ValueTask<OrganizationalUnitResponse> ChangeParentAsync(
        ChangeOrganizationalUnitParentCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        OrganizationId organizationId = await RequireAdministratorAsync(cancellationToken).ConfigureAwait(false);
        OrganizationalUnit unit = await RequireUnitAsync(new OrganizationalUnitId(command.UnitId), organizationId, cancellationToken).ConfigureAwait(false);
        OrganizationalUnitId? parentId = command.ParentId is Guid id ? new OrganizationalUnitId(id) : null;
        if (unit.ParentId == parentId) return Response(unit, await LatestTokenAsync(organizationId, cancellationToken).ConfigureAwait(false));
        await hierarchy.EnsureValidParentAsync(organizationId, unit.Id, parentId, cancellationToken).ConfigureAwait(false);

        Guid operationId = Guid.CreateVersion7();
        RelationshipSynchronization sync = RelationshipSynchronization.Pending(operationId, organizationId);
        List<RelationshipMutation> mutations = [];
        if (unit.ParentId is OrganizationalUnitId previousParent)
        {
            mutations.Add(RelationshipMutation.Delete(
                AuthorizationObjects.For(previousParent), AuthorizationRelation.ChildUnit, AuthorizationSubjects.For(unit.Id)));
        }
        if (parentId is OrganizationalUnitId newParent)
        {
            mutations.Add(RelationshipMutation.Touch(
                AuthorizationObjects.For(newParent), AuthorizationRelation.ChildUnit, AuthorizationSubjects.For(unit.Id)));
        }

        unit.ChangeParent(parentId);
        await PersistAsync(sync, mutations, cancellationToken).ConfigureAwait(false);
        RelationshipConfirmation confirmation = await ConfirmAsync(sync, mutations, cancellationToken).ConfigureAwait(false);
        return Response(unit, confirmation.WrittenAt.Value);
    }

    public async ValueTask<OrganizationalUnitResponse> AddMemberAsync(
        AddOrganizationalUnitMemberCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        OrganizationId organizationId = await RequireAdministratorAsync(cancellationToken).ConfigureAwait(false);
        OrganizationalUnit unit = await RequireUnitAsync(new OrganizationalUnitId(command.UnitId), organizationId, cancellationToken).ConfigureAwait(false);
        var userId = new UserId(command.UserId);
        if (!await membershipReader.IsActiveMemberAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException("organization member not found");
        }
        if (await db.OrganizationalUnitMembers.AnyAsync(
                x => x.OrganizationId == organizationId && x.UnitId == unit.Id && x.UserId == userId, cancellationToken).ConfigureAwait(false))
        {
            return Response(unit, await LatestTokenAsync(organizationId, cancellationToken).ConfigureAwait(false));
        }

        Guid operationId = Guid.CreateVersion7();
        var member = new OrganizationalUnitMember(unit.Id, organizationId, userId, timeProvider.GetUtcNow());
        RelationshipSynchronization sync = RelationshipSynchronization.Pending(operationId, organizationId);
        RelationshipMutation[] mutations =
        [
            RelationshipMutation.Touch(
                AuthorizationObjects.For(unit.Id), AuthorizationRelation.DirectMember, AuthorizationSubjects.For(userId)),
        ];
        db.OrganizationalUnitMembers.Add(member);
        await PersistAsync(sync, mutations, cancellationToken).ConfigureAwait(false);
        RelationshipConfirmation confirmation = await ConfirmAsync(sync, mutations, cancellationToken).ConfigureAwait(false);
        return Response(unit, confirmation.WrittenAt.Value);
    }

    public async ValueTask<OrganizationalUnitResponse> RemoveMemberAsync(
        RemoveOrganizationalUnitMemberCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        OrganizationId organizationId = await RequireAdministratorAsync(cancellationToken).ConfigureAwait(false);
        OrganizationalUnit unit = await RequireUnitAsync(new OrganizationalUnitId(command.UnitId), organizationId, cancellationToken).ConfigureAwait(false);
        var userId = new UserId(command.UserId);
        OrganizationalUnitMember member = await db.OrganizationalUnitMembers.SingleOrDefaultAsync(
                x => x.OrganizationId == organizationId && x.UnitId == unit.Id && x.UserId == userId, cancellationToken)
            .ConfigureAwait(false) ?? throw new NotFoundException("organizational unit member not found");

        Guid operationId = Guid.CreateVersion7();
        RelationshipSynchronization sync = RelationshipSynchronization.Pending(operationId, organizationId);
        RelationshipMutation[] mutations =
        [
            RelationshipMutation.Delete(
                AuthorizationObjects.For(unit.Id), AuthorizationRelation.DirectMember, AuthorizationSubjects.For(userId)),
        ];
        db.OrganizationalUnitMembers.Remove(member);
        await PersistAsync(sync, mutations, cancellationToken).ConfigureAwait(false);
        RelationshipConfirmation confirmation = await ConfirmAsync(sync, mutations, cancellationToken).ConfigureAwait(false);
        return Response(unit, confirmation.WrittenAt.Value);
    }

    private async ValueTask<OrganizationId> RequireAdministratorAsync(CancellationToken cancellationToken)
    {
        string? tenant = currentUser.GetTenant();
        if (string.IsNullOrWhiteSpace(tenant)) throw new NotFoundException("organization not found");
        var organizationId = new OrganizationId(tenant);
        var userId = new UserId(currentUser.GetUserId().ToString("D"));
        if (!await membershipReader.IsActiveMemberAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException("organization member not found");
        }
        IReadOnlyList<UserId> administratorIds = await administrators.GetAdministratorIdsAsync(cancellationToken).ConfigureAwait(false);
        if (!administratorIds.Contains(userId)) throw new ForbiddenException("organization administrator access is required");
        if (!await mfaReader.HasCompletedEnrollmentAsync(userId, cancellationToken).ConfigureAwait(false)
            || currentUser.GetUserClaims()?.Any(x => x.Type == "amr" && x.Value == "mfa") is not true)
        {
            throw new ForbiddenException("Multi-factor authentication is required for organizational unit administration.");
        }

        return organizationId;
    }

    private async ValueTask<OrganizationalUnit> RequireUnitAsync(
        OrganizationalUnitId unitId,
        OrganizationId organizationId,
        CancellationToken cancellationToken) =>
        await db.OrganizationalUnits.SingleOrDefaultAsync(
            x => x.Id == unitId && x.OrganizationId == organizationId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException("organizational unit not found");

    private async ValueTask PersistAsync(
        RelationshipSynchronization sync,
        IReadOnlyCollection<RelationshipMutation> mutations,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        db.RelationshipSyncs.Add(sync);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await outbox.AddAsync(Event(sync.OperationId, sync.OrganizationId, mutations), cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<RelationshipConfirmation> ConfirmAsync(
        RelationshipSynchronization sync,
        IReadOnlyCollection<RelationshipMutation> mutations,
        CancellationToken cancellationToken)
    {
        try
        {
            RelationshipConfirmation confirmation = await relationshipWriter.WriteAsync(
                sync.OperationId, mutations, cancellationToken).ConfigureAwait(false);
            sync.MarkConfirmed(confirmation.WrittenAt.Value);
            OutboxMessage? message = await db.OutboxMessages.SingleOrDefaultAsync(
                x => x.Id == sync.OperationId, cancellationToken).ConfigureAwait(false);
            if (message is not null) message.ProcessedOnUtc = confirmation.ConfirmedAt.UtcDateTime;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return confirmation;
        }
        catch (RpcException exception)
        {
            sync.MarkFailed(exception.Status.Detail);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            throw new CustomException(
                "The organizational unit change is pending until authorization synchronization is confirmed.",
                exception, HttpStatusCode.ServiceUnavailable);
        }
    }

    private async ValueTask<string> LatestTokenAsync(OrganizationId organizationId, CancellationToken cancellationToken)
    {
        string? token = await db.RelationshipSyncs.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.Status == RelationshipSynchronizationStatus.Confirmed)
            .OrderByDescending(x => x.ConfirmedAt).Select(x => x.ZedToken)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return token ?? string.Empty;
    }

    private AuthorizationRelationshipsChangedIntegrationEvent Event(
        Guid operationId,
        OrganizationId organizationId,
        IReadOnlyCollection<RelationshipMutation> mutations) =>
        new(operationId, timeProvider.GetUtcNow().UtcDateTime, organizationId.Value,
            operationId.ToString("D"), "Authorization", mutations);

    private static OrganizationalUnitResponse Response(OrganizationalUnit unit, string token) =>
        new(unit.Id.Value, unit.OrganizationId.Value, unit.Name, unit.Type, unit.ParentId?.Value, unit.CreatedAt, token);
}
