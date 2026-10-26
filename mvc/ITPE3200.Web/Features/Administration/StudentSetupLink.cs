namespace ITPE3200.Web.Features.Administration;

public sealed record StudentSetupLink(string Email, string Url, bool IsPasswordReset = false);
