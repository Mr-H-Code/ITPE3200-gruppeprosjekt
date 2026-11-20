using System.ComponentModel.DataAnnotations;

namespace ITPE3200.Web.Models;

public sealed class SessionMessageEditViewModel
{
    public int SessionMessageId { get; init; }

    public int StudySessionId { get; init; }

    [Required, StringLength(1000)]
    public string Content { get; init; } = string.Empty;
}
