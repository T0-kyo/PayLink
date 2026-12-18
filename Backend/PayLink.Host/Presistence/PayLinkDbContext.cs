using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.PaymentProcessing;
using PayLink.PaymentProcessing.Domain;
using PayLink.BillerCatalog;
using PayLink.BillerCatalog.Domain;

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
    public DbSet<Biller> Billers { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PayLinkDbContext).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentProcessingModule).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BillerCatalogModule).Assembly);
    }
}