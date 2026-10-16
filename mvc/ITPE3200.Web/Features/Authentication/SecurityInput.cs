using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ITPE3200.Web.Features.Authentication;

public sealed class SecurityInput
{
    [Required, StringLength(128), DataType(DataType.Password)]
    public string Password { get; set; } = "";
    [StringLength(64)]
    public string? Code { get; set; }
    public bool UseRecoveryCode { get; set; }

    [BindNever] public bool Enabled { get; set; }
    [BindNever] public string? SharedKey { get; set; }
    [BindNever] public string? SetupUri { get; set; }
    [BindNever] public string? QrImage { get; set; }
    [BindNever] public IReadOnlyList<string> RecoveryCodes { get; set; } = [];
}
