using FSH.Modules.Authorization.Contracts.v1.OrganizationalUnits;
using FSH.Modules.Authorization.Services;
using Mediator;

namespace FSH.Modules.Authorization.Features.v1.OrganizationalUnits;

public sealed class CreateOrganizationalUnitCommandHandler(OrganizationalUnitService service)
    : ICommandHandler<CreateOrganizationalUnitCommand, OrganizationalUnitResponse>
{
    public async ValueTask<OrganizationalUnitResponse> Handle(CreateOrganizationalUnitCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await service.CreateAsync(command, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class ChangeOrganizationalUnitParentCommandHandler(OrganizationalUnitService service)
    : ICommandHandler<ChangeOrganizationalUnitParentCommand, OrganizationalUnitResponse>
{
    public async ValueTask<OrganizationalUnitResponse> Handle(ChangeOrganizationalUnitParentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await service.ChangeParentAsync(command, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class AddOrganizationalUnitMemberCommandHandler(OrganizationalUnitService service)
    : ICommandHandler<AddOrganizationalUnitMemberCommand, OrganizationalUnitResponse>
{
    public async ValueTask<OrganizationalUnitResponse> Handle(AddOrganizationalUnitMemberCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await service.AddMemberAsync(command, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class RemoveOrganizationalUnitMemberCommandHandler(OrganizationalUnitService service)
    : ICommandHandler<RemoveOrganizationalUnitMemberCommand, OrganizationalUnitResponse>
{
    public async ValueTask<OrganizationalUnitResponse> Handle(RemoveOrganizationalUnitMemberCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await service.RemoveMemberAsync(command, cancellationToken).ConfigureAwait(false);
    }
}
