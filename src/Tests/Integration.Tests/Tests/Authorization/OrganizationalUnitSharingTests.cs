using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Contracts.v1.Sharing;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;

namespace Integration.Tests.Tests.Authorization;

[Collection(FshCollectionDefinition.Name)]
public sealed class OrganizationalUnitSharingTests
{
    private const string BasePath = "/api/v1/authorization";
    private readonly FshWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    public OrganizationalUnitSharingTests(FshWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    [Fact]
    public async Task NestedUnitsAndTypedCostCenters_ReceiveParentGrants_AndExplainUnitDerivedAccess()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        RootResult root = await GetRootAsync(admin);
        TestUser parentMember = await RegisterUserAsync(admin, "parent-member");
        TestUser childMember = await RegisterUserAsync(admin, "child-member");
        TestUser outsider = await RegisterUserAsync(admin, "unit-outsider");
        UnitResult parent = await CreateUnitAsync(admin, "Engineering", "OrganizationalUnit", null);
        UnitResult costCenter = await CreateUnitAsync(admin, "Engineering CC", "CostCenter", parent.Id);
        await PutMemberAsync(admin, parent.Id, parentMember.Id);
        UnitResult membership = await PutMemberAsync(admin, costCenter.Id, childMember.Id);

        GrantResult parentGrant = await GrantAsync(admin, root.Id, "OrganizationalUnit", parent.Id, "Viewer");
        parent.Type.ShouldBe("OrganizationalUnit");
        costCenter.Type.ShouldBe("CostCenter");
        GrantResult costCenterGrant = await GrantAsync(admin, root.Id, "OrganizationalUnit", costCenter.Id, "Editor");

        using HttpResponseMessage managerDenied = await admin.PostAsJsonAsync(
            $"{BasePath}/resources/Folder/{root.Id}/grants",
            new { subjectType = "OrganizationalUnit", subjectId = parent.Id, relation = "Manager", confirmOrganizationWide = false });
        managerDenied.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        EffectiveAccessResult parentAccess = await GetEffectiveAccessAsync(admin, root.Id, parentMember.Id, parentGrant.AuthorizationToken);
        parentAccess.Access.ShouldBe(EffectiveAccessLevel.Viewer);
        parentAccess.Sources.ShouldContain(x => x.GrantId == parentGrant.Id && x.Source == "OrganizationalUnit");

        EffectiveAccessResult childAccess = await GetEffectiveAccessAsync(admin, root.Id, childMember.Id, costCenterGrant.AuthorizationToken);
        childAccess.Access.ShouldBe(EffectiveAccessLevel.Editor);
        childAccess.Sources.ShouldContain(x => x.GrantId == parentGrant.Id && x.Source == "OrganizationalUnit" && x.SubjectId == parent.Id.ToString());
        childAccess.Sources.ShouldContain(x => x.GrantId == costCenterGrant.Id && x.Source == "OrganizationalUnit" && x.SubjectId == costCenter.Id.ToString());

        EffectiveAccessResult outsiderAccess = await GetEffectiveAccessAsync(admin, root.Id, outsider.Id, membership.AuthorizationToken);
        outsiderAccess.Access.ShouldBe(EffectiveAccessLevel.None);
        outsiderAccess.Sources.ShouldBeEmpty();

        using var scope = _factory.Services.CreateScope();
        await AuthorizationTestData.UseRootTenantAsync(scope);
        var relationships = scope.ServiceProvider.GetRequiredService<IRelationshipReader>();
        AuthorizationRelationshipPage childUnit = await relationships.ReadAsync(new RelationshipQuery(
            AuthorizationObjectType.OrganizationalUnit,
            parent.Id.ToString(),
            AuthorizationRelation.ChildUnit,
            new AuthorizationSubject(AuthorizationObjects.For(new OrganizationalUnitId(costCenter.Id))),
            Consistency: AuthorizationConsistency.AtLeastAsFresh(new AuthorizationToken(membership.AuthorizationToken))));
        childUnit.Relationships.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ChildMembershipChangesAndGrantRevocation_ImmediatelyChangeEffectiveAccess()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        RootResult root = await GetRootAsync(admin);
        TestUser member = await RegisterUserAsync(admin, "changing-member");
        UnitResult parent = await CreateUnitAsync(admin, "Sales", "OrganizationalUnit", null);
        UnitResult child = await CreateUnitAsync(admin, "Sales CC", "CostCenter", parent.Id);
        GrantResult grant = await GrantAsync(admin, root.Id, "OrganizationalUnit", parent.Id, "Viewer");

        EffectiveAccessResult beforeMembership = await GetEffectiveAccessAsync(admin, root.Id, member.Id, grant.AuthorizationToken);
        beforeMembership.Access.ShouldBe(EffectiveAccessLevel.None);

        UnitResult added = await PutMemberAsync(admin, child.Id, member.Id);
        EffectiveAccessResult afterAdd = await GetEffectiveAccessAsync(admin, root.Id, member.Id, added.AuthorizationToken);
        afterAdd.Access.ShouldBe(EffectiveAccessLevel.Viewer);
        UnitResult otherParent = await CreateUnitAsync(admin, "Other Sales", "OrganizationalUnit", null);
        using HttpResponseMessage moved = await admin.PutAsJsonAsync($"{BasePath}/units/{child.Id}/parent", new { parentId = otherParent.Id });
        moved.StatusCode.ShouldBe(HttpStatusCode.OK);
        UnitResult movedUnit = await moved.DeserializeAsync<UnitResult>();
        EffectiveAccessResult afterMove = await GetEffectiveAccessAsync(admin, root.Id, member.Id, movedUnit.AuthorizationToken);
        afterMove.Access.ShouldBe(EffectiveAccessLevel.None);

        using HttpResponseMessage restored = await admin.PutAsJsonAsync($"{BasePath}/units/{child.Id}/parent", new { parentId = parent.Id });
        restored.StatusCode.ShouldBe(HttpStatusCode.OK);
        UnitResult restoredUnit = await restored.DeserializeAsync<UnitResult>();
        EffectiveAccessResult afterParentRestore = await GetEffectiveAccessAsync(admin, root.Id, member.Id, restoredUnit.AuthorizationToken);
        afterParentRestore.Access.ShouldBe(EffectiveAccessLevel.Viewer);

        UnitResult removed = await DeleteMemberAsync(admin, child.Id, member.Id);
        EffectiveAccessResult afterRemove = await GetEffectiveAccessAsync(admin, root.Id, member.Id, removed.AuthorizationToken);
        afterRemove.Access.ShouldBe(EffectiveAccessLevel.None);

        UnitResult readded = await PutMemberAsync(admin, child.Id, member.Id);
        EffectiveAccessResult afterReadd = await GetEffectiveAccessAsync(admin, root.Id, member.Id, readded.AuthorizationToken);
        afterReadd.Access.ShouldBe(EffectiveAccessLevel.Viewer);

        using HttpResponseMessage revokeResponse = await admin.DeleteAsync($"{BasePath}/grants/{grant.Id}");
        revokeResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        GrantResult revocation = await revokeResponse.DeserializeAsync<GrantResult>();
        EffectiveAccessResult afterRevoke = await GetEffectiveAccessAsync(admin, root.Id, member.Id, revocation.AuthorizationToken);
        afterRevoke.Access.ShouldBe(EffectiveAccessLevel.None);
        afterRevoke.Sources.ShouldBeEmpty();
    }

