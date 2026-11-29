using System.Net;
using System.Net.Http.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ITPE3200.Api.DTOs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Subapp2.Testing;
using static Subapp2.IntegrationTests.ApiChecks;

namespace Subapp2.IntegrationTests;

public sealed class AccountTests
{
    [Fact]
    public async Task Runtime_configuration_changes_keep_issued_tokens_usable_until_restart()
    {
        await using var app = await ApiApplication.StartAsync();
        var configuration = app.Services.GetRequiredService<IConfiguration>();
        configuration["Jwt:Issuer"] = "next-process-issuer";
        using var student = await app.SignedInAsync(ApiApplication.Student);
        using var me = await student.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Setup_requires_the_operator_key_and_stays_closed_if_the_admin_is_deleted()
    {
        await using var app = await ApiApplication.StartAsync(accounts: false, environment: "Production");
        using var visitor = app.Anonymous();
        var configuration = app.Services.GetRequiredService<IConfiguration>();
        configuration["InitialSetup:Key"] = null;
        var input = new InitialAdminDto
        {
            Email = ApiApplication.Admin, Password = ApiApplication.Password,
            ConfirmPassword = ApiApplication.Password
        };
        Assert.Equal(new SetupStatusDto(false, true), await visitor.GetFromJsonAsync<SetupStatusDto>("/api/setup"));
        await ProblemAsync(await visitor.PostAsJsonAsync("/api/setup", input), HttpStatusCode.NotFound, "not_found");
        configuration["InitialSetup:Key"] = ApiApplication.SetupKey;
        Assert.Equal(new SetupStatusDto(true, true), await visitor.GetFromJsonAsync<SetupStatusDto>("/api/setup"));
        await ProblemAsync(await visitor.PostAsJsonAsync("/api/setup", input), HttpStatusCode.BadRequest, "invalid_setup");
        await ProblemAsync(await visitor.PostAsJsonAsync("/api/setup", input with { SetupKey = "wrong" }),
            HttpStatusCode.BadRequest, "invalid_setup");
        await app.WithDatabaseAsync(async db => Assert.Empty(await db.Users.ToListAsync()));
        using var created = await visitor.PostAsJsonAsync("/api/setup", input with { SetupKey = ApiApplication.SetupKey });
        Assert.Equal(HttpStatusCode.NoContent, created.StatusCode);
        using var admin = await app.SignedInAsync(ApiApplication.Admin);
        Assert.Contains("Admin", (await admin.GetFromJsonAsync<CurrentUserDto>("/api/auth/me"))!.Roles);
        await app.ChangeUserAsync(ApiApplication.Admin, async (users, user) =>
            Assert.True((await users.DeleteAsync(user)).Succeeded));
        Assert.False((await visitor.GetFromJsonAsync<SetupStatusDto>("/api/setup"))!.Available);
        await ProblemAsync(await visitor.PostAsJsonAsync("/api/setup", input with { SetupKey = ApiApplication.SetupKey }),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task The_API_uses_bearer_credentials_and_current_roles()
    {
        await using var app = await ApiApplication.StartAsync();
        using var visitor = app.Anonymous();
        foreach (var path in new[] { "/api/rooms", "/api/bookings", "/api/sessions/mine", "/api/admin/students" })
        {
            using var response = await visitor.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Null(response.Headers.Location);
        }
        var loginUrl = "/api/auth/login";
        var wrong = await ReadAsync<JsonElement>(await visitor.PostAsJsonAsync(loginUrl,
            new { email = ApiApplication.Student, password = "wrong" }), HttpStatusCode.Unauthorized);
        var unknown = await ReadAsync<JsonElement>(await visitor.PostAsJsonAsync(loginUrl,
            new { email = "unknown@example.test", password = "wrong" }), HttpStatusCode.Unauthorized);
        Assert.Equal(wrong.GetProperty("title").GetString(), unknown.GetProperty("title").GetString());

        using var admin = await app.SignedInAsync(ApiApplication.Admin);
        using var allowed = await admin.GetAsync("/api/admin/students");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await app.ChangeUserAsync(ApiApplication.Admin, async (users, user) =>
            Assert.True((await users.RemoveFromRoleAsync(user, "Admin")).Succeeded));
        using var forbidden = await admin.GetAsync("/api/admin/students");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var me = (await admin.GetFromJsonAsync<CurrentUserDto>("/api/auth/me"))!;
        Assert.Equal(ApiApplication.Admin, me.Email);
        Assert.Empty(me.Roles);
    }

    [Fact]
    public async Task Authentication_budget_is_shared_and_blocks_setup_before_it_writes()
    {
        await using var app = await ApiApplication.StartAsync(accounts: false);
        using var visitor = app.Anonymous();
        for (var attempt = 0; attempt < 15; attempt++)
        {
            using var status = await visitor.GetAsync("/api/setup");
            Assert.Equal(HttpStatusCode.OK, status.StatusCode);
            using var rejected = await visitor.PostAsJsonAsync("/api/auth/login",
                new { email = "unknown@example.test", password = "wrong" });
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        }
        using var limited = await visitor.PostAsJsonAsync("/api/setup", new InitialAdminDto
        {
            Email = ApiApplication.Admin, Password = ApiApplication.Password,
            ConfirmPassword = ApiApplication.Password, SetupKey = ApiApplication.SetupKey
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        await app.WithDatabaseAsync(async db => Assert.Empty(await db.Users.ToListAsync()));
    }

    [Fact]
    public async Task CORS_only_grants_the_configured_frontend_origin()
    {
        await using var app = await ApiApplication.StartAsync(accounts: false);
        using var visitor = app.Anonymous();
        foreach (var origin in new[] { ApiApplication.FrontendOrigin, "https://untrusted.example.test" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, "/api/rooms");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "GET");
            request.Headers.Add("Access-Control-Request-Headers", "authorization");
            using var response = await visitor.SendAsync(request);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            if (origin == ApiApplication.FrontendOrigin)
                Assert.Equal(origin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
            else
                Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        }
    }

    [Theory]
    [InlineData("expiry")]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("signature")]
    public async Task Invalid_bearer_credentials_are_rejected(string defect)
    {
        await using var app = await ApiApplication.StartAsync();
        var claims = new List<Claim>();
        await app.ChangeUserAsync(ApiApplication.Student, (_, user) =>
        {
            claims.Add(new Claim("sub", user.Id));
            claims.Add(new Claim("email", user.Email!));
            claims.Add(new Claim("security_stamp", user.SecurityStamp!));
            return Task.CompletedTask;
        });
        var now = DateTime.UtcNow;
        var key = defect == "signature" ? "another-test-signing-key-at-least-32-bytes" : ApiApplication.JwtKey;
        var token = new JwtSecurityToken(
            defect == "issuer" ? "wrong" : ApiApplication.Issuer,
            defect == "audience" ? "wrong" : ApiApplication.Audience,
            claims, now.AddHours(-1), defect == "expiry" ? now.AddMinutes(-1) : now.AddMinutes(1),
            new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256));
        using var visitor = app.Anonymous();
        visitor.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            new JwtSecurityTokenHandler().WriteToken(token));
        using var response = await visitor.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Enabling_2FA_rejects_existing_tokens_and_password_only_sign_in()
    {
        await using var app = await ApiApplication.StartAsync();
        using var student = await app.SignedInAsync(ApiApplication.Student);
        await app.ChangeUserAsync(ApiApplication.Student, async (users, user) =>
            Assert.True((await users.SetTwoFactorEnabledAsync(user, true)).Succeeded));
        using var expiredSession = await student.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, expiredSession.StatusCode);
        using var visitor = app.Anonymous();
        var failure = await ReadAsync<JsonElement>(await visitor.PostAsJsonAsync("/api/auth/login",
            new { email = ApiApplication.Student, password = ApiApplication.Password }), HttpStatusCode.Unauthorized);
        Assert.False(failure.TryGetProperty("token", out _));
    }

    [Fact]
    public async Task Replacement_invitation_revokes_old_link_and_only_activates_a_standard_account()
    {
        await using var app = await ApiApplication.StartAsync();
        using var admin = await app.SignedInAsync(ApiApplication.Admin);
        using var visitor = app.Anonymous();
        const string email = "invited@subapp2.example.test";
        const string invites = "/api/admin/students";
        admin.DefaultRequestHeaders.Host = "untrusted.example.test";
        var first = await ReadAsync<StudentActivationDto>(await admin.PostAsJsonAsync(invites,
            new { email, roles = new[] { "Admin" }, password = ApiApplication.Password }));
        Assert.Equal(ApiApplication.FrontendOrigin, new Uri(first.ActivationUrl).GetLeftPart(UriPartial.Authority));
        await app.ChangeUserAsync(email, async (users, user) =>
        {
            Assert.False(await users.HasPasswordAsync(user));
            Assert.Empty(await users.GetRolesAsync(user));
        });
        var replacement = await ReadAsync<StudentActivationDto>(await admin.PostAsJsonAsync(invites, new { email }));
        Assert.Equal(first.UserId, replacement.UserId);
        const string activate = "/api/auth/activate";
        await ProblemAsync(await visitor.PostAsJsonAsync(activate, LinkInput(first.ActivationUrl)),
            HttpStatusCode.BadRequest, "invalid_activation");
        using var activated = await visitor.PostAsJsonAsync(activate, LinkInput(replacement.ActivationUrl));
        Assert.Equal(HttpStatusCode.NoContent, activated.StatusCode);
        await ProblemAsync(await visitor.PostAsJsonAsync(activate, LinkInput(replacement.ActivationUrl)),
            HttpStatusCode.BadRequest, "invalid_activation");
        using var student = await app.SignedInAsync(email);
        Assert.Empty((await student.GetFromJsonAsync<CurrentUserDto>("/api/auth/me"))!.Roles);
    }

    [Fact]
    public async Task Reset_links_are_admin_only_and_replacement_revokes_the_old_link_and_session()
    {
        await using var app = await ApiApplication.StartAsync();
        using var admin = await app.SignedInAsync(ApiApplication.Admin);
        using var student = await app.SignedInAsync(ApiApplication.Student);
        using var visitor = app.Anonymous();
        var me = (await student.GetFromJsonAsync<CurrentUserDto>("/api/auth/me"))!;
        var issue = $"/api/admin/students/{me.UserId}/reset-link";
        using var forbidden = await student.PostAsync(issue, null);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var first = await ReadAsync<StudentActivationDto>(await admin.PostAsync(issue, null));
        Assert.Equal("/reset-password", new Uri(first.ActivationUrl).AbsolutePath);
        using var revoked = await student.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        var replacement = await ReadAsync<StudentActivationDto>(await admin.PostAsync(issue, null));
        const string reset = "/api/auth/reset-password";
        const string password = "replacement test passphrase";
        await ProblemAsync(await visitor.PostAsJsonAsync(reset, LinkInput(first.ActivationUrl, password)),
            HttpStatusCode.BadRequest, "invalid_reset");
        using var redeemed = await visitor.PostAsJsonAsync(reset, LinkInput(replacement.ActivationUrl, password));
        Assert.Equal(HttpStatusCode.NoContent, redeemed.StatusCode);
        await ProblemAsync(await visitor.PostAsJsonAsync(reset, LinkInput(replacement.ActivationUrl, password)),
            HttpStatusCode.BadRequest, "invalid_reset");
        using var oldLogin = await visitor.PostAsJsonAsync("/api/auth/login",
            new { email = ApiApplication.Student, password = ApiApplication.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        using var fresh = await app.SignedInAsync(ApiApplication.Student, password);
        Assert.Equal(me.UserId, (await fresh.GetFromJsonAsync<CurrentUserDto>("/api/auth/me"))!.UserId);
    }

    [Fact]
    public async Task Suspension_ends_access_and_reactivation_requires_a_fresh_login()
    {
        await using var app = await ApiApplication.StartAsync();
        using var admin = await app.SignedInAsync(ApiApplication.Admin);
        using var student = await app.SignedInAsync(ApiApplication.Student);
        using var visitor = app.Anonymous();
        var me = (await student.GetFromJsonAsync<CurrentUserDto>("/api/auth/me"))!;
        var manage = $"/api/admin/students/{me.UserId}";
        var adminId = (await admin.GetFromJsonAsync<CurrentUserDto>("/api/auth/me"))!.UserId;
        await ProblemAsync(await admin.PostAsync($"/api/admin/students/{adminId}/suspend", null),
            HttpStatusCode.NotFound, "not_found");
        using var suspended = await admin.PostAsync(manage + "/suspend", null);
        Assert.Equal(HttpStatusCode.NoContent, suspended.StatusCode);
        var students = (await admin.GetFromJsonAsync<StudentAccountDto[]>("/api/admin/students"))!;
        Assert.True(Assert.Single(students, entry => entry.UserId == me.UserId).Suspended);
        using var login = await visitor.PostAsJsonAsync("/api/auth/login",
            new { email = ApiApplication.Student, password = ApiApplication.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        using var invalid = await student.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        using var reactivated = await admin.PostAsync(manage + "/reactivate", null);
        Assert.Equal(HttpStatusCode.NoContent, reactivated.StatusCode);
        using var stillInvalid = await student.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, stillInvalid.StatusCode);
        using var fresh = await app.SignedInAsync(ApiApplication.Student);
        Assert.Equal(me.UserId, (await fresh.GetFromJsonAsync<CurrentUserDto>("/api/auth/me"))!.UserId);
    }
}
