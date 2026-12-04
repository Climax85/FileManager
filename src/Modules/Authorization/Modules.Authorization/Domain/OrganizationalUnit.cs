using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Contracts.v1.OrganizationalUnits;

namespace FSH.Modules.Authorization.Domain;

public sealed class OrganizationalUnit
{
    private OrganizationalUnit() { }

    private OrganizationalUnit(
        OrganizationalUnitId id,
        OrganizationId organizationId,
        string name,
        OrganizationalUnitType type,
        OrganizationalUnitId? parentId,
        DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        string normalizedName = name.Trim();
        if (normalizedName.Length > 256) throw new ArgumentException("Organizational unit names are limited to 256 characters.", nameof(name));
        if (type is not (OrganizationalUnitType.OrganizationalUnit or OrganizationalUnitType.CostCenter))
        {
            throw new ArgumentException("A unit or cost-center type is required.", nameof(type));
        }
        if (parentId == id) throw new ArgumentException("An organizational unit cannot be its own parent.", nameof(parentId));

        Id = id;
        OrganizationId = organizationId;
        Name = normalizedName;
        Type = type;
        ParentId = parentId;
        CreatedAt = createdAt;
    }

    public OrganizationalUnitId Id { get; private set; }
    public OrganizationId OrganizationId { get; private set; }
    public string Name { get; private set; } = default!;
    public OrganizationalUnitType Type { get; private set; }
    public OrganizationalUnitId? ParentId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static OrganizationalUnit Create(
        OrganizationalUnitId id,
        OrganizationId organizationId,
        string name,
        OrganizationalUnitType type,
        OrganizationalUnitId? parentId,
        DateTimeOffset createdAt) =>
        new(id, organizationId, name, type, parentId, createdAt);

    public void ChangeParent(OrganizationalUnitId? parentId)
    {
        if (parentId == Id) throw new InvalidOperationException("An organizational unit cannot be its own parent.");
        ParentId = parentId;
    }
}

public sealed class OrganizationalUnitMember
{
    private OrganizationalUnitMember() { }

    public OrganizationalUnitMember(
        OrganizationalUnitId unitId,
        OrganizationId organizationId,
        UserId userId,
        DateTimeOffset createdAt)
    {
        UnitId = unitId;
        OrganizationId = organizationId;
        UserId = userId;
        CreatedAt = createdAt;
    }

    public OrganizationalUnitId UnitId { get; private set; }
    public OrganizationId OrganizationId { get; private set; }
    public UserId UserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
