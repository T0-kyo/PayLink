using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.Notifications;
using PayLink.Reconciliation;
using PayLink.PaymentProcessing;
using PayLink.PaymentProcessing.Domain;

namespace PayLink.Host.Persistence;

public class PayLinkDbContext : DbContext, IApplicationDbContext
{
    public PayLinkDbContext(DbContextOptions<PayLinkDbContext> options) : base(options)
    {
    }

    public DbSet<OutboxMessage> OutboxMessages { get; set; }
    public DbSet<IdempotencyRecord> IdempotencyRecords { get; set; }

    // Domain Tables
    public DbSet<Payment> Payments { get; set; }
    public DbSet<RefundRequest> RefundRequests { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PayLinkDbContext).Assembly);

        // Module entity configurations live in the module assemblies (see reference-commands.md).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationsModule).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ReconciliationModule).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentProcessingModule).Assembly);
    }
}