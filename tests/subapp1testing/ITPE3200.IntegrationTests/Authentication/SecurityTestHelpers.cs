using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ITPE3200.IntegrationTests.Authentication;

internal static class SecurityTestHelpers
{
    internal static void AssertSensitiveHeaders(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("Referrer-Policy", out var policies));
        Assert.Equal("no-referrer", Assert.Single(policies));
        Assert.True(response.Headers.CacheControl?.NoStore == true);
    }

    internal static HttpClient CreateClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

    internal static async Task<HttpResponseMessage> PostLoginAsync(
        HttpClient client, string email, string password, string? returnUrl = null)
    {
        var loginHtml = await client.GetStringAsync("/account/login");
        return await client.PostAsync("/account/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = password,
                ["ReturnUrl"] = returnUrl ?? "",
                ["__RequestVerificationToken"] = ReadAntiforgeryToken(loginHtml)
            }));
    }

    internal static string ReadAntiforgeryToken(string html)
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
