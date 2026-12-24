using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.ParkingLot.Domain.Entities;
using ParkEase.ParkingLot.Domain.Enums;

namespace ParkEase.ParkingLot.Infrastructure.Data.Configurations;

public sealed class ParkingLotEntityConfig : IEntityTypeConfiguration<ParkingLotEntity>
{
    public void Configure(EntityTypeBuilder<ParkingLotEntity> builder)
    {
        builder.ToTable("parking_lots");

        builder.HasKey(p => p.LotId);
        builder.Property(p => p.LotId)
               .HasColumnName("lot_id")
               .ValueGeneratedNever();

        builder.Property(p => p.Name)
               .HasColumnName("name")
               .HasMaxLength(200)
               .IsRequired();

        builder.Property(p => p.Address)
               .HasColumnName("address")
               .HasMaxLength(500)
               .IsRequired();

        builder.Property(p => p.City)
               .HasColumnName("city")
               .HasMaxLength(100)
               .IsRequired();

        builder.Property(p => p.Latitude)
               .HasColumnName("latitude")
               .IsRequired();

        builder.Property(p => p.Longitude)
               .HasColumnName("longitude")
               .IsRequired();

        builder.Property(p => p.Description)
               .HasColumnName("description")
               .HasMaxLength(1000);

        builder.Property(p => p.TotalSpots)
               .HasColumnName("total_spots")
               .IsRequired();

        builder.Property(p => p.AvailableSpots)
               .HasColumnName("available_spots")
               .IsRequired();

        builder.Property(p => p.ArchivedAt)
               .HasColumnName("archived_at");
        builder.HasQueryFilter(p => p.ArchivedAt == null);

        builder.Property(p => p.PlannedSpots)
               .HasColumnName("planned_spots");

        builder.Property(p => p.MinPricePerHour)
               .HasColumnName("min_price_per_hour")
               .HasPrecision(10, 2)
               .IsRequired();

        builder.Property(p => p.MaxPricePerHour)
               .HasColumnName("max_price_per_hour")
               .HasPrecision(10, 2)
               .IsRequired();

        builder.Property(p => p.OpenTime)
               .HasColumnName("open_time")
               .IsRequired();

        builder.Property(p => p.CloseTime)
               .HasColumnName("close_time")
               .IsRequired();

        builder.Property(p => p.IsApproved)
               .HasColumnName("is_approved")
               .HasDefaultValue(false);

        // Source of truth for the approval flow; stored as a string. IsApproved above is
        // kept in step by the entity (true only when Approved) for search/gRPC/Spot/Booking.
        builder.Property(p => p.ApprovalStatus)
               .HasColumnName("approval_status")
               .HasConversion<string>()
               .HasMaxLength(20)
               .HasDefaultValue(ApprovalStatus.Pending)
               .IsRequired();

        builder.Property(p => p.RejectedAt)
               .HasColumnName("rejected_at");

        builder.Property(p => p.IsOpen)
               .HasColumnName("is_open")
               .HasDefaultValue(false);

        builder.Property(p => p.ApprovalFeedback)
               .HasColumnName("approval_feedback")
               .HasMaxLength(500);

        builder.Property(p => p.ApprovedAt)
               .HasColumnName("approved_at");

        builder.Property(p => p.ManagerId)
               .HasColumnName("manager_id")
               .IsRequired();

        // Optimistic concurrency: PostgreSQL's xmin system column, as in Spot, Vehicle and Booking.
        // It needs no column of its own and no migration.
        builder.UseXminAsConcurrencyToken();

        builder.Property(p => p.CreatedAt)
               .HasColumnName("created_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        builder.Property(p => p.UpdatedAt)
               .HasColumnName("updated_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        builder.HasIndex(p => p.City)
               .HasDatabaseName("ix_parking_lots_city");

        builder.HasIndex(p => new { p.Latitude, p.Longitude })
               .HasDatabaseName("ix_parking_lots_lat_lng");

        builder.HasIndex(p => p.ManagerId)
               .HasDatabaseName("ix_parking_lots_manager_id");

        builder.HasIndex(p => new { p.IsApproved, p.IsOpen })
               .HasDatabaseName("ix_parking_lots_approved_open");
    }
}
