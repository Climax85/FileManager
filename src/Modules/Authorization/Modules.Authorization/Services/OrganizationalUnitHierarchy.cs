using System.Net;
using FSH.Framework.Core.Exceptions;
using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Data;
using FSH.Modules.Authorization.Domain;
using Microsoft.EntityFrameworkCore;

namespace FSH.Modules.Authorization.Services;

public sealed class OrganizationalUnitHierarchy(AuthorizationDbContext db)
{
    public async ValueTask EnsureValidParentAsync(
        OrganizationId organizationId,
        OrganizationalUnitId? unitId,
        OrganizationalUnitId? parentId,
        CancellationToken cancellationToken = default)
    {
        if (parentId is not OrganizationalUnitId requiredParentId) return;
        OrganizationalUnit parent = await db.OrganizationalUnits.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == requiredParentId && x.OrganizationId == organizationId, cancellationToken)
            .ConfigureAwait(false) ?? throw new NotFoundException("organizational unit parent not found");
        if (unitId is null) return;
        if (parent.Id == unitId.Value) throw InvalidHierarchy("An organizational unit cannot be its own parent.");

        var visited = new HashSet<OrganizationalUnitId>();
        OrganizationalUnit current = parent;
        while (true)
        {
            if (current.Id == unitId.Value)
            {
                throw InvalidHierarchy("An organizational unit cannot be moved below itself or one of its descendants.");
            }
            if (!visited.Add(current.Id)) throw InvalidHierarchy("The organizational unit hierarchy contains a cycle.");
            if (current.ParentId is not OrganizationalUnitId ancestorId) break;
            current = await db.OrganizationalUnits.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == ancestorId && x.OrganizationId == organizationId, cancellationToken)
                .ConfigureAwait(false) ?? throw new NotFoundException("organizational unit parent not found");
        }
    }

    public async ValueTask<IReadOnlyList<string>> GetUnitIdsForMemberAsync(
        OrganizationId organizationId,
        UserId userId,
        CancellationToken cancellationToken = default)
    {
        List<OrganizationalUnitMember> memberships = await db.OrganizationalUnitMembers.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.UserId == userId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (memberships.Count == 0) return [];

        List<OrganizationalUnit> units = await db.OrganizationalUnits.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<Guid, Guid?> parents = units.ToDictionary(x => x.Id.Value, x => x.ParentId?.Value);
        var included = new HashSet<Guid>();
        foreach (OrganizationalUnitMember membership in memberships)
        {
            Guid? current = membership.UnitId.Value;
            while (current is Guid id && included.Add(id))
            {
                current = parents.GetValueOrDefault(id);
            }
        }

        return [.. included.Select(x => x.ToString("D"))];
    }

    private static CustomException InvalidHierarchy(string message) =>
        new(message, [], HttpStatusCode.BadRequest);
}
