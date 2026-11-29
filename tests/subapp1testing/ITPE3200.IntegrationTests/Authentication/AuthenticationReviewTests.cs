using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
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
            .Where(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
            .Select(endpoint =>
            {
                var action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()!;
                var verbs = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods;
                return $"{action.ControllerName}.{action.ActionName} {string.Join(",", verbs ?? ["*"])}";
            })
            .Distinct()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(new[]
        {
            "Account.Login GET", "Account.Login POST", "Account.TwoFactor GET", "Account.TwoFactor POST",
            "Activation.Index GET", "Activation.Index POST", "Home.Error *", "Home.Index *", "Home.Privacy *",
            "Password.Reset GET", "Password.Reset POST", "Setup.Index GET", "Setup.Index POST"
        }, anonymousActions);
        using var student = CreateClient(factory);
        await factory.CreateStudentAsync(Email, Password);
        using var login = await PostLoginAsync(student, Email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        using var registration = await student.GetAsync("/account/register");
        Assert.Equal(HttpStatusCode.NotFound, registration.StatusCode);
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

        using var login = await PostLoginAsync(client, Email, Password, "/Home/Privacy?source=login");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/Home/Privacy?source=login", login.Headers.Location?.OriginalString);
        using var student = await client.GetAsync("/_security-test/protected");
        Assert.Equal(HttpStatusCode.OK, student.StatusCode);
        Assert.Equal("Authenticated endpoint reached.", await student.Content.ReadAsStringAsync());
        AssertSensitiveHeaders(student);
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
