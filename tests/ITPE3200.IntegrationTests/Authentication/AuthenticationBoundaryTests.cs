using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class AuthenticationBoundaryTests
{
    private const string Email = "student@example.test";
    private const string Password = "A-valid-test-password-123!";

    [Fact]
    public async Task Anonymous_dashboard_request_redirects_to_login()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);

        using var response = await client.GetAsync("/dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/login", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task Front_page_login_page_and_stylesheet_are_public()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/account/login")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/css/site.css")).StatusCode);
    }

    [Fact]
    public async Task Confirmed_student_can_sign_in_and_open_dashboard()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);

        using var response = await PostLoginAsync(client, Email, Password);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/dashboard", response.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Wrong_password_does_not_create_a_session()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);

        using var response = await PostLoginAsync(client, Email, "incorrect-password");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Unable to sign in.", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Unknown_email_receives_the_same_generic_login_error()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);

        using var response = await PostLoginAsync(client, "unknown@example.test", Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Unable to sign in.", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Unconfirmed_account_cannot_sign_in()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password, emailConfirmed: false);

        using var response = await PostLoginAsync(client, Email, Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Unable to sign in.", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Repeated_wrong_passwords_lock_the_account()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failedResponse = await PostLoginAsync(client, Email, "incorrect-password");
            Assert.Equal(HttpStatusCode.OK, failedResponse.StatusCode);
        }

        using var response = await PostLoginAsync(client, Email, Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Unable to sign in.", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Login_without_antiforgery_token_is_rejected()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);
        using var loginPage = await client.GetAsync("/account/login");

        using var response = await client.PostAsync("/account/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = Email,
                ["Password"] = Password
            }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Anonymous_logout_request_redirects_to_login()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);

        using var response = await client.PostAsync(
            "/account/logout",
            new FormUrlEncodedContent(Array.Empty<KeyValuePair<string, string>>()));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/login", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);
        using var loginResponse = await PostLoginAsync(client, Email, Password);

        var dashboardHtml = await client.GetStringAsync("/dashboard");
        var token = ReadAntiforgeryToken(dashboardHtml);
        using var response = await client.PostAsync("/account/logout",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token
            }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Logout_without_antiforgery_token_is_rejected_and_session_remains()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);
        using var loginResponse = await PostLoginAsync(client, Email, Password);

        using var response = await client.PostAsync("/account/logout",
            new FormUrlEncodedContent(Array.Empty<KeyValuePair<string, string>>()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard")).StatusCode);
    }

    [Fact]
    public async Task External_return_url_is_not_used_after_login()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);

        using var response = await PostLoginAsync(client, Email, Password,
            "https://external.example.test/steal");

        Assert.Equal("/dashboard", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task No_public_registration_endpoint_is_mapped()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);
        using var loginResponse = await PostLoginAsync(client, Email, Password);

        using var response = await client.GetAsync("/account/register");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static HttpClient CreateClient(SecurityWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

    private static async Task<HttpResponseMessage> PostLoginAsync(
        HttpClient client, string email, string password, string? returnUrl = null)
    {
        var loginHtml = await client.GetStringAsync("/account/login");
        var token = ReadAntiforgeryToken(loginHtml);

        return await client.PostAsync("/account/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = password,
                ["ReturnUrl"] = returnUrl ?? "",
                ["__RequestVerificationToken"] = token
            }));
    }

    private static string ReadAntiforgeryToken(string html)
    {
        var input = Regex.Match(html,
            "<input[^>]*name=\"__RequestVerificationToken\"[^>]*>",
            RegexOptions.IgnoreCase);
        var value = Regex.Match(input.Value, "value=\"([^\"]+)\"");
        if (!value.Success)
            throw new InvalidOperationException("Antiforgery token was not rendered.");

        return WebUtility.HtmlDecode(value.Groups[1].Value);
    }
}
