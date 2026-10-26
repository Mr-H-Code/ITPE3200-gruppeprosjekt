namespace ITPE3200.Web.Features.Administration;

public sealed record StudentAccountRow(string Email, bool HasPassword, bool Suspended, bool TemporarilyLocked);
