using Microsoft.AspNetCore.Identity;

namespace ITPE3200.Web.Features.Authentication;

public static class AccountAccess
{
    // A set end date distinguishes suspension from timed failed-login lockout.
    public static bool IsSuspended(IdentityUser user) =>
        user.LockoutEnabled && user.LockoutEnd == DateTimeOffset.MaxValue;
}
