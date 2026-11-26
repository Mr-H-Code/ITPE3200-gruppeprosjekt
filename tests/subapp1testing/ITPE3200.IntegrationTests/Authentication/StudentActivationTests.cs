using System.Net;
using System.Text.RegularExpressions;
using ITPE3200.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
    public async Task Admin_receives_a_private_link_using_the_configured_origin()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        admin.DefaultRequestHeaders.Host = "attacker.example.test";

        using var response = await SubmitAccountAsync(admin, StudentEmail);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        var link = ReadSetupLink(await response.Content.ReadAsStringAsync());
        Assert.Equal("https://localhost", link.GetLeftPart(UriPartial.Authority));
        Assert.Equal("/account/activate", link.AbsolutePath);

        using var scope = factory.Services.CreateScope();
        var options = scope.ServiceProvider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<DataProtectionTokenProviderOptions>>();
        Assert.Equal(TimeSpan.FromHours(1), options.Value.TokenLifespan);
    }

    [Fact]
    public async Task Student_sets_their_own_password_then_signs_in_as_a_standard_account()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        var link = await IssueLinkAsync(admin, StudentEmail);
        using var student = CreateClient(factory);

        using var page = await student.GetAsync(link.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.True(page.Headers.CacheControl?.NoStore);
        Assert.Equal("no-referrer", page.Headers.GetValues("Referrer-Policy").Single());
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var account = await users.FindByEmailAsync(StudentEmail);
            Assert.NotNull(account);
            Assert.False(await users.HasPasswordAsync(account));
        }

        using var response = await PostActivationAsync(student, link, Password);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/login", response.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await student.GetAsync("/dashboard")).StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var account = await users.FindByEmailAsync(StudentEmail);
            Assert.NotNull(account);
            Assert.True(await users.CheckPasswordAsync(account, Password));
            Assert.False(account.EmailConfirmed);
            Assert.Empty(await users.GetRolesAsync(account));
        }

        using var login = await PostLoginAsync(student, StudentEmail, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/dashboard")).StatusCode);
    }

    [Theory]
    [InlineData("unknown-user", "not-a-token")]
    [InlineData("existing-user", "not-a-token")]
    public async Task Missing_unknown_or_malformed_links_receive_the_same_error(
        string userId, string token)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        var issuedLink = await IssueLinkAsync(admin, StudentEmail);
        if (userId == "existing-user")
            userId = QueryHelpers.ParseQuery(issuedLink.Query)["userId"].ToString();
        var invalidLink = BuildLink(userId, token);
        using var visitor = CreateClient(factory);

        using var page = await visitor.GetAsync(invalidLink.PathAndQuery);
        Assert.Equal(HttpStatusCode.BadRequest, page.StatusCode);
        Assert.Contains(InvalidLinkMessage, await page.Content.ReadAsStringAsync());
        using var response = await PostActivationAsync(visitor, invalidLink, Password);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(InvalidLinkMessage, await response.Content.ReadAsStringAsync());
        await AssertPasswordlessAsync(factory);
    }

    [Fact]
    public async Task A_token_for_one_student_cannot_activate_another_student()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        var firstLink = await IssueLinkAsync(admin, StudentEmail);
        var secondLink = await IssueLinkAsync(admin, "second@example.test");
        var firstQuery = QueryHelpers.ParseQuery(firstLink.Query);
        var secondQuery = QueryHelpers.ParseQuery(secondLink.Query);
        var tamperedLink = BuildLink(secondQuery["userId"].ToString(), firstQuery["token"].ToString());
        using var visitor = CreateClient(factory);

        using var response = await PostActivationAsync(visitor, tamperedLink, Password);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(InvalidLinkMessage, await response.Content.ReadAsStringAsync());
        await AssertPasswordlessAsync(factory);
        await AssertPasswordlessAsync(factory, "second@example.test");
    }

    [Fact]
    public async Task A_used_link_cannot_change_the_password()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        var link = await IssueLinkAsync(admin, StudentEmail);
        using var visitor = CreateClient(factory);
        using var first = await PostActivationAsync(visitor, link, Password);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);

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
    public async Task Invalid_password_input_does_not_consume_the_link()
    {
        const string password = Password;
        const string confirmation = "different-password";
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        var link = await IssueLinkAsync(admin, StudentEmail);
        using var visitor = CreateClient(factory);

        using var failed = await PostActivationAsync(visitor, link, password, confirmation);
        Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
        await AssertPasswordlessAsync(factory);
        using var retry = await PostActivationAsync(visitor, link, Password);
        Assert.Equal(HttpStatusCode.Redirect, retry.StatusCode);
    }

    [Fact]
    public async Task Activation_requires_a_valid_antiforgery_token()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        var link = await IssueLinkAsync(admin, StudentEmail);
        using var visitor = CreateClient(factory);

        using var response = await PostActivationAsync(visitor, link, Password, includeAntiforgery: false);
        AssertSensitiveHeaders(response);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertPasswordlessAsync(factory);
    }

    [Fact]
    public async Task Reissuing_a_link_invalidates_the_old_link_and_keeps_the_same_account()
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
        using var newResponse = await PostActivationAsync(visitor, newLink, Password);
        Assert.Equal(HttpStatusCode.Redirect, newResponse.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.Users.CountAsync(user => user.Email == StudentEmail));
    }

    [Fact]
    public async Task Admin_cannot_issue_an_activation_link_for_an_active_account()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var admin = await CreateAdminClientAsync(factory);
        await factory.CreateStudentAsync(StudentEmail, Password);

        using var response = await SubmitAccountAsync(admin, StudentEmail);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("This account already has a password.", html);
        Assert.DoesNotContain("id=\"setup-link\"", html);
        using var visitor = CreateClient(factory);
        using var login = await PostLoginAsync(visitor, StudentEmail, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
    }

    [Fact]
    public async Task Concurrent_redemptions_commit_exactly_one_password()
    {
        var directory = Directory.CreateTempSubdirectory("itpe3200-activation-");
        try
        {
            await using var original = new SecurityWebApplicationFactory(
                Path.Combine(directory.FullName, "security.db"));
            await original.CreateAdminAsync(AdminEmail, Password);
            await using var factory = original.WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                    services.AddSingleton<IPasswordValidator<IdentityUser>>(new ConcurrentPasswordValidator())));
            using var admin = CreateClient(factory);
            using var login = await PostLoginAsync(admin, AdminEmail, Password);
            Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
            var link = await IssueLinkAsync(admin, StudentEmail);
            using var first = CreateClient(factory);
            using var second = CreateClient(factory);

            var responses = await Task.WhenAll(
                PostActivationAsync(first, link, Password),
                PostActivationAsync(second, link, OtherPassword));
            try
            {
                Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Redirect);
                Assert.Single(responses, response => response.StatusCode == HttpStatusCode.BadRequest);
                var winningPassword = responses[0].StatusCode == HttpStatusCode.Redirect ? Password : OtherPassword;
                var losingPassword = winningPassword == Password ? OtherPassword : Password;
                using var scope = factory.Services.CreateScope();
                var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
                var account = await users.FindByEmailAsync(StudentEmail);
                Assert.NotNull(account);
                Assert.True(await users.CheckPasswordAsync(account, winningPassword));
                Assert.False(await users.CheckPasswordAsync(account, losingPassword));
            }
            finally
            {
                foreach (var response in responses)
                    response.Dispose();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task<HttpClient> CreateAdminClientAsync(SecurityWebApplicationFactory factory)
    {
        await factory.CreateAdminAsync(AdminEmail, Password);
        var client = CreateClient(factory);
        using var login = await PostLoginAsync(client, AdminEmail, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }

    private static async Task<HttpResponseMessage> SubmitAccountAsync(HttpClient admin, string email)
    {
        var html = await admin.GetStringAsync("/admin/accounts/create");
        return await admin.PostAsync("/admin/accounts/create",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(html)
            }));
    }

    private static async Task<Uri> IssueLinkAsync(HttpClient admin, string email)
    {
        using var response = await SubmitAccountAsync(admin, email);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ReadSetupLink(await response.Content.ReadAsStringAsync());
    }

    private static Uri ReadSetupLink(string html)
    {
        var input = Regex.Match(html, "<input[^>]*id=\"setup-link\"[^>]*>");
        var value = Regex.Match(input.Value, "value=\"([^\"]+)\"");
        Assert.True(value.Success, "The admin page should render a setup link.");
        return new Uri(WebUtility.HtmlDecode(value.Groups[1].Value));
    }

    private static Uri BuildLink(string userId, string token) => new(QueryHelpers.AddQueryString(
        "https://localhost/account/activate", new Dictionary<string, string?>
        {
            ["userId"] = userId,
            ["token"] = token
        }));

    private static async Task<HttpResponseMessage> PostActivationAsync(
        HttpClient client, Uri link, string password, string? confirmation = null, bool includeAntiforgery = true)
    {
        var query = QueryHelpers.ParseQuery(link.Query);
        var form = new Dictionary<string, string>
        {
            ["UserId"] = query["userId"].ToString(),
            ["Token"] = query["token"].ToString(),
            ["Password"] = password,
            ["ConfirmPassword"] = confirmation ?? password
        };
        if (includeAntiforgery)
            form["__RequestVerificationToken"] = ReadAntiforgeryToken(
                await client.GetStringAsync("/account/login"));
        return await client.PostAsync("/account/activate", new FormUrlEncodedContent(form));
    }

    private static async Task AssertPasswordlessAsync(WebApplicationFactory<Program> factory, string email = StudentEmail)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var account = await users.FindByEmailAsync(email);
        Assert.NotNull(account);
        Assert.False(await users.HasPasswordAsync(account));
        Assert.False(account.EmailConfirmed);
        Assert.Empty(await users.GetRolesAsync(account));
    }

    private sealed class ConcurrentPasswordValidator : IPasswordValidator<IdentityUser>
    {
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;

        public async Task<IdentityResult> ValidateAsync(UserManager<IdentityUser> manager, IdentityUser user, string? password)
        {
            if (user.Email != StudentEmail)
                return IdentityResult.Success;
            if (Interlocked.Increment(ref _arrivals) == 2)
                _bothArrived.SetResult();
            await _bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
            return IdentityResult.Success;
        }
    }
}
