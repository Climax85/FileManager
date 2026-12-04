using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Contracts.v1.OrganizationalUnits;
using FSH.Modules.Authorization.Domain;
using Shouldly;
using Xunit;

namespace Authorization.Tests;

public sealed class OrganizationalUnitTests
{
    [Fact]
    public void CostCenter_IsATypedOrganizationalUnit_WithTheSameAuthorizationIdentity()
    {
        OrganizationalUnitId id = OrganizationalUnitId.New();
        OrganizationalUnit unit = OrganizationalUnit.Create(
            id, new OrganizationId("root"), "Operations", OrganizationalUnitType.CostCenter, null, DateTimeOffset.UtcNow);

        unit.Type.ShouldBe(OrganizationalUnitType.CostCenter);
        AuthorizationObjects.For(unit.Id).Type.ShouldBe(AuthorizationObjectType.OrganizationalUnit);
        AuthorizationObjects.For(unit.Id).Definition.ShouldBe("organizational_unit");
    }

    [Fact]
    public void UnitGrant_UsesUnitRelationsForProjectionAndRevocation()
    {
        var unitId = OrganizationalUnitId.New();
        ResourceGrant grant = ResourceGrant.CreatePending(
            Guid.CreateVersion7(), Guid.CreateVersion7(), new OrganizationId("root"),
            AuthorizationObjects.For(FolderId.New()), AuthorizationSubjects.For(unitId),
            AuthorizationRelation.Editor, DateTimeOffset.UtcNow);

        RelationshipMutation projection = grant.GrantMutation();
        RelationshipMutation revocation = grant.RevocationMutation();

        projection.Relation.ShouldBe(AuthorizationRelation.EditorUnit);
        projection.Subject.Object.Type.ShouldBe(AuthorizationObjectType.OrganizationalUnit);
        projection.Subject.Object.ObjectId.ShouldBe(unitId.ToString());
        revocation.Relation.ShouldBe(AuthorizationRelation.EditorUnit);
        revocation.Operation.ShouldBe(RelationshipOperation.Delete);
    }

    [Fact]
    public void UnitCannotBeItsOwnParent()
    {
        OrganizationalUnitId id = OrganizationalUnitId.New();
        OrganizationalUnit unit = OrganizationalUnit.Create(
            id, new OrganizationId("root"), "Engineering", OrganizationalUnitType.OrganizationalUnit, null, DateTimeOffset.UtcNow);

        Should.Throw<InvalidOperationException>(() => unit.ChangeParent(id));
    }
}
