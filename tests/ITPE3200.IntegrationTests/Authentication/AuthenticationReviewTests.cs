using System.Net;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class AuthenticationReviewTests
{
    private const string Email = "student@example.test";
    private const string Password = "A-valid-test-password-123!";

    [Fact]
    public async Task Anonymous_MVC_actions_are_exactly_the_reviewed_set()
    {
        await using var factory = new SecurityWebApplicationFactory();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>();
        var anonymousActions = endpoints.Endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>())
            .OfType<ControllerActionDescriptor>()
            .Select(action => $"{action.ControllerName}.{action.ActionName}")
            .Distinct()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(new[]
        {
            "Account.Login", "Account.TwoFactor", "Activation.Index", "Home.Error",
            "Home.Index", "Home.Privacy", "Password.Reset", "Setup.Index"
        }, anonymousActions);
    }

    [Fact]
    public async Task New_MVC_endpoint_without_an_authorize_attribute_still_requires_login()
    {
        await using var original = new SecurityWebApplicationFactory();
        await original.CreateStudentAsync(Email, Password);
        await using var factory = original.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddControllersWithViews()
                    .AddApplicationPart(typeof(AuthenticationFallbackProbeController).Assembly)));
        using var client = CreateClient(factory);

        using var visitor = await client.GetAsync("/_security-test/protected");
        Assert.Equal(HttpStatusCode.Redirect, visitor.StatusCode);
        Assert.Equal("/account/login", visitor.Headers.Location?.AbsolutePath);

        using var login = await PostLoginAsync(client, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        using var student = await client.GetAsync("/_security-test/protected");
        Assert.Equal(HttpStatusCode.OK, student.StatusCode);
        Assert.Equal("Authenticated endpoint reached.", await student.Content.ReadAsStringAsync());
        AssertSensitiveHeaders(student);
    }

    [Theory]
    [InlineData("/account/login", HttpStatusCode.OK)]
    [InlineData("/setup", HttpStatusCode.OK)]
    [InlineData("/account/activate?userId=missing&token=secret-test-token", HttpStatusCode.BadRequest)]
    [InlineData("/dashboard", HttpStatusCode.Redirect)]
    [InlineData("/admin/accounts/create", HttpStatusCode.Redirect)]
    public async Task MVC_pages_and_login_redirects_have_sensitive_response_headers(
        string path, HttpStatusCode status)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        using var response = await client.GetAsync(path);

        Assert.Equal(status, response.StatusCode);
        AssertSensitiveHeaders(response);
    }

    [Theory]
    [InlineData("/account/login")]
    [InlineData("/setup")]
    [InlineData("/account/activate")]
    public async Task Antiforgery_rejections_have_sensitive_response_headers(string path)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        using var response = await client.PostAsync(path,
            new FormUrlEncodedContent(Array.Empty<KeyValuePair<string, string>>()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertSensitiveHeaders(response);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task Rate_limited_activation_has_sensitive_headers_and_does_not_echo_the_token(
        string method)
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        for (var request = 0; request < 30; request++)
        {
            using var accepted = await client.GetAsync("/account/login");
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        }

        const string token = "secret-test-token-never-echo";
        using var message = new HttpRequestMessage(new HttpMethod(method),
            $"/account/activate?userId=missing&token={token}");
        if (method == "POST")
            message.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["UserId"] = "missing", ["Token"] = token, ["Password"] = Password
            });
        using var response = await client.SendAsync(message);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        AssertSensitiveHeaders(response);
        Assert.DoesNotContain(token, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Antiforgery_cookie_is_secure_http_only_and_strict()
    {
        await using var factory = new SecurityWebApplicationFactory();
        using var client = CreateClient(factory);
        using var response = await client.GetAsync("/account/login");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var options = factory.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;
        var cookie = SetCookieHeaderValue.ParseList(response.Headers.GetValues("Set-Cookie").ToList())
            .Single(value => value.Name.ToString() == options.Cookie.Name);

        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(SameSiteMode.Strict, cookie.SameSite);
    }

    [Fact]
    public async Task Failed_initial_setup_does_not_echo_the_password_or_operator_key()
    {
        const string configuredKey = "test-configured-operator-key";
        const string submittedKey = "test-wrong-operator-key";
        await using var factory = new SecurityWebApplicationFactory(
            environment: "Production", setupKey: configuredKey);
        await factory.InitializeDatabaseAsync();
        using var client = CreateClient(factory);
        var setupPage = await client.GetStringAsync("/setup");
        using var response = await client.PostAsync("/setup",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = Email,
                ["Password"] = Password,
                ["ConfirmPassword"] = Password,
                ["SetupKey"] = submittedKey,
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(setupPage)
            }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Unable to complete setup.", html);
        Assert.DoesNotContain(Password, html);
        Assert.DoesNotContain(submittedKey, html);
        Assert.DoesNotContain(configuredKey, html);
    }

    [Theory]
    [InlineData("//external.example.test/steal")]
    [InlineData("/\\external.example.test/steal")]
    public async Task Disguised_external_return_urls_do_not_redirect_away(string returnUrl)
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Email, Password);
        using var client = CreateClient(factory);
        using var response = await PostLoginAsync(client, Email, Password, returnUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/dashboard", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Valid_local_return_url_is_preserved()
    {
        const string returnUrl = "/Home/Privacy?source=login";
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Email, Password);
        using var client = CreateClient(factory);
        using var response = await PostLoginAsync(client, Email, Password, returnUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(returnUrl, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Closed_initial_setup_still_has_sensitive_response_headers()
    {
        await using var factory = new SecurityWebApplicationFactory();
        await factory.CreateStudentAsync(Email, Password);
        using var client = CreateClient(factory);
        using var response = await client.GetAsync("/setup");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertSensitiveHeaders(response);
    }

    [Fact]
    public async Task Public_static_assets_keep_their_cache_policy()
    {
        await using var factory = new SecurityWebApplicationFactory(environment: "Production");
        using var client = CreateClient(factory);
        using var response = await client.GetAsync("/css/site.css");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.CacheControl?.NoStore == true);
    }

    [Fact]
    public async Task Production_exception_returns_a_generic_response_with_sensitive_headers()
    {
        await using var original = new SecurityWebApplicationFactory(environment: "Production");
        await using var factory = original.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddControllersWithViews()
                    .AddApplicationPart(typeof(AuthenticationFallbackProbeController).Assembly)));
        using var client = CreateClient(factory);
        using var response = await client.GetAsync("/_security-test/failure");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        AssertSensitiveHeaders(response);
        var html = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private-test-exception-details", html);
        Assert.DoesNotContain(nameof(InvalidOperationException), html);
        Assert.DoesNotContain(nameof(AuthenticationFallbackProbeController), html);
    }

    private static void AssertSensitiveHeaders(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("Referrer-Policy", out var policies));
        Assert.Equal("no-referrer", Assert.Single(policies));
        Assert.True(response.Headers.CacheControl?.NoStore == true);
    }
}

// Registered only in the fallback-policy test, never in the real app.
[Route("_security-test/protected")]
public sealed class AuthenticationFallbackProbeController : Controller
{
    [HttpGet]
    [ResponseCache(Duration = 60)] // Deliberately unsafe request: the central MVC policy must win.
    public IActionResult Index() => Content("Authenticated endpoint reached.");

    [AllowAnonymous]
    [HttpGet("/_security-test/failure")]
    public IActionResult Failure() => throw new InvalidOperationException("private-test-exception-details");
}
