using FSH.Modules.Authorization.Contracts;

namespace FSH.Modules.Identity.Contracts.Services;

public interface IOrganizationAdminMfaReader
{
    Task<bool> HasCompletedEnrollmentAsync(UserId userId, CancellationToken cancellationToken = default);
}