    [Fact]
    public async Task UnitHierarchy_RejectsCyclesAndCrossOrganizationRelationships()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        RootResult root = await GetRootAsync(admin);
        UnitResult first = await CreateUnitAsync(admin, "First", "OrganizationalUnit", null);
        UnitResult second = await CreateUnitAsync(admin, "Second", "OrganizationalUnit", first.Id);

        using HttpResponseMessage cycle = await admin.PutAsJsonAsync($"{BasePath}/units/{first.Id}/parent", new { parentId = second.Id });
        cycle.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using HttpResponseMessage self = await admin.PutAsJsonAsync($"{BasePath}/units/{first.Id}/parent", new { parentId = first.Id });
        self.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        string tenantId = $"units-{Guid.NewGuid():N}"[..29];
        using var otherAdmin = await ProvisionTenantClientAsync(admin, tenantId);
        UnitResult otherUnit = await CreateUnitAsync(otherAdmin, "Other", "OrganizationalUnit", null);

        using HttpResponseMessage foreignParent = await admin.PostAsJsonAsync($"{BasePath}/units", new
        {
            name = "Invalid child",
            type = "OrganizationalUnit",
            parentId = otherUnit.Id,
        });
        foreignParent.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using HttpResponseMessage foreignGrant = await admin.PostAsJsonAsync(
            $"{BasePath}/resources/Folder/{root.Id}/grants",
            new { subjectType = "OrganizationalUnit", subjectId = otherUnit.Id, relation = "Viewer", confirmOrganizationWide = false });
        foreignGrant.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using HttpResponseMessage foreignMutation = await otherAdmin.PutAsJsonAsync(
            $"{BasePath}/units/{first.Id}/parent", new { parentId = otherUnit.Id });
        foreignMutation.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task OrdinaryMember_CannotManageOrganizationalUnits()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        TestUser member = await RegisterUserAsync(admin, "unit-basic");
        using var client = await _auth.CreateAuthenticatedClientAsync(member.Email, TestConstants.DefaultPassword);

