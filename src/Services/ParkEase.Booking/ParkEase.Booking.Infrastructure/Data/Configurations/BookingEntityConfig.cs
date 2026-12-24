using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;

namespace ParkEase.Booking.Infrastructure.Data.Configurations;

public sealed class BookingEntityConfig : IEntityTypeConfiguration<BookingEntity>
{
    public void Configure(EntityTypeBuilder<BookingEntity> builder)
    {
        builder.ToTable("bookings");

        builder.HasKey(b => b.BookingId);
        builder.Property(b => b.BookingId)
               .HasColumnName("booking_id")
               .ValueGeneratedNever();

        builder.Property(b => b.DriverId)
               .HasColumnName("driver_id")
               .IsRequired();

        builder.Property(b => b.LotId)
               .HasColumnName("lot_id")
               .IsRequired();

        builder.Property(b => b.SpotId)
               .HasColumnName("spot_id")
               .IsRequired();

        builder.Property(b => b.VehicleId)
               .HasColumnName("vehicle_id")
               .IsRequired();

        builder.Property(b => b.VehicleType)
               .HasColumnName("vehicle_type")
               .HasMaxLength(20)
               .HasConversion(
                   v => v.ToString(),
                   v => Enum.Parse<VehicleType>(v))
               .IsRequired();

        builder.Property(b => b.StartTime)
               .HasColumnName("start_time")
               .IsRequired();

        builder.Property(b => b.EndTime)
               .HasColumnName("end_time");

        builder.Property(b => b.PaidUntil)
               .HasColumnName("paid_until");

        builder.Property(b => b.TotalAmount)
               .HasColumnName("total_amount")
               .HasColumnType("numeric(10,2)")
               .IsRequired();

        builder.Property(b => b.Status)
               .HasColumnName("status")
               .HasMaxLength(20)
               .HasConversion(
                   v => v.ToString(),
                   v => Enum.Parse<BookingStatus>(v))
               .HasDefaultValue(BookingStatus.Pending)
               .IsRequired();

        builder.Property(b => b.IdempotencyKey)
               .HasColumnName("idempotency_key")
               .HasMaxLength(100)
               .IsRequired();

        builder.Property(b => b.LotName).HasColumnName("lot_name").HasMaxLength(200);
        builder.Property(b => b.SpotNumber).HasColumnName("spot_number").HasMaxLength(50);
        builder.Property(b => b.SpotType).HasColumnName("spot_type").HasMaxLength(30);
        builder.Property(b => b.PlateNumber).HasColumnName("plate_number").HasMaxLength(20);

        builder.Property(b => b.CancelReason)
               .HasColumnName("cancel_reason")
               .HasMaxLength(30)
               .HasConversion(
                   v => v.ToString(),
                   v => Enum.Parse<CancellationReason>(v!));

        // Optimistic concurrency — PostgreSQL uses xmin system column.
        builder.UseXminAsConcurrencyToken();

        builder.Property(b => b.CreatedAt)
               .HasColumnName("created_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        builder.Property(b => b.UpdatedAt)
               .HasColumnName("updated_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        // Indexes
        builder.HasIndex(b => b.DriverId)
               .HasDatabaseName("ix_bookings_driver_id");

        builder.HasIndex(b => b.LotId)
               .HasDatabaseName("ix_bookings_lot_id");

        // Manager list: bookings of a lot, filtered by status, newest first.
        builder.HasIndex(b => new { b.LotId, b.Status, b.CreatedAt })
               .HasDatabaseName("ix_bookings_lot_id_status_created_at");

        builder.HasIndex(b => b.VehicleId)
               .HasDatabaseName("ix_bookings_vehicle_id");

        builder.HasIndex(b => b.IdempotencyKey)
               .IsUnique()
               .HasDatabaseName("ix_bookings_idempotency_key");
    }
}
