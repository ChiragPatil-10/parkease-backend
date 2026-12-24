using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Notification.Domain.Entities;

namespace ParkEase.Notification.Infrastructure.Data.Configurations;

public sealed class BookingDriverMapEntityConfig : IEntityTypeConfiguration<BookingDriverMap>
{
    public void Configure(EntityTypeBuilder<BookingDriverMap> builder)
    {
        builder.ToTable("booking_driver_map");

        builder.HasKey(b => b.BookingId);
        builder.Property(b => b.BookingId)
               .HasColumnName("booking_id")
               .ValueGeneratedNever();

        builder.Property(b => b.DriverId)
               .HasColumnName("driver_id")
               .IsRequired();

        builder.Property(b => b.CreatedAt)
               .HasColumnName("created_at")
               .IsRequired();

        builder.Property(b => b.LotName).HasColumnName("lot_name").HasMaxLength(200);
        builder.Property(b => b.SpotNumber).HasColumnName("spot_number").HasMaxLength(20);
        builder.Property(b => b.TotalAmount).HasColumnName("total_amount").HasColumnType("numeric(18,2)");
    }
}
