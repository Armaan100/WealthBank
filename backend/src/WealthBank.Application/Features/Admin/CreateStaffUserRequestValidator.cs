using FluentValidation;
using WealthBank.Application.Abstractions;

namespace WealthBank.Application.Features.Admin;

public sealed class CreateStaffUserRequestValidator : AbstractValidator<CreateStaffUserRequest>
{
    public CreateStaffUserRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        // Shape check only - WHICH of these a given caller may actually create
        // (Main Admin: SubAdmin/Officer/Agent; a SubAdmin: Officer/Agent only)
        // is enforced by AdminService, since it depends on who's asking.
        // "Admin" itself is never creatable through this endpoint - there is
        // exactly one, seeded once.
        RuleFor(x => x.Role)
            .NotEmpty()
            .Must(r => r == RoleNames.SubAdmin || r == RoleNames.Officer || r == RoleNames.Agent)
            .WithMessage("Role must be SubAdmin, Officer or Agent.");
    }
}
