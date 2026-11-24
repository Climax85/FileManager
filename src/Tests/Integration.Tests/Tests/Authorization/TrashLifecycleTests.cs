using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using FSH.Framework.Shared.Multitenancy;
using FSH.Modules.Auditing.Contracts;
using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Contracts.v1.Trash;
using FSH.Modules.Authorization.Data;
using FSH.Modules.Files.Contracts.v1.DTOs;
using FSH.Modules.Files.Data;
using FSH.Modules.Identity.Domain;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Integration.Tests.Tests.Auditing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Integration.Tests.Tests.Authorization;

[Collection(FshCollectionDefinition.Name)]
public sealed class TrashLifecycleTests
{
    private const string DefaultPassword = "Test@1234!";
    private readonly FshWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    public TrashLifecycleTests(FshWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    [Fact]
    public async Task ManagerTrashLifecycle_PreservesGrants_AndRequiresMfaForExplicitExpiredPurge()
    {
        OrganizationContext organization = await CreateOrganizationAsync();
        using var admin = await CreateOrganizationAdminClientAsync(organization);
        FolderResult root = await GetRootAsync(admin);
        FolderResult folder = await CreateFolderAsync(admin, root.Id, "Recoverable", root.AuthorizationToken);
        RegisterUserResponse manager = await RegisterUserAsync(admin, "trash-manager");
        RegisterUserResponse editor = await RegisterUserAsync(admin, "trash-editor");
        RegisterUserResponse viewer = await RegisterUserAsync(admin, "trash-viewer");
        await GrantAsync(organization.TenantId, manager.UserId, folder.Id, AuthorizationRelation.Manager);
        await GrantAsync(organization.TenantId, editor.UserId, folder.Id, AuthorizationRelation.Editor);
        await GrantAsync(organization.TenantId, viewer.UserId, folder.Id, AuthorizationRelation.Viewer);
        using var managerClient = await _auth.CreateAuthenticatedClientAsync(manager.Email, DefaultPassword, organization.TenantId);
        using var editorClient = await _auth.CreateAuthenticatedClientAsync(editor.Email, DefaultPassword, organization.TenantId);
        using var viewerClient = await _auth.CreateAuthenticatedClientAsync(viewer.Email, DefaultPassword, organization.TenantId);

        (await editorClient.DeleteAsync($"/api/v1/authorization/folders/{folder.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await viewerClient.DeleteAsync($"/api/v1/authorization/folders/{folder.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        Guid fileId = await UploadFinalizeAsync(managerClient, folder.Id, "recoverable.txt");
        (await editorClient.DeleteAsync($"/api/v1/files/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewerClient.DeleteAsync($"/api/v1/files/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await managerClient.DeleteAsync($"/api/v1/files/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await managerClient.DeleteAsync($"/api/v1/authorization/folders/{folder.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await managerClient.GetAsync("/api/v1/files/mine")).StatusCode.ShouldBe(HttpStatusCode.OK);
        FileAssetDto[] visibleFiles = await (await managerClient.GetAsync("/api/v1/files/mine")).DeserializeAsync<FileAssetDto[]>();
        visibleFiles.ShouldNotContain(file => file.Id == fileId);
        FolderResult[] visibleFolders = await ListChildrenAsync(admin, root.Id, root.AuthorizationToken);
        visibleFolders.ShouldNotContain(child => child.Id == folder.Id);

        (await editorClient.PostAsync($"/api/v1/authorization/folders/{folder.Id}/restore", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await viewerClient.PostAsync($"/api/v1/authorization/folders/{folder.Id}/restore", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await managerClient.PostAsync($"/api/v1/authorization/folders/{folder.Id}/restore", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.GetAsync($"/api/v1/authorization/folders/{folder.Id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await viewerClient.GetAsync($"/api/v1/files/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await HasGrantAsync(organization.TenantId, manager.UserId, folder.Id)).ShouldBeTrue();

        (await managerClient.DeleteAsync($"/api/v1/files/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await managerClient.DeleteAsync($"/api/v1/authorization/folders/{folder.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        TrashPageResponse trash = await (await admin.GetAsync("/api/v1/authorization/trash")).DeserializeAsync<TrashPageResponse>();
        trash.Items.ShouldContain(item => item.ResourceType == "File" && item.Id == fileId);
        trash.Items.ShouldContain(item => item.ResourceType == "Folder" && item.Id == folder.Id);

        TrashRetentionResponse defaultRetention = await (await admin.GetAsync("/api/v1/authorization/organization/trash-retention"))
            .DeserializeAsync<TrashRetentionResponse>();
        defaultRetention.RetentionDays.ShouldBe(30);
        (await managerClient.PutAsJsonAsync("/api/v1/authorization/organization/trash-retention", new { retentionDays = 1 }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.PutAsJsonAsync("/api/v1/authorization/organization/trash-retention", new { retentionDays = 1 }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var mfaAdmin = await EnableMfaAndCreateClientAsync(organization.AdminEmail, organization.TenantId);
        (await mfaAdmin.PutAsJsonAsync("/api/v1/authorization/organization/trash-retention", new { retentionDays = 1 }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        using var otherOrganizationAdmin = await _auth.CreateRootAdminClientAsync();
        TrashRetentionResponse otherOrganizationRetention = await (await otherOrganizationAdmin.GetAsync("/api/v1/authorization/organization/trash-retention"))
            .DeserializeAsync<TrashRetentionResponse>();
        otherOrganizationRetention.RetentionDays.ShouldBe(30);

        // Shortening retention changes only configuration; existing trash remains until an explicit purge.
        trash = await (await admin.GetAsync("/api/v1/authorization/trash")).DeserializeAsync<TrashPageResponse>();
        trash.Items.ShouldContain(item => item.Id == folder.Id);
        trash.Items.ShouldContain(item => item.Id == fileId);
        PurgeExpiredTrashResponse prematurePurge = await (await mfaAdmin.PostAsync("/api/v1/authorization/trash/purge", null))
            .DeserializeAsync<PurgeExpiredTrashResponse>();
        prematurePurge.PurgedFiles.ShouldBe(0);
        prematurePurge.PurgedFolders.ShouldBe(0);

        (await managerClient.PostAsync("/api/v1/authorization/trash/purge", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.PostAsync("/api/v1/authorization/trash/purge", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await AgeTrashAsync(organization.TenantId, folder.Id, fileId, DateTimeOffset.UtcNow.AddDays(-2));
        PurgeExpiredTrashResponse purged = await (await mfaAdmin.PostAsync("/api/v1/authorization/trash/purge", null))
            .DeserializeAsync<PurgeExpiredTrashResponse>();
        purged.PurgedFiles.ShouldBe(1);
        purged.PurgedFolders.ShouldBe(1);
        (await admin.GetAsync($"/api/v1/authorization/folders/{folder.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.GetAsync($"/api/v1/files/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await PollForAuditAsync(admin, SecurityAction.ResourceDeleted);
        await PollForAuditAsync(admin, SecurityAction.ResourceRestored);
        await PollForAuditAsync(admin, SecurityAction.TrashRetentionChanged);
        await PollForAuditAsync(admin, SecurityAction.ResourcePurged);
    }

    private async Task<OrganizationContext> CreateOrganizationAsync()
    {
        string suffix = Guid.NewGuid().ToString("N")[..12];
        string tenantId = $"trash-{suffix}";
        string adminEmail = $"trash-admin-{suffix}@example.com";
        using var rootClient = await _auth.CreateRootAdminClientAsync();
        var response = await rootClient.PostAsJsonAsync(TestConstants.TenantsBasePath, new
        {
            id = tenantId,
            name = $"Trash {suffix}",
            connectionString = (string?)null,
            adminEmail,
            adminPassword = TestConstants.DefaultPassword,
            issuer = $"{tenantId}.issuer"
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        for (int attempt = 0; attempt < 60; attempt++)
        {
            var status = await rootClient.GetAsync($"{TestConstants.TenantsBasePath}/{tenantId}/provisioning");
            if (status.IsSuccessStatusCode)
            {
                string content = await status.Content.ReadAsStringAsync();
                if (content.Contains("Completed", StringComparison.OrdinalIgnoreCase)) break;
                if (content.Contains("Failed", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(content);
            }

            await Task.Delay(1000);
            if (attempt == 59) throw new TimeoutException("Organization provisioning timed out.");
        }

        return new OrganizationContext(tenantId, adminEmail);
    }

    private async Task<HttpClient> CreateOrganizationAdminClientAsync(OrganizationContext organization)
    {
        for (int attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                return await _auth.CreateAuthenticatedClientAsync(
                    organization.AdminEmail, TestConstants.DefaultPassword, organization.TenantId);
            }
            catch (HttpRequestException) when (attempt < 29)
            {
                await Task.Delay(1000);
            }
        }

        return await _auth.CreateAuthenticatedClientAsync(organization.AdminEmail, TestConstants.DefaultPassword, organization.TenantId);
    }

    private static async Task<RegisterUserResponse> RegisterUserAsync(HttpClient client, string prefix)
    {
        string suffix = Guid.NewGuid().ToString("N")[..12];
        string email = $"{prefix}-{suffix}@example.com";
        var response = await client.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/register", new
        {
            firstName = "Trash",
            lastName = "Test",
            email,
            userName = $"{prefix}-{suffix}",
            password = DefaultPassword,
            confirmPassword = DefaultPassword
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var registered = await response.DeserializeAsync<RegisterUserResponse>();
        return registered with { Email = email };
    }

    private async Task GrantAsync(string tenantId, string userId, Guid folderId, AuthorizationRelation relation)
    {
        await WithTenantScopeAsync(tenantId, async services =>
        {
            var writer = services.GetRequiredService<IRelationshipWriter>();
            AuthorizationSubject subject = AuthorizationSubjects.For(new UserId(userId));
            await writer.WriteAsync(Guid.CreateVersion7(),
            [
                RelationshipMutation.Touch(AuthorizationObjects.For(new OrganizationId(tenantId)), AuthorizationRelation.Member, subject),
                RelationshipMutation.Touch(AuthorizationObjects.For(new FolderId(folderId)), relation, subject),
            ]);
        });
    }

    private async Task<bool> HasGrantAsync(string tenantId, string userId, Guid folderId)
    {
        bool found = false;
        await WithTenantScopeAsync(tenantId, async services =>
        {
            var reader = services.GetRequiredService<IRelationshipReader>();
            AuthorizationRelationshipPage page = await reader.ReadAsync(new RelationshipQuery(
                AuthorizationObjectType.Folder,
                folderId.ToString("D"),
                AuthorizationRelation.Manager,
                AuthorizationSubjects.For(new UserId(userId))));
            found = page.Relationships.Count > 0;
        });
        return found;
    }

    private async Task AgeTrashAsync(string tenantId, Guid folderId, Guid fileId, DateTimeOffset deletedAt)
    {
        await WithTenantScopeAsync(tenantId, async services =>
        {
            var authorization = services.GetRequiredService<AuthorizationDbContext>();
            await authorization.Folders.Where(folder => folder.Id == new FolderId(folderId))
                .ExecuteUpdateAsync(update => update.SetProperty(folder => folder.DeletedOnUtc, deletedAt));
            var files = services.GetRequiredService<FilesDbContext>();
            await files.FileAssets.IgnoreQueryFilters().Where(file => file.Id == fileId)
                .ExecuteUpdateAsync(update => update.SetProperty(file => file.DeletedOnUtc, deletedAt));
        });
    }

    private async Task<HttpClient> EnableMfaAndCreateClientAsync(string email, string tenantId)
    {
        string? authenticatorKey = null;
        await WithTenantScopeAsync(tenantId, async services =>
        {
            var users = services.GetRequiredService<UserManager<FshUser>>();
            FshUser user = await users.FindByEmailAsync(email) ?? throw new InvalidOperationException("Administrator not found.");
            await users.ResetAuthenticatorKeyAsync(user);
            (await users.SetTwoFactorEnabledAsync(user, true)).Succeeded.ShouldBeTrue();
            authenticatorKey = await users.GetAuthenticatorKeyAsync(user);
        });
        string code = GenerateAuthenticatorCode(authenticatorKey!);
        using var loginClient = _factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Post, $"{TestConstants.IdentityBasePath}/token/issue");
        request.Headers.Add("tenant", tenantId);
        request.Content = JsonContent.Create(new { email, password = TestConstants.DefaultPassword, twoFactorCode = code });
        var response = await loginClient.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var token = await response.DeserializeAsync<TokenResult>();
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token.AccessToken);
        client.DefaultRequestHeaders.Add("tenant", tenantId);
        return client;
    }

    private async Task WithTenantScopeAsync(string tenantId, Func<IServiceProvider, Task> action)
    {
        using var scope = _factory.Services.CreateScope();
        AppTenantInfo tenant = await scope.ServiceProvider.GetRequiredService<IMultiTenantStore<AppTenantInfo>>().GetAsync(tenantId)
            ?? throw new InvalidOperationException("Organization not found.");
        scope.ServiceProvider.GetRequiredService<IMultiTenantContextSetter>().MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
        await action(scope.ServiceProvider);
    }

    private static async Task<FolderResult> GetRootAsync(HttpClient client) =>
        await (await client.GetAsync("/api/v1/authorization/organization/root")).DeserializeAsync<FolderResult>();

    private static async Task<FolderResult> CreateFolderAsync(HttpClient client, Guid parentId, string name, string token) =>
        await (await client.PostAsJsonAsync("/api/v1/authorization/folders", new { parentId, name, authorizationToken = token }))
            .DeserializeAsync<FolderResult>();

    private static async Task<FolderResult[]> ListChildrenAsync(HttpClient client, Guid folderId, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/authorization/folders/{folderId}/children?pageSize=100");
        request.Headers.Add("X-Authz-Token", token);
        var response = await client.SendAsync(request);
        var page = await response.DeserializeAsync<FolderChildrenPage>();
        return page.Items;
    }

    private static async Task<Guid> UploadFinalizeAsync(HttpClient client, Guid folderId, string fileName)
    {
        byte[] bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/files/upload-url");
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        request.Content = JsonContent.Create(new
        {
            ownerType = "MyFiles",
            ownerId = (Guid?)null,
            fileName,
            contentType = "text/plain",
            sizeBytes = bytes.Length,
            visibility = Visibility.Private,
            category = "MyFiles",
            parentFolderId = folderId
        });
        var upload = await (await client.SendAsync(request)).DeserializeAsync<PresignedUploadResponse>();
        using var put = new HttpRequestMessage(HttpMethod.Put, upload.UploadUrl) { Content = new ByteArrayContent(bytes) };
        put.Content.Headers.ContentType = new("text/plain");
        using var storageClient = new HttpClient();
        (await storageClient.SendAsync(put)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var finalized = await (await client.PostAsync($"/api/v1/files/{upload.FileAssetId}/finalize", null)).DeserializeAsync<FileAssetDto>();
        return finalized.Id;
    }

    private static async Task PollForAuditAsync(HttpClient client, SecurityAction action)
    {
        for (int attempt = 0; attempt < AuditTestHelper.DefaultPollAttempts; attempt++)
        {
            var rows = await AuditTestHelper.GetListAsync(client, $"/security?action={action}");
            if (rows.Count > 0) return;
            await Task.Delay(AuditTestHelper.PollInterval);
        }

        throw new TimeoutException($"No {action} lifecycle audit was recorded.");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "RFC 6238 authenticator interoperability requires HMAC-SHA1.")]
    private static string GenerateAuthenticatorCode(string base32Key)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        string normalized = base32Key.TrimEnd('=').ToUpperInvariant();
        var key = new byte[normalized.Length * 5 / 8];
        int buffer = 0;
        int bits = 0;
        int index = 0;
        foreach (char character in normalized)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(character, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                key[index++] = (byte)(buffer >> (bits - 8));
                bits -= 8;
                buffer &= (1 << bits) - 1;
            }
        }

        long counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        Span<byte> counterBytes = stackalloc byte[sizeof(long)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counterBytes, counter);
        Span<byte> hash = HMACSHA1.HashData(key, counterBytes);
        int offset = hash[^1] & 0x0f;
        int binary = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed record OrganizationContext(string TenantId, string AdminEmail);
    private sealed record RegisterUserResponse(string UserId, string Email);
    private sealed record FolderResult(Guid Id, string OrganizationId, string Name, bool IsRoot, Guid? ParentId, DateTimeOffset CreatedAt, string AuthorizationToken, bool CanEdit);
    private sealed record FolderChildrenPage(FolderResult[] Items, string? NextCursor, string AuthorizationToken);
}
