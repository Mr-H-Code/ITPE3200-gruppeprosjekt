using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Web.Features.Authentication.Setup;

public sealed class InitialAdminInput
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(Password))]
    public string ConfirmPassword { get; set; } = "";

    [DataType(DataType.Password)]
    public string? SetupKey { get; set; }
}