using System.Reflection;
using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using ITPE3200.Web.Features.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.MvcAuthTestHelpers;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class AccountAdministrationTests
{
    [Fact]
    public async Task Suspension_revokes_sessions_and_pending_two_factor_and_reactivation_requires_new_login()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        await factory.CreateStudentAsync(Student, Password);
        using var admin = await SignedInAsync(factory, Admin);
        using var student = await SignedInAsync(factory);
        var (_, codes, _) = await EnrollAsync(student);
        using var pending = CreateClient(factory);
        using var login = await PostLoginAsync(pending, Student, Password);
        using var suspended = await FormAsync(admin, "/admin/accounts/suspend", new() { ["Email"] = Student });
        Assert.Equal("/admin/accounts", suspended.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await student.GetAsync("/dashboard")).StatusCode);
        using var recovered = await FormAsync(pending, "/account/two-factor", new()
        {
            ["Code"] = codes[0], ["UseRecoveryCode"] = "true"
        });
        Assert.Equal("/account/login", recovered.Headers.Location?.OriginalString);
        using var visitor = CreateClient(factory);
        Assert.Equal(HttpStatusCode.OK, (await PostLoginAsync(visitor, Student, Password)).StatusCode);
        using var refusedReset = await FormAsync(admin, "/admin/accounts/reset", new() { ["Email"] = Student });
        Assert.DoesNotContain("id=\"setup-link\"", await refusedReset.Content.ReadAsStringAsync());
        var list = await admin.GetStringAsync("/admin/accounts");
        Assert.Contains("Suspended", list);
        Assert.DoesNotContain(Admin, list);
        using var reactivated = await FormAsync(admin, "/admin/accounts/reactivate", new() { ["Email"] = Student });
        Assert.Equal(HttpStatusCode.Redirect, reactivated.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await student.GetAsync("/dashboard")).StatusCode);
        using var freshLogin = await PostLoginAsync(visitor, Student, Password);
        Assert.StartsWith("/account/two-factor", freshLogin.Headers.Location?.OriginalString);
        Assert.Equal("/dashboard", (await FormAsync(visitor, "/account/two-factor",
            new() { ["Code"] = codes[0], ["UseRecoveryCode"] = "true" })).Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("suspend")]
    [InlineData("reactivate")]
    public async Task Student_management_requires_admin_and_antiforgery_and_cannot_target_admins(string action)
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        await factory.CreateStudentAsync(Student, Password);
        using var student = await SignedInAsync(factory);
        using var admin = await SignedInAsync(factory, Admin);
        Assert.Equal("/account/denied", (await student.GetAsync("/admin/accounts")).Headers.Location?.AbsolutePath);
        using var denied = await FormAsync(student, $"/admin/accounts/{action}", new() { ["Email"] = Student });
        Assert.Equal("/account/denied", denied.Headers.Location?.AbsolutePath);
        Assert.Equal(HttpStatusCode.BadRequest, (await FormAsync(admin, $"/admin/accounts/{action}",
            new() { ["Email"] = Student }, csrf: false)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await FormAsync(admin, $"/admin/accounts/{action}",
            new() { ["Email"] = Admin })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Suspended_pending_accounts_cannot_receive_or_redeem_invitations()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        using var admin = await SignedInAsync(factory, Admin);
        using var created = await FormAsync(admin, "/admin/accounts/create", new() { ["Email"] = Student });
        var link = new Uri(Field(await created.Content.ReadAsStringAsync(), "setup-link"));
        using var suspend = await FormAsync(admin, "/admin/accounts/suspend", new() { ["Email"] = Student });
        using var visitor = CreateClient(factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await visitor.GetAsync(link)).StatusCode);
        using var refused = await FormAsync(admin, "/admin/accounts/create", new() { ["Email"] = Student });
        Assert.Contains("Reactivate the account", await refused.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Temporary_lockout_is_distinct_from_administrative_suspension()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        await factory.CreateStudentAsync(Student, Password);
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = (await users.FindByEmailAsync(Student))!;
            Assert.True((await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(10))).Succeeded);
            Assert.False(AccountAccess.IsSuspended(user));
        }
        using var admin = await SignedInAsync(factory, Admin);
        Assert.Contains("Temporarily locked", await admin.GetStringAsync("/admin/accounts"));
    }

    [Fact]
    public async Task Host_only_admin_command_issues_a_redeemable_link_without_starting_the_server()
    {
        var directory = Directory.CreateTempSubdirectory("itpe-admin-command-");
        try
        {
            await using var factory = new SecurityWebApplicationFactory(Path.Combine(directory.FullName, "accounts.db"));
            await factory.CreateAdminAsync(Admin, Password);
            await factory.CreateStudentAsync(Student, Password);
            var root = factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
            var info = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
            };
            var configuration = typeof(Program).Assembly
                .GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
            foreach (var argument in new[] { "run", "--no-build", "--no-launch-profile", "--configuration", configuration, "--", "--issue-admin-reset", Admin })
                info.ArgumentList.Add(argument);
            info.Environment["DOTNET_ENVIRONMENT"] = "Production";
            info.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
            info.Environment["PublicOrigin"] = "https://localhost";
            info.Environment["ConnectionStrings__DefaultConnection"] = $"Data Source={Path.Combine(directory.FullName, "accounts.db")}";
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
            catch { process.Kill(entireProcessTree: true); throw; }
            Assert.Equal(0, process.ExitCode);
            Assert.DoesNotContain("Now listening", await output);
            var match = Regex.Match(await output, @"https://localhost/account/reset-password\?\S+");
            Assert.True(match.Success, await error);
            using var visitor = CreateClient(factory);
            using var reset = await FormAsync(visitor, "/account/reset-password", ResetForm(new Uri(match.Value)));
            Assert.Equal("/account/login", reset.Headers.Location?.OriginalString);
            using var signedIn = await PostLoginAsync(visitor, Admin, NewPassword);
            Assert.Equal("/dashboard", signedIn.Headers.Location?.OriginalString);
            Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync("/admin/accounts")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/setup")).StatusCode);
            using var scope = factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            Assert.Null(await AdminRecovery.IssueAsync(users, Student, "https://localhost"));
        }
        finally { directory.Delete(recursive: true); }
    }
}
