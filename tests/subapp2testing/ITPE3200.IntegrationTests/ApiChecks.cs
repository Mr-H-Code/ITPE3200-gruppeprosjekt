using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ITPE3200.Api.DTOs;
using Microsoft.AspNetCore.WebUtilities;
using Subapp2.Testing;

namespace Subapp2.IntegrationTests;

internal static class ApiChecks
{
    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        using (response)
        {
            Assert.True(response.StatusCode == status,
                $"Expected {(int)status}, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            return (await response.Content.ReadFromJsonAsync<T>())!;
        }
    }

    public static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await ReadAsync<JsonElement>(response, status);
        Assert.Equal((int)status, body.GetProperty("status").GetInt32());
        Assert.Equal(code, body.GetProperty("code").GetString());
    }

    public static ActivateStudentDto LinkInput(string url, string password = ApiApplication.Password)
    {
        var uri = new Uri(url);
        Assert.Empty(uri.Query);
        Assert.StartsWith("#", uri.Fragment);
        var query = QueryHelpers.ParseQuery(uri.Fragment[1..]);
        return new ActivateStudentDto
        {
            UserId = query["userId"].ToString(), Token = query["token"].ToString(),
            Password = password, ConfirmPassword = password
        };
    }
}
