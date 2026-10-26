using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Web.Features.Authentication;

public sealed class ChangePasswordInput
{
    [Required, StringLength(128), DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = "";

    [Required, StringLength(128), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, StringLength(128), DataType(DataType.Password), Compare(nameof(Password))]
    public string ConfirmPassword { get; set; } = "";
}
