using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace ITPE3200.Web.Features.Authentication;

public static class AccountLinks
{
    public static string Build(string origin, string path, string userId, string token) =>
        new Uri(new Uri(origin), QueryHelpers.AddQueryString(path,
            new Dictionary<string, string?> { ["userId"] = userId, ["token"] = token })).AbsoluteUri;

    public static async Task<string?> IssueResetAsync(
        UserManager<IdentityUser> users, IdentityUser user, string origin)
    {
        // Rotating the stamp invalidates earlier links and existing login sessions.
        if (!(await users.UpdateSecurityStampAsync(user)).Succeeded)
            return null;

        var token = await users.GeneratePasswordResetTokenAsync(user);
        return Build(origin, "/account/reset-password", user.Id, token);
    }
}