        using HttpResponseMessage response = await client.PostAsJsonAsync($"{BasePath}/units", new
        {
            name = "Unauthorized",
            type = "OrganizationalUnit",
            parentId = (Guid?)null,
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<RootResult> GetRootAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync($"{BasePath}/organization/root");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.DeserializeAsync<RootResult>();
    }

    private static async Task<UnitResult> CreateUnitAsync(HttpClient client, string name, string type, Guid? parentId)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync($"{BasePath}/units", new { name, type, parentId });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await response.DeserializeAsync<UnitResult>();
    }

    private static async Task<UnitResult> PutMemberAsync(HttpClient client, Guid unitId, string userId)
    {
        using HttpResponseMessage response = await client.PutAsync($"{BasePath}/units/{unitId}/members/{userId}", null);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.DeserializeAsync<UnitResult>();
    }

    private static async Task<UnitResult> DeleteMemberAsync(HttpClient client, Guid unitId, string userId)
    {
        using HttpResponseMessage response = await client.DeleteAsync($"{BasePath}/units/{unitId}/members/{userId}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.DeserializeAsync<UnitResult>();
    }

    private static async Task<GrantResult> GrantAsync(
        HttpClient client, Guid resourceId, string subjectType, Guid subjectId, string relation)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            $"{BasePath}/resources/Folder/{resourceId}/grants",
            new { subjectType, subjectId, relation, confirmOrganizationWide = false });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.DeserializeAsync<GrantResult>();
    }

    private static async Task<EffectiveAccessResult> GetEffectiveAccessAsync(
        HttpClient client, Guid resourceId, string subjectId, string authorizationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{BasePath}/resources/Folder/{resourceId}/effective-access?subjectId={Uri.EscapeDataString(subjectId)}");
        request.Headers.Add("X-Authz-Token", authorizationToken);
        using HttpResponseMessage response = await client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.DeserializeAsync<EffectiveAccessResult>();
    }

    private static async Task<TestUser> RegisterUserAsync(HttpClient admin, string prefix)
    {
        string email = $"{prefix}-{Guid.NewGuid():N}@root.com";
        using HttpResponseMessage response = await admin.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/register", new
        {
            firstName = prefix,
            lastName = "Member",
            email,
            userName = email,
            password = TestConstants.DefaultPassword,
            confirmPassword = TestConstants.DefaultPassword,
            phoneNumber = (string?)null,
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        RegistrationResult registration = await response.DeserializeAsync<RegistrationResult>();
        return new TestUser(registration.UserId, email);
    }

    private async Task<HttpClient> ProvisionTenantClientAsync(HttpClient rootClient, string tenantId)
    {
        string adminEmail = $"{tenantId}-admin@tenant.com";
        using HttpResponseMessage response = await rootClient.PostAsJsonAsync(TestConstants.TenantsBasePath, new
        {
            id = tenantId,
            name = $"Tenant {tenantId}",
            connectionString = (string?)null,
            adminEmail,
            adminPassword = TestConstants.DefaultPassword,
            issuer = $"{tenantId}.issuer",
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        await WaitForProvisioningAsync(rootClient, tenantId);
        for (int attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                return await _auth.CreateAuthenticatedClientAsync(adminEmail, TestConstants.DefaultPassword, tenantId);
            }
            catch (HttpRequestException) when (attempt < 29)
            {
                await Task.Delay(1000);
            }
        }

        return await _auth.CreateAuthenticatedClientAsync(adminEmail, TestConstants.DefaultPassword, tenantId);
    }

    private static async Task WaitForProvisioningAsync(HttpClient client, string tenantId)
    {
        for (int attempt = 0; attempt < 60; attempt++)
        {
            using HttpResponseMessage response = await client.GetAsync($"{TestConstants.TenantsBasePath}/{tenantId}/provisioning");
            string content = await response.Content.ReadAsStringAsync();
            if (response.IsSuccessStatusCode && content.Contains("Completed", StringComparison.OrdinalIgnoreCase)) return;
            if (content.Contains("Failed", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Tenant provisioning failed: {content}");
            await Task.Delay(1000);
        }

        throw new TimeoutException($"Tenant {tenantId} provisioning did not complete.");
    }

    private sealed record RootResult(Guid Id, string AuthorizationToken);
    private sealed record RegistrationResult(string UserId);
    private sealed record TestUser(string Id, string Email);
    private sealed record UnitResult(Guid Id, string Type, Guid? ParentId, string AuthorizationToken);
    private sealed record GrantResult(Guid Id, ResourceGrantStatus Status, string AuthorizationToken);
    private sealed record EffectiveAccessResult(EffectiveAccessLevel Access, IReadOnlyList<EffectiveAccessSourceResult> Sources);
    private sealed record EffectiveAccessSourceResult(Guid? GrantId, string Source, string SubjectId);
}
