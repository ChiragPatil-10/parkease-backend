using System.Globalization;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Infrastructure.Consumers;

/// <summary>Adds the display context (lot, spot, plain amount) to a consumer's template data.</summary>
internal static class ConsumerData
{
    /// <param name="amount">The event's own amount; falls back to the cached booking total.</param>
    public static Dictionary<string, string> WithContext(
        this Dictionary<string, string> data, BookingContext booking, decimal? amount = null)
    {
        if (booking.LotName is not null)
            data[NotificationSummaries.LotNameKey] = booking.LotName;
        if (booking.SpotNumber is not null)
            data[NotificationSummaries.SpotNumberKey] = booking.SpotNumber;

        var plain = amount ?? booking.TotalAmount;
        if (plain is not null)
            data[NotificationSummaries.AmountPlainKey] = plain.Value.ToString(CultureInfo.InvariantCulture);

        return data;
    }
}
