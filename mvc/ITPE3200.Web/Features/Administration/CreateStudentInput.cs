using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Web.Features.Administration;

public sealed class CreateStudentInput
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";
}