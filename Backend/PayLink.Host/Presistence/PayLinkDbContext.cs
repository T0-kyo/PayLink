using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;


namespace PayLink.Host.Persistence;

public class PayLinkDbContext : DbContext, IApplicationDbContext
{
    public PayLinkDbContext(DbContextOptions<PayLinkDbContext> options) : base(options)
    {
    }

    public DbSet<OutboxMessage> OutboxMessages { get; set; }
    public DbSet<IdempotencyRecord> IdempotencyRecords { get; set; }

    // Domain Tables (Modules will add their DbSets here later)
    // public DbSet<Payment> Payments { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PayLinkDbContext).Assembly);
    }
}