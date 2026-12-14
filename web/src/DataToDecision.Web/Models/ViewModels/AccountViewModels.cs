using System.ComponentModel.DataAnnotations;

namespace DataToDecision.Web.Models.ViewModels;

public class ForgotPasswordViewModel
{
    [Required(ErrorMessage = "Enter your email address.")]
    [EmailAddress(ErrorMessage = "This is not a valid email address.")]
    public string Email { get; set; } = string.Empty;
}

public class NewPasswordViewModel
{
    [Required(ErrorMessage = "Choose a password.")]
    [StringLength(100, MinimumLength = 12, ErrorMessage = "Password must be at least 12 characters.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string Password { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "The two passwords do not match.")]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class ResetPasswordViewModel : NewPasswordViewModel
{
    [Required]
    public string UserId { get; set; } = string.Empty;

    [Required]
    public string Token { get; set; } = string.Empty;
}

public class VerifyEmailViewModel
{
    public string? Email { get; set; }
    /// <summary>pending, confirmed, already, invalid.</summary>
    public string State { get; set; } = "pending";
    /// <summary>Development only: the link that was "sent".</summary>
    public string? DevelopmentLink { get; set; }
}

public class ProfileViewModel
{
    [Required(ErrorMessage = "Enter your first name.")]
    [StringLength(50)]
    [Display(Name = "First name")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter your last name.")]
    [StringLength(50)]
    [Display(Name = "Last name")]
    public string LastName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
}

public class ChangePasswordViewModel : NewPasswordViewModel
{
    [Required(ErrorMessage = "Enter your current password.")]
    [DataType(DataType.Password)]
    [Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = string.Empty;
}
