using System.ComponentModel.DataAnnotations;

namespace HomeEase.Models;

public class LoginViewModel
{
    [Required, EmailAddress]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;
}

public class RegisterViewModel : IPasswordPersonalInfo, IValidatableObject
{
    [Required, StringLength(100)]
    [Display(Name = "Full name")]
    public string Name { get; set; } = string.Empty;

    [Required, EmailAddress]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required, RegularExpression(@"^[0-9]{11}$", ErrorMessage = "Phone number must contain exactly 11 digits.")]
    [Display(Name = "Phone")]
    public string Phone { get; set; } = string.Empty;

    [RegularExpression(@"^[0-9]{13}$", ErrorMessage = "CNIC must contain exactly 13 digits with no spaces or dashes.")]
    [Display(Name = "Worker CNIC")]
    public string? Cnic { get; set; }

    [Required, StringLength(100)]
    [Display(Name = "City")]
    public string City { get; set; } = string.Empty;

    [Required, StringLength(200)]
    [Display(Name = "Street address")]
    public string Street { get; set; } = string.Empty;

    [Required]
    [RegularExpression("Customer|Worker", ErrorMessage = "Role must be Customer or Worker.")]
    [Display(Name = "Account type")]
    public string Role { get; set; } = "Customer";

    [Required, StrongPassword, DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    public string PasswordPersonalName => Name;
    public string PasswordPersonalEmail => Email;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Role == "Worker" && string.IsNullOrWhiteSpace(Cnic))
        {
            yield return new ValidationResult(
                "CNIC is required for worker accounts.",
                [nameof(Cnic)]);
        }
    }

    [Required, Compare(nameof(Password))]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [Range(0, 70)]
    [Display(Name = "Years of experience")]
    public int? ExperienceYears { get; set; }

    [StringLength(500)]
    [Display(Name = "Availability")]
    public string? Availability { get; set; }

    [StringLength(1000)]
    [Display(Name = "About your work")]
    public string? Bio { get; set; }

    public List<string> Categories { get; set; } = [];

    [Range(typeof(decimal), "0.01", "99999999")]
    [Display(Name = "Starting charge (PKR)")]
    public decimal? StartingCharge { get; set; }

    [Display(Name = "Charge unit")]
    public string? ChargeUnit { get; set; }

    [Display(Name = "Provider type")]
    public string? ProviderType { get; set; }

    [StringLength(150)]
    [Display(Name = "Shop or business name")]
    public string? ShopName { get; set; }
}

public class VerifyOtpViewModel
{
    [Required, StringLength(6, MinimumLength = 6)]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Enter the 6-digit code from your email.")]
    [Display(Name = "6-digit OTP")]
    public string Otp { get; set; } = string.Empty;
}

public class ForgotPasswordViewModel
{
    [Required, EmailAddress]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;
}

public class ResetPasswordViewModel
{
    [Required, StrongPassword, DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string Password { get; set; } = string.Empty;

    [Required, Compare(nameof(Password))]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed record PendingSignup(
    string Name,
    string Email,
    string Phone,
    string City,
    string Street,
    string Role,
    string PasswordHash,
    int? ExperienceYears,
    string? Availability,
    string? Bio,
    string[] Categories,
    decimal? StartingCharge,
    string? ChargeUnit,
    string? ProviderType,
    string? ShopName,
    string? ProtectedCnic);
