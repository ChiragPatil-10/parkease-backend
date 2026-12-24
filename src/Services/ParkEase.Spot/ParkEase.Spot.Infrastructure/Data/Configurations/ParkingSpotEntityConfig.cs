using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Spot.Domain.Entities;
using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Infrastructure.Data.Configurations;

public sealed class ParkingSpotEntityConfig : IEntityTypeConfiguration<ParkingSpot>
{
    public void Configure(EntityTypeBuilder<ParkingSpot> builder)
    {
        builder.ToTable("parking_spots");

        builder.HasKey(s => s.SpotId);
        builder.Property(s => s.SpotId)
               .HasColumnName("spot_id")
               .ValueGeneratedNever();

        builder.Property(s => s.LotId)
               .HasColumnName("lot_id")
               .IsRequired();

        builder.Property(s => s.ManagerId)
               .HasColumnName("manager_id")
               .IsRequired();

        builder.Property(s => s.SpotNumber)
               .HasColumnName("spot_number")
               .HasMaxLength(20)
               .IsRequired();

        builder.Property(s => s.Floor)
               .HasColumnName("floor")
               .IsRequired();

        builder.Property(s => s.SpotType)
               .HasColumnName("spot_type")
               .HasMaxLength(20)
               .HasConversion(
                   v => v.ToString(),
                   v => Enum.Parse<SpotType>(v))
               .IsRequired();

        builder.Property(s => s.VehicleType)
               .HasColumnName("vehicle_type")
               .HasMaxLength(20)
               .HasConversion(
                   v => v.ToString(),
                   v => Enum.Parse<VehicleType>(v))
               .IsRequired();

        builder.Property(s => s.Status)
               .HasColumnName("status")
               .HasMaxLength(20)
               .HasConversion(
                   v => v.ToString(),
                   v => Enum.Parse<SpotStatus>(v))
               .HasDefaultValue(SpotStatus.Available)
               .IsRequired();

        builder.Property(s => s.IsHandicapped)
               .HasColumnName("is_handicapped")
               .HasDefaultValue(false);

        builder.Property(s => s.IsEvCharging)
               .HasColumnName("is_ev_charging")
               .HasDefaultValue(false);

        builder.Property(s => s.PricePerHour)
               .HasColumnName("price_per_hour")
               .HasPrecision(10, 2)
               .IsRequired();

        // Who holds the spot and since when. Both nullable: Available spots and legacy rows have no holder.
        builder.Property(s => s.ReservedByBookingId)
               .HasColumnName("reserved_by_booking_id");

        builder.Property(s => s.ReservedAt)
               .HasColumnName("reserved_at");

        // Optimistic concurrency — PostgreSQL uses xmin system column.
        // RowVersion property removed from entity; xmin is handled by Npgsql automatically.
        builder.UseXminAsConcurrencyToken();

        builder.Property(s => s.CreatedAt)
               .HasColumnName("created_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        builder.Property(s => s.UpdatedAt)
               .HasColumnName("updated_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        // Indexes
        builder.HasIndex(s => s.LotId)
               .HasDatabaseName("ix_spots_lot_id");

        builder.HasIndex(s => new { s.LotId, s.SpotNumber })
               .IsUnique()
               .HasDatabaseName("ix_spots_lot_id_spot_number");

        builder.HasIndex(s => new { s.LotId, s.Status })
               .HasDatabaseName("ix_spots_lot_id_status");

        builder.HasIndex(s => new { s.LotId, s.SpotType })
               .HasDatabaseName("ix_spots_lot_id_spot_type");
    }
}