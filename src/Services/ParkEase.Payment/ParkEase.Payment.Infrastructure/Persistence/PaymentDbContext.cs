using MassTransit;
using Microsoft.EntityFrameworkCore;
using ParkEase.Payment.Domain.Entities;

namespace ParkEase.Payment.Infrastructure.Persistence;

public sealed class PaymentDbContext : DbContext
{
    public PaymentDbContext(DbContextOptions<PaymentDbContext> options) : base(options) { }

    public DbSet<PaymentEntity> Payments => Set<PaymentEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentDbContext).Assembly);

        // Messages waiting to be sent, stored in the same transaction as the payment (see PaymentOutbox).
        modelBuilder.AddTransactionalOutboxEntities();
    }
}
