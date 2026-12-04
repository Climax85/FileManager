using FluentValidation;
using FSH.Modules.Authorization.Contracts.v1.OrganizationalUnits;

namespace FSH.Modules.Authorization.Features.v1.OrganizationalUnits;

public sealed class CreateOrganizationalUnitCommandValidator : AbstractValidator<CreateOrganizationalUnitCommand>
{
    public CreateOrganizationalUnitCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Type).Must(x => x is OrganizationalUnitType.OrganizationalUnit or OrganizationalUnitType.CostCenter)
            .WithMessage("The type must be organizational unit or cost center.");
        RuleFor(x => x.ParentId).Must(x => x != Guid.Empty).When(x => x.ParentId is not null);
    }
}

public sealed class ChangeOrganizationalUnitParentCommandValidator : AbstractValidator<ChangeOrganizationalUnitParentCommand>
{
    public ChangeOrganizationalUnitParentCommandValidator()
    {
        RuleFor(x => x.UnitId).NotEmpty();
        RuleFor(x => x.ParentId).Must(x => x != Guid.Empty).When(x => x.ParentId is not null);
        RuleFor(x => x).Must(x => x.UnitId != x.ParentId)
            .WithMessage("An organizational unit cannot be its own parent.");
    }
}

public sealed class AddOrganizationalUnitMemberCommandValidator : AbstractValidator<AddOrganizationalUnitMemberCommand>
{
    public AddOrganizationalUnitMemberCommandValidator()
    {
        RuleFor(x => x.UnitId).NotEmpty();
        RuleFor(x => x.UserId).NotEmpty().MaximumLength(128);
    }
}

public sealed class RemoveOrganizationalUnitMemberCommandValidator : AbstractValidator<RemoveOrganizationalUnitMemberCommand>
{
    public RemoveOrganizationalUnitMemberCommandValidator()
    {
        RuleFor(x => x.UnitId).NotEmpty();
        RuleFor(x => x.UserId).NotEmpty().MaximumLength(128);
    }
}
