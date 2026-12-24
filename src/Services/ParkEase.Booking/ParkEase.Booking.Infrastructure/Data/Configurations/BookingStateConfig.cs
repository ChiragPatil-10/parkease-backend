using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Booking.Infrastructure.Sagas;

namespace ParkEase.Booking.Infrastructure.Data.Configurations;

public sealed class BookingStateConfig : IEntityTypeConfiguration<BookingState>
{
    public void Configure(EntityTypeBuilder<BookingState> builder)
    {
        builder.ToTable("booking_saga_state");

        builder.HasKey(s => s.CorrelationId);
        builder.Property(s => s.CorrelationId)
               .HasColumnName("correlation_id")
               .ValueGeneratedNever();

        builder.Property(s => s.CurrentState)
               .HasColumnName("current_state")
               .HasMaxLength(64);

        builder.Property(s => s.DriverId)
               .HasColumnName("driver_id")
               .IsRequired();

        builder.Property(s => s.SpotId)
               .HasColumnName("spot_id")
               .IsRequired();

        builder.Property(s => s.LotId)
               .HasColumnName("lot_id")
               .IsRequired();

        builder.Property(s => s.Amount)
               .HasColumnName("amount")
               .HasColumnType("numeric(10,2)")
               .IsRequired();

        // PostgreSQL's hidden xmin system column handles optimistic concurrency for
        // free — no RowVersion byte[] column needed, same as BookingEntityConfig.
        builder.UseXminAsConcurrencyToken();
    }
}
