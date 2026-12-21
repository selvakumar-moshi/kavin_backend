using FluentValidation;
using LearningBackendAPI.DTOs;

namespace LearningBackendAPI.Validators
{
    public class RegisterValidator : AbstractValidator<RegisterRequest>
    {
        public RegisterValidator()
        {
            RuleFor(x => x.FirstName)
                .NotEmpty().WithMessage("First name is required")
                .MaximumLength(50).WithMessage("First name must not exceed 50 characters");

            RuleFor(x => x.LastName)
                .NotEmpty().WithMessage("Last name is required")
                .MaximumLength(50).WithMessage("Last name must not exceed 50 characters");

            RuleFor(x => x.Email)
                .NotEmpty().WithMessage("Email is required")
                .EmailAddress().WithMessage("Invalid email format")
                .MaximumLength(100).WithMessage("Email must not exceed 100 characters");

            RuleFor(x => x.PhoneNumber)
                .NotEmpty().WithMessage("Phone number is required")
                .Matches(@"^[0-9]{10}$").WithMessage("Phone number must be 10 digits");

            RuleFor(x => x.District)
                .NotEmpty().WithMessage("District is required")
                .MaximumLength(50).WithMessage("District must not exceed 50 characters");

            // Optional - older app versions don't send them; checked only when filled in
            RuleFor(x => x.Address)
                .MaximumLength(250).WithMessage("Address must not exceed 250 characters")
                .When(x => !string.IsNullOrWhiteSpace(x.Address));

            RuleFor(x => x.Pincode)
                .Matches(@"^\s*[1-9][0-9]{5}\s*$").WithMessage("Pincode must be 6 digits")
                .When(x => !string.IsNullOrWhiteSpace(x.Pincode));

            RuleFor(x => x.Password)
                .NotEmpty().WithMessage("Password is required")
                .MinimumLength(6).WithMessage("Password must be at least 6 characters")
                .Matches(@"[A-Z]").WithMessage("Password must contain at least one uppercase letter")
                .Matches(@"[a-z]").WithMessage("Password must contain at least one lowercase letter")
                .Matches(@"[0-9]").WithMessage("Password must contain at least one number")
                .Matches(@"[@$!%*?&]").WithMessage("Password must contain at least one special character");

            RuleFor(x => x.ConfirmPassword)
                .NotEmpty().WithMessage("Confirm password is required")
                .Equal(x => x.Password).WithMessage("Passwords do not match");
        }
    }
}