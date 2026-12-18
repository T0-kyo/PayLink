using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Infrastructure.Seeding;
using PayLink.Contracts.Data;
using PayLink.FeesCommissions.Application.Ports;
using PayLink.FeesCommissions.Domain.Enums;
using PayLink.FeesCommissions.Infrastructure.Seeding;
using PayLink.Shared.ValueObjects;
using PayLink.UnitTests.AccountsWallet;
using PayLink.UnitTests.FeesCommissions;

namespace PayLink.UnitTests.Host;

public sealed class SeederTests
{
    [Fact]
    public async Task FeeRuleSeeder_SeedsAllBriefRulesIdempotently()
    {
        var rules = new FakeFeeRuleRepository();
        var db = new CountingDbContext();

        var services = new ServiceCollection();
        services.AddSingleton<IFeeRuleRepository>(rules);
        services.AddSingleton<IApplicationDbContext>(db);
        using var sp = services.BuildServiceProvider();

        var seeder = new FeeRuleSeeder(
            sp.GetRequiredService<IServiceScopeFactory>(),
            new FixedClock(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<FeeRuleSeeder>.Instance);

        await seeder.StartAsync(CancellationToken.None);
        Assert.Equal(4, rules.Items.Count);
        Assert.Equal(1, db.SaveCalls);

        var electro = rules.Items.Single(r => r.BillerCode == "ELECTRO");
        Assert.Equal(FeeType.Fixed, electro.FeeType);
        Assert.Equal(new Money(2.50m), electro.FixedAmount);

        var aqua = rules.Items.Single(r => r.BillerCode == "AQUA");
        Assert.Equal(FeeType.Fixed, aqua.FeeType);
        Assert.Equal(new Money(2.50m), aqua.FixedAmount);

        var topup = rules.Items.Single(r => r.BillerCode == "TOPUP");
        Assert.Equal(FeeType.Percentage, topup.FeeType);
        Assert.Equal(1.5m, topup.Percentage);
        Assert.Equal(new Money(1.00m), topup.MinimumFee);

        var netco = rules.Items.Single(r => r.BillerCode == "NETCO");
        Assert.Equal(FeeType.Tiered, netco.FeeType);
        Assert.Equal(new Money(200.00m), netco.TierThreshold);
        Assert.Equal(new Money(2.00m), netco.TierBelowFee);
        Assert.Equal(new Money(4.00m), netco.TierAboveFee);

        // Second run is a no-op.
        await seeder.StartAsync(CancellationToken.None);
        Assert.Equal(4, rules.Items.Count);
        Assert.Equal(1, db.SaveCalls);
    }

    [Fact]
    public async Task DemoAccountsSeeder_WhenDisabled_DoesNothing()
    {
        var accounts = new FakeAccountRepository();
        var wallets = new FakeWalletRepository();
        var db = new CountingDbContext();

        var services = new ServiceCollection();
        services.AddSingleton<IAccountRepository>(accounts);
        services.AddSingleton<IWalletRepository>(wallets);
        services.AddSingleton<IPasswordHasher, FakePasswordHasher>();
        services.AddSingleton<IApplicationDbContext>(db);
        using var sp = services.BuildServiceProvider();

        var demoOptions = Options.Create(new DemoSeedSettings
        {
            Enabled = false,
            Accounts = [new DemoAccountSeed { Phone = "01000000001", Name = "Sara", Password = "TestPassword1!", Role = "Customer", InitialBalance = 1000m }]
        });

        var seeder = new DemoAccountsSeeder(
            sp.GetRequiredService<IServiceScopeFactory>(),
            demoOptions,
            PayLink.UnitTests.AccountsWallet.TestData.Settings(),
            new FixedClock(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<DemoAccountsSeeder>.Instance);

        await seeder.StartAsync(CancellationToken.None);
        Assert.Empty(accounts.Items);
        Assert.Empty(wallets.Items);
        Assert.Equal(0, db.SaveCalls);
    }

    [Fact]
    public async Task DemoAccountsSeeder_WhenEnabled_CreatesFundedAccountIdempotently()
    {
        var accounts = new FakeAccountRepository();
        var wallets = new FakeWalletRepository();
        var db = new CountingDbContext();

        var services = new ServiceCollection();
        services.AddSingleton<IAccountRepository>(accounts);
        services.AddSingleton<IWalletRepository>(wallets);
        services.AddSingleton<IPasswordHasher, FakePasswordHasher>();
        services.AddSingleton<IApplicationDbContext>(db);
        using var sp = services.BuildServiceProvider();

        var demoOptions = Options.Create(new DemoSeedSettings
        {
            Enabled = true,
            Accounts =
            [
                new DemoAccountSeed
                {
                    Phone = "01000000001",
                    Name = "Sara Demo",
                    Password = "TestPassword1!",
                    Role = "Customer",
                    Verified = true,
                    InitialBalance = 2500m
                },
                new DemoAccountSeed
                {
                    Phone = "01000000002",
                    Name = "No Password",
                    Password = "",
                    Role = "Agent",
                    InitialBalance = 1000m
                }
            ]
        });

        var seeder = new DemoAccountsSeeder(
            sp.GetRequiredService<IServiceScopeFactory>(),
            demoOptions,
            PayLink.UnitTests.AccountsWallet.TestData.Settings(),
            new FixedClock(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<DemoAccountsSeeder>.Instance);

        await seeder.StartAsync(CancellationToken.None);
        Assert.Single(accounts.Items);
        Assert.Single(wallets.Items);
        Assert.Equal(VerificationLevel.Verified, accounts.Items[0].VerificationLevel);
        Assert.Equal(new Money(2500m), wallets.Items[0].Available);
        Assert.Equal(1, db.SaveCalls);

        // Second run skips already-existing phone.
        await seeder.StartAsync(CancellationToken.None);
        Assert.Single(accounts.Items);
        Assert.Equal(1, db.SaveCalls);
    }

    private sealed class CountingDbContext : IApplicationDbContext
    {
        public int SaveCalls { get; private set; }

        public DbSet<TEntity> Set<TEntity>() where TEntity : class
            => throw new NotSupportedException();

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCalls++;
            return Task.FromResult(1);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
