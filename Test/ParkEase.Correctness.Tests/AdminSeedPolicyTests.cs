using Microsoft.Extensions.Configuration;
using ParkEase.Auth.API.Seeding;

namespace ParkEase.Correctness.Tests;

[TestFixture]
public class AdminSeedPolicyTests
{
    private static IConfiguration Config(string? email = null, string? password = null)
    {
        var values = new Dictionary<string, string?>();
        if (email is not null)    values["AdminSeed:Email"]    = email;
        if (password is not null) values["AdminSeed:Password"] = password;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Test]
    public void Development_WithoutPassword_SkipsSeeding() =>
        Assert.That(AdminSeedPolicy.Resolve(Config(), isDevelopment: true), Is.Null);

    [Test]
    public void Development_WithPassword_UsesTheConfiguredEmailAndPassword()
    {
        var seed = AdminSeedPolicy.Resolve(Config("boss@example.com", "Local@123"), isDevelopment: true);

        Assert.Multiple(() =>
        {
            Assert.That(seed!.Email, Is.EqualTo("boss@example.com"));
            Assert.That(seed.Password, Is.EqualTo("Local@123"));
        });
    }

    [Test]
    public void Development_WithPasswordOnly_DefaultsTheEmail() =>
        Assert.That(AdminSeedPolicy.Resolve(Config(password: "Admin@123"), isDevelopment: true)!.Email,
            Is.EqualTo("admin@parkease.com"));

    [Test]
    public void Development_AcceptsTheOldDefaultPassword_WhenExplicitlyConfigured() =>
        Assert.That(AdminSeedPolicy.Resolve(Config("admin@parkease.com", "Admin@123"), isDevelopment: true)!.Password,
            Is.EqualTo("Admin@123"));

    [Test]
    public void Production_WithoutPassword_RefusesToStart()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AdminSeedPolicy.Resolve(Config("a@b.co"), isDevelopment: false))!;

        Assert.That(ex.Message, Does.Contain("AdminSeed__Password"));
    }

    [Test]
    public void Production_WithoutEmail_RefusesToStart() =>
        Assert.Throws<InvalidOperationException>(
            () => AdminSeedPolicy.Resolve(Config(password: "a-long-enough-password"), isDevelopment: false));

    [Test]
    public void Production_RejectsTheKnownDefaultPassword() =>
        Assert.Throws<InvalidOperationException>(
            () => AdminSeedPolicy.Resolve(Config("a@b.co", "Admin@123"), isDevelopment: false));

    [Test]
    public void Production_RejectsShortPasswords() =>
        Assert.Throws<InvalidOperationException>(
            () => AdminSeedPolicy.Resolve(Config("a@b.co", "short1!"), isDevelopment: false));

    [Test]
    public void Production_AcceptsAStrongConfiguredPassword()
    {
        var seed = AdminSeedPolicy.Resolve(Config("ops@example.com", "correct-horse-battery"), isDevelopment: false);

        Assert.That(seed, Is.EqualTo(new AdminSeedCredentials("ops@example.com", "correct-horse-battery")));
    }
}
