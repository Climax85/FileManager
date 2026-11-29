namespace FSH.Modules.Authorization.Contracts;

public interface IUserOffboarding
{
    ValueTask OffboardAsync(
        OrganizationId organizationId,
        UserId userId,
        Guid? operationId = null,
        CancellationToken cancellationToken = default);
}
