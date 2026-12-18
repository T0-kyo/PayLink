using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.PaymentProcessing;
using PayLink.PaymentProcessing.Domain;
using PayLink.BillerCatalog;
using PayLink.BillerCatalog.Domain;
using PayLink.Notifications;
using PayLink.Notifications.Domain;
using PayLink.Reconciliation;
using PayLink.Reconciliation.Domain;
using PayLink.Audit;
using PayLink.Audit.Domain;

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
    public DbSet<Notification> Notifications { get; set; }
    public DbSet<SettlementFile> SettlementFiles { get; set; }
    public DbSet<SettlementLine> SettlementLines { get; set; }
    public DbSet<ReconciliationItem> ReconciliationItems { get; set; }
    public DbSet<AuditEntry> AuditEntries { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PayLinkDbContext).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentProcessingModule).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BillerCatalogModule).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationsModule).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ReconciliationModule).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AuditModule).Assembly);
    }
}