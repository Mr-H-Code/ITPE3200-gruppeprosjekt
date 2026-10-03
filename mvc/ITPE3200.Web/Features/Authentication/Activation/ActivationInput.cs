using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Web.Features.Authentication.Activation;

public sealed class ActivationInput
{
    [Required]
    public string UserId { get; set; } = "";

    [Required]
    public string Token { get; set; } = "";

    [Required, StringLength(128), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, StringLength(128), DataType(DataType.Password), Compare(nameof(Password))]
    public string ConfirmPassword { get; set; } = "";
}
