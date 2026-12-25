using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Validators;

namespace ParkEase.Auth.Tests;

[TestFixture]
public class PasswordLengthTests
{
    [TestCase("Aa1", 69, true)]
    [TestCase("Aa1", 70, false)]
    [TestCase("Aa1é", 68, false)] // é takes two bytes
    public void APassword_IsAtMost72Bytes(string start, int more, bool valid)
    {
        var password = start + new string('x', more);
        var request = new RegisterDriverRequest("Test Driver", "t@example.test", password, "9876543210");

        Assert.That(new RegisterDriverRequestValidator().Validate(request).IsValid, Is.EqualTo(valid));
    }
}
