using System.Net;
using ITPE3200.Web.Features.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.MvcAuthTestHelpers;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class ManualPasswordTests
{
    [Fact]
    public async Task Concurrent_reset_redemptions_commit_exactly_one_password()
    {
        var directory = Directory.CreateTempSubdirectory("itpe-reset-race-");
        try
        {
            await using var original = new SecurityWebApplicationFactory(Path.Combine(directory.FullName, "accounts.db"));
            await original.CreateAdminAsync(Admin, Password);
            await original.CreateStudentAsync(Student, Password);
            await using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddSingleton<IPasswordValidator<IdentityUser>>(new ConcurrentResetValidator())));
            using var admin = CreateClient(factory);
            using var login = await PostLoginAsync(admin, Admin, Password);
            var link = await ResetLinkAsync(admin);
            using var first = CreateClient(factory);
            using var second = CreateClient(factory);
            const string other = "A-different-reset-password!";
            var responses = await Task.WhenAll(
                FormAsync(first, "/account/reset-password", ResetForm(link)),
                FormAsync(second, "/account/reset-password", ResetForm(link, other)));
            try
            {
                Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Redirect);
                Assert.Single(responses, response => response.StatusCode == HttpStatusCode.BadRequest);
                using var scope = factory.Services.CreateScope();
                var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
                var user = (await users.FindByEmailAsync(Student))!;
                Assert.True(await users.CheckPasswordAsync(user, responses[0].StatusCode == HttpStatusCode.Redirect ? NewPassword : other));
                Assert.False(await users.CheckPasswordAsync(user, responses[0].StatusCode == HttpStatusCode.Redirect ? other : NewPassword));
            }
            finally { foreach (var response in responses) response.Dispose(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    private sealed class ConcurrentResetValidator : IPasswordValidator<IdentityUser>
    {
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;
        public async Task<IdentityResult> ValidateAsync(UserManager<IdentityUser> manager, IdentityUser user, string? password)
        {
            if (user.Email == Student)
            {
                if (Interlocked.Increment(ref _arrivals) == 2) _bothArrived.SetResult();
                await _bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
            }
            return IdentityResult.Success;
        }
    }

    [Fact]
    public async Task Reissuing_reset_revokes_old_links_and_sessions_and_redemption_is_single_use()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        await factory.CreateStudentAsync(Student, Password);
        using var admin = await SignedInAsync(factory, Admin);
        using var student = await SignedInAsync(factory);
        admin.DefaultRequestHeaders.Host = "forged.example.test";
        var first = await ResetLinkAsync(admin);
        Assert.Equal("https://localhost", first.GetLeftPart(UriPartial.Authority));
        Assert.Equal(HttpStatusCode.Redirect, (await student.GetAsync("/dashboard")).StatusCode);
        using var oldPasswordStillWorks = await PostLoginAsync(student, Student, Password);
        Assert.Equal(HttpStatusCode.Redirect, oldPasswordStillWorks.StatusCode);
        var replacement = await ResetLinkAsync(admin);
        using var visitor = CreateClient(factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await visitor.GetAsync(first)).StatusCode);
        using var reset = await FormAsync(visitor, "/account/reset-password", ResetForm(replacement));
        Assert.Equal("/account/login", reset.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.BadRequest, (await visitor.GetAsync(replacement)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await FormAsync(visitor, "/account/reset-password", ResetForm(replacement))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await student.GetAsync("/dashboard")).StatusCode);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = (await users.FindByEmailAsync(Student))!;
        using var loginClient = CreateClient(factory);
        using var rejectedLogin = await PostLoginAsync(loginClient, Student, Password);
        Assert.Equal(HttpStatusCode.OK, rejectedLogin.StatusCode);
        using var acceptedLogin = await PostLoginAsync(loginClient, Student, NewPassword);
        Assert.Equal("/dashboard", acceptedLogin.Headers.Location?.OriginalString);
        Assert.False(await users.CheckPasswordAsync(user, Password));
        Assert.True(await users.CheckPasswordAsync(user, NewPassword));
        Assert.False(user.EmailConfirmed);
        Assert.Empty(await users.GetRolesAsync(user));
    }

    [Fact]
    public async Task Recovery_of_a_temporarily_locked_student_allows_immediate_sign_in()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        await factory.CreateStudentAsync(Student, Password);
        using var admin = await SignedInAsync(factory, Admin);
        var link = await ResetLinkAsync(admin);
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = (await users.FindByEmailAsync(Student))!;
            Assert.True((await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(10))).Succeeded);
        }

        using var visitor = CreateClient(factory);
        using var reset = await FormAsync(visitor, "/account/reset-password", ResetForm(link));
        Assert.Equal("/account/login", reset.Headers.Location?.OriginalString);
        using var login = await PostLoginAsync(visitor, Student, NewPassword);
        Assert.Equal("/dashboard", login.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_admins_can_issue_reset_links(bool signedIn)
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Student, Password);
        using var client = signedIn ? await SignedInAsync(factory) : CreateClient(factory);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var stamp = (await users.FindByEmailAsync(Student))!.SecurityStamp;
        using var response = await FormAsync(client, "/admin/accounts/reset", new() { ["Email"] = Student });
        Assert.Equal(signedIn ? "/account/denied" : "/account/login", response.Headers.Location?.AbsolutePath);
        using var fresh = factory.Services.CreateScope();
        Assert.Equal(stamp, (await fresh.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>()
            .FindByEmailAsync(Student))!.SecurityStamp);
    }

    [Fact]
    public async Task Invalid_password_input_keeps_the_reset_link_usable()
    {
        const int length = 20;
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        await factory.CreateStudentAsync(Student, Password);
        using var admin = await SignedInAsync(factory, Admin);
        var link = await ResetLinkAsync(admin);
        using var client = CreateClient(factory);
        var form = ResetForm(link, new string('x', length));
        form["ConfirmPassword"] = "different confirmation";
        using var invalid = await FormAsync(client, "/account/reset-password", form);
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await FormAsync(client, "/account/reset-password", ResetForm(link, new string('x', 128)))).StatusCode);
    }

    [Fact]
    public async Task Issuance_and_redemption_require_antiforgery_and_protect_the_link_response()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        await factory.CreateStudentAsync(Student, Password);
        using var admin = await SignedInAsync(factory, Admin);
        using var student = await SignedInAsync(factory);
        using var rejected = await FormAsync(admin, "/admin/accounts/reset", new() { ["Email"] = Student }, csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/dashboard")).StatusCode);
        var link = await ResetLinkAsync(admin);
        using var client = CreateClient(factory);
        using var page = await client.GetAsync(link);
        Assert.True(page.Headers.CacheControl?.NoStore);
        Assert.Equal("no-referrer", page.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal(HttpStatusCode.BadRequest, (await FormAsync(client, "/account/reset-password", ResetForm(link), csrf: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await FormAsync(client, "/account/reset-password", ResetForm(link))).StatusCode);
    }

    [Fact]
    public async Task Pending_accounts_and_mismatched_tokens_cannot_use_recovery()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateAdminAsync(Admin, Password);
        await factory.CreateStudentAsync(Student, Password);
        using var admin = await SignedInAsync(factory, Admin);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var pending = new IdentityUser { Email = "pending@example.test", UserName = "pending@example.test" };
        Assert.True((await users.CreateAsync(pending)).Succeeded);
        var token = await users.GeneratePasswordResetTokenAsync(pending);
        var link = new Uri(AccountLinks.Build("https://localhost", "/account/reset-password", pending.Id, token));
        using var client = CreateClient(factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(link)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await FormAsync(client, "/account/reset-password", ResetForm(link))).StatusCode);
        var valid = await ResetLinkAsync(admin);
        var mismatch = ResetForm(valid);
        mismatch["UserId"] = (await users.FindByEmailAsync(Admin))!.Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await FormAsync(client, "/account/reset-password", mismatch)).StatusCode);
        foreach (var email in new[] { pending.Email, Admin, "unknown@example.test" })
        {
            using var response = await FormAsync(admin, "/admin/accounts/reset", new() { ["Email"] = email! });
            Assert.Contains("Choose an activated student account.", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Expired_reset_link_cannot_change_the_password()
    {
        await using var factory = new SecurityWebApplicationFactory(tokenLifespan: TimeSpan.FromMinutes(-1));
        await factory.CreateAdminAsync(Admin, Password);
        await factory.CreateStudentAsync(Student, Password);
        using var admin = await SignedInAsync(factory, Admin);
        var link = await ResetLinkAsync(admin);
        using var client = CreateClient(factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await FormAsync(client, "/account/reset-password", ResetForm(link))).StatusCode);
    }

    [Fact]
    public async Task Changing_password_requires_current_password_and_revokes_all_sessions()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Student, Password);
        using var first = await SignedInAsync(factory);
        using var second = await SignedInAsync(factory);
        var form = new Dictionary<string, string>
        {
            ["CurrentPassword"] = "incorrect password", ["Password"] = NewPassword, ["ConfirmPassword"] = NewPassword
        };
        using var wrong = await FormAsync(first, "/account/change-password", form);
        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.DoesNotContain(NewPassword, await wrong.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/dashboard")).StatusCode);
        form["CurrentPassword"] = Password;
        Assert.Equal(HttpStatusCode.BadRequest, (await FormAsync(first, "/account/change-password", form, csrf: false)).StatusCode);
        using var changed = await FormAsync(first, "/account/change-password", form);
        Assert.Equal("/account/login", changed.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await first.GetAsync("/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await second.GetAsync("/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostLoginAsync(first, Student, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostLoginAsync(first, Student, NewPassword)).StatusCode);
    }
}
