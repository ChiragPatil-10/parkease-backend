using System.Reflection;
using MassTransit;

namespace ParkEase.Correctness.Tests;

/// <summary>
/// MassTransit identifies a message by namespace + type name (urn:message:Namespace:Type),
/// so a consumer only receives a published event if a type with the SAME full name
/// exists on the publishing side. Properties must also line up for the JSON to bind.
/// </summary>
[TestFixture]
public class EventContractTests
{
    private static readonly Assembly[] ConsumerAssemblies =
    {
        Assembly.Load("ParkEase.Notification.Infrastructure"),
        Assembly.Load("ParkEase.Payment.Infrastructure"),
    };

    private static readonly Assembly[] PublisherAssemblies =
    {
        typeof(ParkEase.Auth.Domain.Entities.User).Assembly,
        typeof(ParkEase.Booking.Domain.Entities.BookingEntity).Assembly,
        typeof(ParkEase.Booking.Application.Sagas.CreateBookingCommand).Assembly,
        Assembly.Load("ParkEase.Payment.Domain"),
        typeof(ParkEase.ParkingLot.Domain.Entities.ParkingLotEntity).Assembly,
        Assembly.Load("ParkEase.Vehicle.Domain"),
    };

    private static IEnumerable<(Assembly Consumer, Type Message)> ConsumedMessages() =>
        ConsumerAssemblies.SelectMany(a => a.GetTypes()
            .SelectMany(t => t.GetInterfaces())
            .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IConsumer<>))
            .Select(i => (a, i.GetGenericArguments()[0]))
            .Distinct());

    private static Type? FindPublisherType(string fullName, Assembly notIn) =>
        PublisherAssemblies
            .Where(a => a != notIn)
            .Select(a => a.GetType(fullName))
            .FirstOrDefault(t => t is not null);

    private static string Shape(Type t) =>
        string.Join(",", t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => $"{p.Name}:{p.PropertyType.Name}").OrderBy(s => s));

    [Test]
    public void Consumers_AreFound() =>
        Assert.That(ConsumedMessages().Count(), Is.GreaterThan(10));

    [Test]
    public void EveryConsumedEvent_HasAPublisherTypeWithTheSameNamespaceAndName()
    {
        var missing = ConsumedMessages()
            .Where(c => FindPublisherType(c.Message.FullName!, c.Consumer) is null)
            .Select(c => $"{c.Message.FullName} (consumed by {c.Consumer.GetName().Name})")
            .ToList();

        Assert.That(missing, Is.Empty,
            "Consumed events with no identically-named published type:\n  " + string.Join("\n  ", missing));
    }

    [Test]
    public void EveryConsumedEvent_HasTheSamePropertiesAsThePublishedType()
    {
        var mismatched = new List<string>();
        foreach (var (consumer, message) in ConsumedMessages())
        {
            var published = FindPublisherType(message.FullName!, consumer);
            if (published is not null && Shape(published) != Shape(message))
                mismatched.Add($"{message.FullName}: published [{Shape(published)}] vs consumed [{Shape(message)}]");
        }

        Assert.That(mismatched, Is.Empty, string.Join("\n", mismatched));
    }

    [Test]
    public void PaymentPublishedSagaEvents_MatchTheTypesBookingSagaConsumes()
    {
        foreach (var name in new[] { "PaymentPaidEvent", "PaymentFailedEvent" })
        {
            var fullName = "ParkEase.Booking.Application.Sagas." + name;
            var fromPayment = Assembly.Load("ParkEase.Payment.Infrastructure").GetType(fullName);
            var inBooking = typeof(ParkEase.Booking.Application.Sagas.CreateBookingCommand)
                .Assembly.GetType(fullName);

            Assert.Multiple(() =>
            {
                Assert.That(fromPayment, Is.Not.Null, name + " (Payment)");
                Assert.That(inBooking, Is.Not.Null, name + " (Booking)");
                Assert.That(Shape(fromPayment!), Is.EqualTo(Shape(inBooking!)), name);
            });
        }
    }
}
