using Microsoft.AspNetCore.Identity;

namespace ITPE3200.Web.Features.Authentication;

public static class AdminRecovery
{
    public static async Task<string?> IssueAsync(UserManager<IdentityUser> users, string email, string origin)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null || AccountAccess.IsSuspended(user) || !await users.HasPasswordAsync(user) ||
            !await users.IsInRoleAsync(user, "Admin"))
            return null;
        return await AccountLinks.IssueResetAsync(users, user, origin);
    }
}
