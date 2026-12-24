using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Vehicle.Domain.Entities;
using ParkEase.Vehicle.Domain.Enums;

namespace ParkEase.Vehicle.Infrastructure.Data.Configurations;

public sealed class VehicleEntityConfig : IEntityTypeConfiguration<VehicleEntity>
{
    public void Configure(EntityTypeBuilder<VehicleEntity> builder)
    {
        builder.ToTable("vehicles");

        builder.HasKey(v => v.VehicleId);
        builder.Property(v => v.VehicleId)
               .HasColumnName("vehicle_id")
               .ValueGeneratedNever();

        builder.Property(v => v.DriverId)
               .HasColumnName("driver_id")
               .IsRequired();

        builder.Property(v => v.PlateNumber)
               .HasColumnName("plate_number")
               .HasMaxLength(20)
               .IsRequired();

        builder.Property(v => v.VehicleType)
               .HasColumnName("vehicle_type")
               .HasMaxLength(20)
               .HasConversion(
                   v => v.ToString(),
                   v => Enum.Parse<VehicleType>(v))
               .IsRequired();

        builder.Property(v => v.Make)
               .HasColumnName("make")
               .HasMaxLength(50)
               .IsRequired();

        builder.Property(v => v.Model)
               .HasColumnName("model")
               .HasMaxLength(50)
               .IsRequired();

        builder.Property(v => v.IsElectric)
               .HasColumnName("is_electric")
               .HasDefaultValue(false);

        builder.Property(v => v.IsActive)
               .HasColumnName("is_active")
               .HasDefaultValue(true);

        // Optimistic concurrency — PostgreSQL uses xmin system column.
        builder.UseXminAsConcurrencyToken();

        builder.Property(v => v.CreatedAt)
               .HasColumnName("created_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        builder.Property(v => v.UpdatedAt)
               .HasColumnName("updated_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        // Indexes
        builder.HasIndex(v => v.DriverId)
               .HasDatabaseName("ix_vehicles_driver_id");

        builder.HasIndex(v => v.PlateNumber)
               .IsUnique()
               .HasDatabaseName("ix_vehicles_plate_number");
    }
}