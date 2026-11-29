using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

internal static class MvcAuthTestHelpers
{
    internal const string Admin = "admin@example.test";
    internal const string Student = "student@example.test";
    internal const string Password = "A-valid-test-password-123!";
    internal const string NewPassword = "Another-valid-password-456!";

    internal static async Task<HttpResponseMessage> FormAsync(
        HttpClient client, string path, Dictionary<string, string> fields, bool csrf = true,
        string tokenPage = "/account/login")
    {
        var form = new Dictionary<string, string>(fields);
        if (csrf)
            form["__RequestVerificationToken"] = ReadAntiforgeryToken(await client.GetStringAsync(tokenPage));
        return await client.PostAsync(path, new FormUrlEncodedContent(form));
    }

    internal static async Task<HttpClient> SignedInAsync(
        SecurityWebApplicationFactory factory, string email = Student)
    {
        var client = CreateClient(factory);
        using var response = await PostLoginAsync(client, email, Password);
        Assert.Equal("/dashboard", response.Headers.Location?.OriginalString);
        return client;
    }

    internal static async Task<Uri> ResetLinkAsync(HttpClient admin, string email = Student)
    {
        using var response = await FormAsync(admin, "/admin/accounts/reset", new() { ["Email"] = email });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return new Uri(Field(await response.Content.ReadAsStringAsync(), "setup-link"));
    }

    internal static Dictionary<string, string> ResetForm(Uri link, string password = NewPassword)
    {
        var query = QueryHelpers.ParseQuery(link.Query);
        return new()
        {
            ["UserId"] = query["userId"].ToString(), ["Token"] = query["token"].ToString(),
            ["Password"] = password, ["ConfirmPassword"] = password
        };
    }

    internal static string Field(string html, string id)
    {
        var input = Regex.Match(html, $"<input[^>]*id=\"{Regex.Escape(id)}\"[^>]*>").Value;
        var match = Regex.Match(input, "value=\"([^\"]*)\"");
        Assert.True(match.Success, $"Missing field {id}.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    internal static string[] Codes(string html) => WebUtility.HtmlDecode(
        Regex.Match(html, "<pre id=\"recovery-codes\">(.*?)</pre>", RegexOptions.Singleline).Groups[1].Value)
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    internal static async Task<(string Key, string[] Codes, string Html)> EnrollAsync(HttpClient client)
    {
        using var begin = await FormAsync(client, "/account/security/begin", new() { ["Password"] = Password });
        var html = await begin.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, begin.StatusCode);
        var key = QueryHelpers.ParseQuery(new Uri(Field(html, "setup-uri")).Query)["secret"].ToString();
        Assert.NotEmpty(key);
        using var enabled = await FormAsync(client, "/account/security/enable",
            new() { ["Password"] = Password, ["Code"] = Totp(key) });
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        var codes = Codes(await enabled.Content.ReadAsStringAsync());
        Assert.Equal(10, codes.Length);
        return (key, codes, html);
    }

    // Independent RFC 6238 test implementation: verify that standard authenticator codes work.
    internal static string Totp(string key)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var character in key)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(character);
            bits += 5;
            if (bits < 8) continue;
            bits -= 8;
            bytes.Add((byte)(buffer >> bits));
        }
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var hash = HMACSHA1.HashData(bytes.ToArray(), counter);
        var offset = hash[^1] & 15;
        return ((BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset, 4)) & int.MaxValue) % 1_000_000)
            .ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    internal static WebApplicationFactory<Program> WithClock(SecurityWebApplicationFactory original, AuthClock clock) =>
        original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Configure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, o => o.TimeProvider = clock);
            services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, o => o.TimeProvider = clock);
            services.Configure<SecurityStampValidatorOptions>(o => o.TimeProvider = clock);
        }));

    internal sealed class AuthClock : TimeProvider
    {
        private DateTimeOffset _now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        internal void Advance(TimeSpan duration) => _now += duration;
    }
}
