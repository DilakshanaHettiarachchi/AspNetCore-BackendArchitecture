using FluentValidation;
using SharedDomain.DTO;

namespace SharedDomain.Validators
{
    public class ApplicationRegisterValidator : AbstractValidator<ApplicationRegisterlDTO>
    {
        public ApplicationRegisterValidator()
        {
            RuleFor(x => x.NIC)
                .NotEmpty().WithMessage("NIC number is required.")
                .Matches(@"^(?:\d{9}[vVxX]|\d{12})$").WithMessage("Invalid Sri Lankan NIC format.");

            RuleFor(x => x.NameWithInitials)
                .NotEmpty()
                .Length(3, 128);

            RuleFor(x => x.DOB)
                .NotNull().WithMessage("Date of birth is required.")
                .LessThan(DateOnly.FromDateTime(DateTime.UtcNow)).WithMessage($"Date of birth should be less than {DateOnly.FromDateTime(DateTime.UtcNow)}.");

            RuleFor(x => x.Phone)
                .NotEmpty()
                .Matches(@"^(?:\+94|0)?7\d{8}$");

            RuleFor(x => x.Email)
                .NotEmpty()
                .MaximumLength(128)
                .EmailAddress();

            RuleFor(x => x.Address)
                .NotEmpty()
                .Length(5, 256);

            RuleFor(x => x.OccupationId)
                .NotEmpty().WithMessage("Please select an occupation.");
        }
    }
}
