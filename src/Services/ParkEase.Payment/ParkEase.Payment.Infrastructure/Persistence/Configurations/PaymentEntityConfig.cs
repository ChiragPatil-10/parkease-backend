using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Domain.Enums;

namespace ParkEase.Payment.Infrastructure.Persistence.Configurations;

public sealed class PaymentEntityConfig : IEntityTypeConfiguration<PaymentEntity>
{
    public void Configure(EntityTypeBuilder<PaymentEntity> builder)
    {
        builder.ToTable("payments");

        builder.HasKey(p => p.PaymentId);
        builder.Property(p => p.PaymentId)
               .HasColumnName("payment_id")
               .ValueGeneratedNever();

        builder.Property(p => p.BookingId)
               .HasColumnName("booking_id")
               .IsRequired();

        builder.Property(p => p.DriverId)
               .HasColumnName("driver_id")
               .IsRequired();

        builder.Property(p => p.Amount)
               .HasColumnName("amount")
               .HasColumnType("numeric(10,2)")
               .IsRequired();

        builder.Property(p => p.Status)
               .HasColumnName("status")
               .HasMaxLength(20)
               .HasConversion(
                   v => v.ToString(),
                   v => Enum.Parse<PaymentStatus>(v))
               .IsRequired();

        builder.Property(p => p.GatewayOrderId)
               .HasColumnName("gateway_order_id")
               .HasMaxLength(100)
               .IsRequired();

        builder.Property(p => p.RazorpayPaymentId)
               .HasColumnName("razorpay_payment_id")
               .HasMaxLength(100);

        builder.Property(p => p.RefundId)
               .HasColumnName("refund_id")
               .HasMaxLength(100);

        builder.Property(p => p.PaidAt)
               .HasColumnName("paid_at");

        builder.Property(p => p.FailureReason)
               .HasColumnName("failure_reason")
               .HasMaxLength(500);

        // Computed from Amount — not stored.
        builder.Ignore(p => p.AmountInPaise);

        // Optimistic concurrency — PostgreSQL xmin system column.
        // UseXminAsConcurrencyToken(), NOT IsRowVersion() — the latter is
        // incompatible with Npgsql (discovered building the Spot service).
        builder.UseXminAsConcurrencyToken();

        builder.Property(p => p.CreatedAt)
               .HasColumnName("created_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        builder.Property(p => p.UpdatedAt)
               .HasColumnName("updated_at")
               .IsRequired()
               .HasDefaultValueSql("NOW()");

        // One payment per booking.
        builder.HasIndex(p => p.BookingId)
               .IsUnique()
               .HasDatabaseName("ix_payments_booking_id");

        builder.HasIndex(p => p.DriverId)
               .HasDatabaseName("ix_payments_driver_id");

        // Webhooks identify the payment by Razorpay order id.
        builder.HasIndex(p => p.GatewayOrderId)
               .HasDatabaseName("ix_payments_gateway_order_id");
    }
}
