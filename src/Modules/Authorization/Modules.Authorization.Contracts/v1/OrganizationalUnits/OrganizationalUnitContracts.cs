using Mediator;

namespace FSH.Modules.Authorization.Contracts.v1.OrganizationalUnits;

public enum OrganizationalUnitType
{
    None = 0,
    OrganizationalUnit = 1,
    CostCenter = 2,
}

public sealed record CreateOrganizationalUnitRequest(
    string Name,
    OrganizationalUnitType Type,
    Guid? ParentId);

public sealed record CreateOrganizationalUnitCommand(
    string Name,
    OrganizationalUnitType Type,
    Guid? ParentId) : ICommand<OrganizationalUnitResponse>;

public sealed record ChangeOrganizationalUnitParentRequest(Guid? ParentId);

public sealed record ChangeOrganizationalUnitParentCommand(
    Guid UnitId,
    Guid? ParentId) : ICommand<OrganizationalUnitResponse>;

public sealed record AddOrganizationalUnitMemberCommand(
    Guid UnitId,
    string UserId) : ICommand<OrganizationalUnitResponse>;

public sealed record RemoveOrganizationalUnitMemberCommand(
    Guid UnitId,
    string UserId) : ICommand<OrganizationalUnitResponse>;

public sealed record OrganizationalUnitResponse(
    Guid Id,
    string OrganizationId,
    string Name,
    OrganizationalUnitType Type,
    Guid? ParentId,
    DateTimeOffset CreatedAt,
    string AuthorizationToken);
