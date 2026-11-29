using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using static ITPE3200.IntegrationTests.Authentication.MvcAuthTestHelpers;
using static ITPE3200.IntegrationTests.Authentication.SecurityTestHelpers;

namespace ITPE3200.IntegrationTests.Authentication;

public sealed class PasswordLinkConcurrencyTests
{
    [Theory]
    [InlineData("/admin/accounts/create", "/account/activate")]
    [InlineData("/admin/accounts/reset", "/account/reset-password")]
    public async Task Racing_to_redeem_one_link_commits_only_the_winning_password(string issuePath, string redeemPath)
    {
        var directory = Directory.CreateTempSubdirectory("itpe-password-race-");
        try
        {
            await using var original = new SecurityWebApplicationFactory(Path.Combine(directory.FullName, "accounts.db"));
            await original.CreateAdminAsync(Admin, Password);
            if (redeemPath == "/account/reset-password")
                await original.CreateStudentAsync(Student, Password);
            await using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddSingleton<IPasswordValidator<IdentityUser>>(new ConcurrentPasswordValidator())));
            using var admin = CreateClient(factory);
            using var login = await PostLoginAsync(admin, Admin, Password);
            Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
            using var issued = await FormAsync(admin, issuePath, new() { ["Email"] = Student });
            Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
            var link = new Uri(Field(await issued.Content.ReadAsStringAsync(), "setup-link"));
            Assert.Equal(redeemPath, link.AbsolutePath);

            using var first = CreateClient(factory);
            using var second = CreateClient(factory);
            const string otherPassword = "A-different-redemption-password!";
            var firstRequest = FormAsync(first, redeemPath, ResetForm(link, NewPassword));
            var secondRequest = FormAsync(second, redeemPath, ResetForm(link, otherPassword));
            await Task.WhenAll(firstRequest, secondRequest);
            using var firstResponse = await firstRequest;
            using var secondResponse = await secondRequest;
            var firstWon = firstResponse.StatusCode == HttpStatusCode.Redirect;
            Assert.Equal(HttpStatusCode.Redirect, (firstWon ? firstResponse : secondResponse).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (firstWon ? secondResponse : firstResponse).StatusCode);
            using var scope = factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var account = (await users.FindByEmailAsync(Student))!;
            Assert.True(await users.CheckPasswordAsync(account, firstWon ? NewPassword : otherPassword));
            Assert.False(await users.CheckPasswordAsync(account, firstWon ? otherPassword : NewPassword));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class ConcurrentPasswordValidator : IPasswordValidator<IdentityUser>
    {
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;

        public async Task<IdentityResult> ValidateAsync(UserManager<IdentityUser> manager, IdentityUser user, string? password)
        {
            if (user.Email != Student)
                return IdentityResult.Success;
            if (Interlocked.Increment(ref _arrivals) == 2)
                _bothArrived.SetResult();
            await _bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
            return IdentityResult.Success;
        }
    }
}
