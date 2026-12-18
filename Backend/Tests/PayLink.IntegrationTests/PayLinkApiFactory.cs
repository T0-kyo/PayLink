using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using PayLink.Contracts.Billers;
using PayLink.Host.BackgroundServices;
using PayLink.Host.Persistence;
using PayLink.Shared.ValueObjects;

namespace PayLink.IntegrationTests;

/// <summary>
/// Boots the real Host through its own Program.cs, so these tests exercise routing, authentication,
/// the MediatR pipeline (including IdempotencyBehavior), the payment handler, the wallet and the
/// database together. Only two things are swapped: the database (in-memory, see the note on the tests)
/// and the biller gateway (there is no mock biller running in CI).
/// </summary>
public sealed class PayLinkApiFactory : WebApplicationFactory<PayLink.Host.Persistence.PayLinkDbContext>
{
    public FakeBillerGateway Biller { get; } = new();

    public PayLinkApiFactory() => _ = Server; // start the host once, so every test sees the same store

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SigningKey"] = "integration-test-signing-key-0123456789",
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=paylink_integration_tests;Username=test;Password=test",
                ["Database:ApplyMigrationsOnStartup"] = "false",
                ["Billers:ElectroCoBaseUrl"] = "http://localhost:5001",
                ["Billers:AquaCoBaseUrl"] = "http://localhost:5002",
                ["Billers:TopUpNetBaseUrl"] = "http://localhost:5003",
                ["Billers:NetCoBaseUrl"] = "http://localhost:5004",
                ["Billers:TimeoutSeconds"] = "10",
                ["Billers:CallbackUrl"] = "http://localhost:8080/api/billers/callback",
                ["Billers:ElectroCoSigningSecret"] = "integration-test-signing-secret",
                ["Outbox:PollingIntervalSeconds"] = "1",
                ["Notifications:PollingIntervalSeconds"] = "1",
                ["DemoSeed:Enabled"] = "false"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // Postgres -> in-memory. The Npgsql provider's own services have to go too, otherwise EF
            // sees two providers registered. The schema is created by DatabaseInitializer below,
            // before the seeders and workers start, so HasData (the biller catalog) is present.
            // Drop every EF Core service descriptor (including the Npgsql provider's and the
            // IDbContextOptionsConfiguration that holds UseNpgsql), then register the in-memory one.
            var toRemove = services
                .Where(d => d.ServiceType == typeof(PayLinkDbContext)
                         || d.ServiceType.Namespace?.StartsWith("Microsoft.EntityFrameworkCore") == true)
                .ToList();

            foreach (var descriptor in toRemove)
                services.Remove(descriptor);

            services.AddDbContext<PayLinkDbContext>(options => options.UseInMemoryDatabase(DatabaseName));
            services.Insert(0, ServiceDescriptor.Singleton<IHostedService, DatabaseInitializer>());

            // Workers that would call billers or rewrite data on their own timers. Removed by type
            // name because some of them are internal to their module.
            RemoveHostedServiceByName(services, "UnknownPaymentRetryService");
            RemoveHostedServiceByName(services, "NightlyReconciliationWorker");
            RemoveHostedServiceByName(services, "DatabaseCleanupService");

            services.RemoveAll<IBillerGateway>();
            services.AddSingleton<IBillerGateway>(Biller);
        });
    }

    public string DatabaseName { get; } = $"paylink-it-{Guid.NewGuid():N}";

    public PayLinkDbContext CreateDbContext()
    {
        var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<PayLinkDbContext>();
    }

    private static void RemoveHostedServiceByName(IServiceCollection services, string typeName)
    {
        foreach (var descriptor in services
                     .Where(d => d.ImplementationType?.Name == typeName)
                     .ToList())
        {
            services.Remove(descriptor);
        }
    }

    /// <summary>Runs before every other hosted service, so the store and its seed data exist first.</summary>
    private sealed class DatabaseInitializer(IServiceScopeFactory scopeFactory) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            using var scope = scopeFactory.CreateScope();
            scope.ServiceProvider.GetRequiredService<PayLinkDbContext>().Database.EnsureCreated();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

/// <summary>Stands in for the biller adapters. Records the calls and answers with the configured outcome.</summary>
public sealed class FakeBillerGateway : IBillerGateway
{
    public BillerPaymentOutcome Outcome { get; set; } = BillerPaymentOutcome.Completed;
    public string ExternalReference { get; set; } = "BILLER-REF-1";
    public int PayCalls { get; private set; }

    public Task<Money> InquireAsync(string billerCode, string customerReference, CancellationToken ct = default) =>
        Task.FromResult(new Money(350m));

    public Task<BillerPaymentResult> PayAsync(
        Guid paymentId,
        string billerCode,
        string customerReference,
        Money amount,
        CancellationToken ct = default)
    {
        PayCalls++;

        return Task.FromResult(Outcome switch
        {
            BillerPaymentOutcome.Completed => new BillerPaymentResult(BillerPaymentOutcome.Completed, ExternalReference),
            BillerPaymentOutcome.Unknown => new BillerPaymentResult(BillerPaymentOutcome.Unknown, FailureReason: "Request timed out."),
            _ => new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: "Biller declined.")
        });
    }
}
