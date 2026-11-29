using System.Net;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.MvcAuthTestHelpers;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class StudentActivationTests
{
    private const string AdminEmail = "admin@example.test";
    private const string StudentEmail = "student@example.test";
    private const string Password = "A-valid-test-password-123!";
    private const string OtherPassword = "Another-valid-password-456!";
    private const string InvalidLinkMessage = "This setup link is invalid or has expired.";

    [Fact]
    public async Task Student_invitations_exclude_passwordless_administrators()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var imported = new IdentityUser { UserName = StudentEmail, Email = StudentEmail };
        Assert.True((await users.CreateAsync(imported)).Succeeded);
        Assert.True((await users.AddToRoleAsync(imported, "Admin")).Succeeded);

        using var response = await SubmitAccountAsync(admin, StudentEmail);
        Assert.Contains("Choose a student account.", await response.Content.ReadAsStringAsync());
        Assert.False(await users.HasPasswordAsync(imported));
    }

    [Fact]
    public async Task Admin_invitation_uses_the_configured_origin_and_creates_only_a_passwordless_student()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        admin.DefaultRequestHeaders.Host = "attacker.example.test";

        var fields = new Dictionary<string, string>
        {
            ["Email"] = StudentEmail, ["Role"] = "Admin", ["EmailConfirmed"] = "true", ["Password"] = Password
        };
        using var rejected = await FormAsync(admin, "/admin/accounts/create", fields, csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using (var before = factory.Services.CreateScope())
            Assert.Null(await before.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>().FindByEmailAsync(StudentEmail));

        using var response = await FormAsync(admin, "/admin/accounts/create", fields, tokenPage: "/admin/accounts/create");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(response.Headers.Location);
        await AssertPasswordlessAsync(factory);
        AssertSensitiveHeaders(response);
        var link = new Uri(Field(await response.Content.ReadAsStringAsync(), "setup-link"));
        Assert.Equal("https://localhost", link.GetLeftPart(UriPartial.Authority));
        Assert.Equal("/account/activate", link.AbsolutePath);

        using var scope = factory.Services.CreateScope();
        var options = scope.ServiceProvider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<DataProtectionTokenProviderOptions>>();
        Assert.Equal(TimeSpan.FromHours(1), options.Value.TokenLifespan);
    }

    [Fact]
    public async Task Invalid_activation_links_hide_account_existence_and_cannot_cross_accounts()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        var first = QueryHelpers.ParseQuery((await IssueLinkAsync(admin, StudentEmail)).Query);
        const string secondEmail = "second@example.test";
        var second = QueryHelpers.ParseQuery((await IssueLinkAsync(admin, secondEmail)).Query);
        using var visitor = CreateClient(factory);

        Uri[] invalidLinks =
        [
            BuildLink("unknown-user", "invalid"),
            BuildLink(first["userId"].ToString(), "invalid"),
            BuildLink(second["userId"].ToString(), first["token"].ToString())
        ];
        foreach (var link in invalidLinks)
        {
            using var page = await visitor.GetAsync(link);
            Assert.Equal(HttpStatusCode.BadRequest, page.StatusCode);
            AssertSensitiveHeaders(page);
            Assert.Contains(InvalidLinkMessage, await page.Content.ReadAsStringAsync());
            using var response = await PostActivationAsync(visitor, link, Password);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains(InvalidLinkMessage, await response.Content.ReadAsStringAsync());
        }
        await AssertPasswordlessAsync(factory);
        await AssertPasswordlessAsync(factory, secondEmail);
    }

    [Fact]
    public async Task Activation_rejects_invalid_forms_and_the_link_can_be_used_only_once()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        var link = await IssueLinkAsync(admin, StudentEmail);
        using var visitor = CreateClient(factory);
        using var form = await visitor.GetAsync(link);
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);
        AssertSensitiveHeaders(form);
        using var pending = await PostLoginAsync(visitor, StudentEmail, Password);
        Assert.Contains("Unable to sign in.", await pending.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await visitor.GetAsync("/dashboard")).StatusCode);

        using var noToken = await PostActivationAsync(visitor, link, Password, includeAntiforgery: false);
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        AssertSensitiveHeaders(noToken);
        using var mismatch = await PostActivationAsync(visitor, link, Password, confirmation: OtherPassword);
        Assert.Equal(HttpStatusCode.OK, mismatch.StatusCode);
        await AssertPasswordlessAsync(factory);

        using var first = await PostActivationAsync(visitor, link, Password);
        Assert.Equal("/account/login", first.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await visitor.GetAsync("/dashboard")).StatusCode);

        using var page = await visitor.GetAsync(link.PathAndQuery);
        Assert.Equal(HttpStatusCode.BadRequest, page.StatusCode);
        using var second = await PostActivationAsync(visitor, link, OtherPassword);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Contains(InvalidLinkMessage, await second.Content.ReadAsStringAsync());
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var account = await users.FindByEmailAsync(StudentEmail);
        Assert.NotNull(account);
        Assert.True(await users.CheckPasswordAsync(account, Password));
        Assert.False(await users.CheckPasswordAsync(account, OtherPassword));
        Assert.False(account.EmailConfirmed);
        Assert.Empty(await users.GetRolesAsync(account));
    }

    [Fact]
    public async Task Activation_cannot_reset_an_active_account_even_with_a_valid_reset_token()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(StudentEmail, Password);
        Uri link;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var account = await users.FindByEmailAsync(StudentEmail);
            Assert.NotNull(account);
            link = BuildLink(account.Id, await users.GeneratePasswordResetTokenAsync(account));
        }
        using var visitor = CreateClient(factory);

        using var response = await PostActivationAsync(visitor, link, OtherPassword);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var login = await PostLoginAsync(visitor, StudentEmail, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
    }

    [Fact]
    public async Task Expired_link_is_rejected_without_setting_a_password()
    {
        await using var factory = new SecurityWebApplicationFactory(
            tokenLifespan: TimeSpan.FromSeconds(-1));
        using var admin = await CreateAdminClientAsync(factory);
        var link = await IssueLinkAsync(admin, StudentEmail);
        using var visitor = CreateClient(factory);

        using var page = await visitor.GetAsync(link.PathAndQuery);
        Assert.Equal(HttpStatusCode.BadRequest, page.StatusCode);
        using var response = await PostActivationAsync(visitor, link, Password);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(InvalidLinkMessage, await response.Content.ReadAsStringAsync());
        await AssertPasswordlessAsync(factory);
    }

    [Fact]
    public async Task Invitations_can_be_reissued_only_until_the_student_sets_a_password()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        var oldLink = await IssueLinkAsync(admin, StudentEmail);
        var newLink = await IssueLinkAsync(admin, StudentEmail);
        Assert.Equal(QueryHelpers.ParseQuery(oldLink.Query)["userId"],
            QueryHelpers.ParseQuery(newLink.Query)["userId"]);
        using var visitor = CreateClient(factory);

        using var oldResponse = await PostActivationAsync(visitor, oldLink, Password);
        Assert.Equal(HttpStatusCode.BadRequest, oldResponse.StatusCode);
        await AssertPasswordlessAsync(factory);
        var passphrase = " blåbær".PadRight(128);
        using var newResponse = await PostActivationAsync(visitor, newLink, passphrase);
        Assert.Equal(HttpStatusCode.Redirect, newResponse.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.Users.CountAsync(user => user.Email == StudentEmail));

        using var refused = await SubmitAccountAsync(admin, StudentEmail);
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        var html = await refused.Content.ReadAsStringAsync();
        Assert.Contains("This account already has a password.", html);
        Assert.DoesNotContain("id=\"setup-link\"", html);

        using var trimmed = await PostLoginAsync(visitor, StudentEmail, passphrase.Trim());
        Assert.Equal(HttpStatusCode.OK, trimmed.StatusCode);
        Assert.Contains("Unable to sign in.", await trimmed.Content.ReadAsStringAsync());
        using var login = await PostLoginAsync(visitor, StudentEmail, passphrase);
        Assert.Equal("/dashboard", login.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync("/dashboard")).StatusCode);
    }

    private static async Task<HttpClient> CreateAdminClientAsync(SecurityWebApplicationFactory factory)
    {
        await factory.CreateAdminAsync(AdminEmail, Password);
        return await SignedInAsync(factory, AdminEmail);
    }

    private static Task<HttpResponseMessage> SubmitAccountAsync(HttpClient admin, string email) =>
        FormAsync(admin, "/admin/accounts/create", new() { ["Email"] = email }, tokenPage: "/admin/accounts/create");

    private static async Task<Uri> IssueLinkAsync(HttpClient admin, string email)
    {
        using var response = await SubmitAccountAsync(admin, email);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return new Uri(Field(await response.Content.ReadAsStringAsync(), "setup-link"));
    }

    private static Uri BuildLink(string userId, string token) => new(QueryHelpers.AddQueryString(
        "https://localhost/account/activate", new Dictionary<string, string?>
        {
            ["userId"] = userId,
            ["token"] = token
        }));

    private static Task<HttpResponseMessage> PostActivationAsync(
        HttpClient client, Uri link, string password, string? confirmation = null, bool includeAntiforgery = true)
    {
        var fields = ResetForm(link, password);
        fields["ConfirmPassword"] = confirmation ?? password;
        return FormAsync(client, "/account/activate", fields, csrf: includeAntiforgery);
    }

    private static async Task AssertPasswordlessAsync(WebApplicationFactory<Program> factory, string email = StudentEmail)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var account = await users.FindByEmailAsync(email);
        Assert.NotNull(account);
        Assert.Equal(account.Email, account.UserName);
        Assert.False(await users.HasPasswordAsync(account));
        Assert.False(account.EmailConfirmed);
        Assert.Empty(await users.GetRolesAsync(account));
    }
}
