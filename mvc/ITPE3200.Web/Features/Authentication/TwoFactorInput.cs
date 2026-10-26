using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Web.Features.Authentication;

public sealed class TwoFactorInput
{
    [Required, StringLength(64)]
    public string Code { get; set; } = "";
    public bool UseRecoveryCode { get; set; }
    public string? ReturnUrl { get; set; }
}
