using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Web.Models;

// This class is used to represent a session message input model.
public sealed class SessionMessageInput
{
    [Required, StringLength(1000)]
    public string Content { get; set; } = string.Empty;
}
