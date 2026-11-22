using System.ComponentModel.DataAnnotations;
using ITPE3200.Web.Features.Authentication;
using ITPE3200.Web.Features.Authentication.Setup;

namespace ITPE3200.UnitTests.Authentication;

public sealed class PasswordFormTests
{
    [Theory]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void Setup_and_link_forms_enforce_the_password_length_limit(int length, bool valid)
    {
        var password = new string('x', length);
        object[] forms =
        [
            new InitialAdminInput { Email = "admin@example.test", Password = password, ConfirmPassword = password },
            new PasswordLinkInput { UserId = "user", Token = "token", Password = password, ConfirmPassword = password }
        ];
        foreach (var form in forms)
        {
            var errors = new List<ValidationResult>();
            Assert.Equal(valid, Validator.TryValidateObject(form, new ValidationContext(form), errors, true));
            if (!valid)
                Assert.Equal(new[] { "ConfirmPassword", "Password" }, errors.SelectMany(error => error.MemberNames).Order());
        }
    }

    [Fact]
    public void A_link_form_requires_both_user_and_token()
    {
        var form = new PasswordLinkInput { Password = "a test passphrase", ConfirmPassword = "a test passphrase" };
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(form, new ValidationContext(form), errors, true);
        Assert.Equal(new[] { "Token", "UserId" }, errors.SelectMany(error => error.MemberNames).Order());
    }
}
