using System.Net;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkEase.Auth.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Services;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Entities;
using ParkEase.Notification.Domain.Interfaces;
using ParkEase.Notification.Infrastructure.Consumers;
using ParkEase.Notification.Infrastructure.Templates;

namespace ParkEase.Notification.Tests;

/// <summary>
/// The reset email: link built from Frontend:BaseUrl, token URL-encoded, name HTML-encoded, and
/// the token never stored in the notification log row or written to any log.
/// </summary>
[TestFixture]
public class PasswordResetRequestedTests
{
    private sealed record SentMail(string To, string Subject, string Body);

    private sealed class FakeEmailSender : IEmailSender
    {
        public List<SentMail> Sent { get; } = new();

        public Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
        {
            Sent.Add(new SentMail(toEmail, subject, htmlBody));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeRepo : INotificationRepository
    {
        public List<NotificationLog> Rows { get; } = new();

        public Task AddAsync(NotificationLog log, CancellationToken ct = default)
        {
            Rows.Add(log);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<NotificationLog>> GetHistoryForRecipientAsync(
            string recipientEmail, int page, int pageSize, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<NotificationLog>>(Rows);
    }

    private sealed class NoAuthClient : IAuthServiceClient
    {
        public Task<UserContactInfo?> GetUserContactAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult<UserContactInfo?>(null);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public List<string> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Entries);
        public void Dispose() { }

        private sealed class CapturingLogger : ILogger
        {
            private readonly string _category;
            private readonly List<string> _entries;
            public CapturingLogger(string category, List<string> entries) { _category = category; _entries = entries; }

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                var parts = new List<string> { _category, formatter(state, exception) };
                if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                    parts.AddRange(pairs.Select(p => $"{p.Key}={p.Value}"));
                if (exception is not null)
                    parts.Add(exception.ToString());
                lock (_entries) _entries.Add(string.Join(" | ", parts));
            }
        }
    }

    private sealed record Rig(
        ServiceProvider Provider, FakeEmailSender Email, FakeRepo Repo, CapturingLoggerProvider Logs);

    private static async Task<Rig> StartAsync(string? baseUrl)
    {
        var email = new FakeEmailSender();
        var repo  = new FakeRepo();
        var logs  = new CapturingLoggerProvider();
        var settings = new Dictionary<string, string?>();
        if (baseUrl is not null) settings["Frontend:BaseUrl"] = baseUrl;
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var provider = new ServiceCollection()
            .AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(logs))
            .AddSingleton<IConfiguration>(config)
            .AddSingleton<IEmailSender>(email)
            .AddSingleton<INotificationRepository>(repo)
            .AddSingleton<IAuthServiceClient>(new NoAuthClient())
            .AddSingleton<IEmailTemplateService>(new EmailTemplateService())
            .AddScoped<INotificationService, NotificationService>()
            .AddMassTransitTestHarness(x => x.AddConsumer<PasswordResetRequestedEventConsumer>())
            .BuildServiceProvider(true);
        await provider.GetRequiredService<ITestHarness>().Start();
        return new Rig(provider, email, repo, logs);
    }

    private static PasswordResetRequestedEvent Event(string name = "Alice", string token = "abc_DEF-123")
        => new(Guid.NewGuid(), "alice@example.test", name, token,
               new DateTime(2026, 11, 14, 10, 30, 0, DateTimeKind.Utc),
               new DateTime(2026, 11, 14, 10, 0, 0, DateTimeKind.Utc));

    [Test]
    public async Task Consumer_BuildsTheLinkFromFrontendBaseUrl()
    {
        var rig = await StartAsync("https://app.example.test/");
        await using var _ = rig.Provider;
        var harness = rig.Provider.GetRequiredService<ITestHarness>();

        await harness.Bus.Publish(Event(token: "abc_DEF-123"));

        Assert.That(await harness.Consumed.Any<PasswordResetRequestedEvent>(), Is.True);
        var mail = rig.Email.Sent.Single();
        Assert.Multiple(() =>
        {
            Assert.That(mail.To, Is.EqualTo("alice@example.test"));
            Assert.That(mail.Subject, Is.EqualTo("Reset your ParkEase password"));
            Assert.That(mail.Body, Does.Contain("href=\"https://app.example.test/reset-password?token=abc_DEF-123\""));
            Assert.That(mail.Body, Does.Contain("30 minutes"));
            Assert.That(mail.Body, Does.Contain("If you did not ask for this, ignore this email."));
        });
    }

    [Test]
    public async Task Consumer_UsesTheDefaultBaseUrl_WhenNoneIsConfigured()
    {
        var rig = await StartAsync(null);
        await using var _ = rig.Provider;
        var harness = rig.Provider.GetRequiredService<ITestHarness>();

        await harness.Bus.Publish(Event());
        await harness.Consumed.Any<PasswordResetRequestedEvent>();

        Assert.That(rig.Email.Sent.Single().Body, Does.Contain("http://localhost:4200/reset-password?token="));
    }

    [Test]
    public void BuildLink_UrlEncodesTheToken()
    {
        var link = PasswordResetRequestedEventConsumer.BuildLink("http://localhost:4200", "a b&c=d/é+");

        Assert.That(link, Is.EqualTo("http://localhost:4200/reset-password?token=a%20b%26c%3Dd%2F%C3%A9%2B"));
    }

    [Test]
    public async Task Consumer_HtmlEncodesTheName()
    {
        var rig = await StartAsync("http://localhost:4200");
        await using var _ = rig.Provider;
        var harness = rig.Provider.GetRequiredService<ITestHarness>();

        await harness.Bus.Publish(Event(name: "<script>alert(1)</script>"));
        await harness.Consumed.Any<PasswordResetRequestedEvent>();

        var body = rig.Email.Sent.Single().Body;
        Assert.Multiple(() =>
        {
            Assert.That(body, Does.Not.Contain("<script>"));
            Assert.That(body, Does.Contain(WebUtility.HtmlEncode("<script>alert(1)</script>")));
        });
    }

    [Test]
    public async Task Token_IsNeverStoredInTheLogRow_NorWrittenToAnyLog()
    {
        const string token = "SECRET-token_value-0123456789abcdefghijklmnop";
        var rig = await StartAsync("http://localhost:4200");
        await using var _ = rig.Provider;
        var harness = rig.Provider.GetRequiredService<ITestHarness>();

        await harness.Bus.Publish(Event(token: token));
        await harness.Consumed.Any<PasswordResetRequestedEvent>();

        Assert.That(rig.Email.Sent.Single().Body, Does.Contain(token));   // it is in the email, as it must be
        var row = rig.Repo.Rows.Single();
        var stored = string.Join(" | ", row.RecipientEmail, row.EventType, row.Subject, row.Title, row.Message, row.ErrorMessage);
        Assert.Multiple(() =>
        {
            Assert.That(row.Status, Is.EqualTo(Domain.Enums.NotificationStatus.Sent));
            Assert.That(stored, Does.Not.Contain(token));
            Assert.That(stored, Does.Not.Contain("reset-password"));
            Assert.That(row.Title, Is.EqualTo("Password reset requested"));
            Assert.That(rig.Logs.Entries, Is.Not.Empty);                  // MassTransit and the service did log
            Assert.That(rig.Logs.Entries, Has.None.Contain(token));       // but never the token
            Assert.That(rig.Logs.Entries, Has.None.Contain("reset-password?token"));
        });
    }

    [Test]
    public void Event_ToString_HidesTheToken()
    {
        var evt = Event(token: "SECRET-token");

        Assert.That(evt.ToString(), Does.Not.Contain("SECRET-token"));
    }
}
