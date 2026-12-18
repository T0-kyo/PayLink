using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Contracts.Data;
using PayLink.Notifications;
using PayLink.Notifications.Application.Ports;
using PayLink.Notifications.Infrastructure.Adapters;

namespace PayLink.Tests.Notifications;

public class EmailProviderRegistrationTests
{
    [Fact]
    public void WithoutSmtpSettings_TheFakeProviderIsRegistered()
    {
        Assert.IsType<FakeEmailSender>(Resolve());
    }

    [Fact]
    public void WithCompleteSettings_TheSmtpSenderIsRegistered()
    {
        var sender = Resolve(new()
        {
            ["Smtp:Host"] = "smtp.example.test",
            ["Smtp:User"] = "sara@example.test",
            ["Smtp:Password"] = "secret"
        });

        Assert.IsType<SmtpEmailSender>(sender);
    }

    [Fact]
    public void ExplicitFake_WinsOverCompleteSettings()
    {
        var sender = Resolve(new()
        {
            ["Email:Provider"] = "Fake",
            ["Smtp:Host"] = "smtp.example.test",
            ["Smtp:User"] = "sara@example.test",
            ["Smtp:Password"] = "secret"
        });

        Assert.IsType<FakeEmailSender>(sender);
    }

    [Fact]
    public void SmtpRequestedButIncompleteSettings_FallsBackToTheFake()
    {
        var sender = Resolve(new()
        {
            ["Email:Provider"] = "Smtp",
            ["Smtp:Host"] = "smtp.example.test",
            ["Smtp:User"] = "sara@example.test"
        });

        Assert.IsType<FakeEmailSender>(sender);
    }

    [Fact]
    public async Task SmtpSenderWithoutSettings_ThrowsInsteadOfSendingSilently()
    {
        var sender = new SmtpEmailSender(
            Microsoft.Extensions.Options.Options.Create(new SmtpSettings()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SmtpEmailSender>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sender.SendAsync("sara@example.test", "Subject", "Body"));
    }

    [Theory]
    [InlineData("Auto", null, null)]
    [InlineData("Auto", "sara@example.test", "secret")]
    [InlineData("Smtp", "sara@example.test", "secret")]
    [InlineData("Fake", "sara@example.test", "secret")]
    public void TheServiceGraphValidates_InEveryEmailMode(string provider, string? user, string? password)
    {
        // Catches lifetime mistakes (for example a singleton consuming the scoped sender) at test time
        // instead of at host startup.
        var values = new Dictionary<string, string?> { ["Email:Provider"] = provider };

        if (user is not null)
        {
            values["Smtp:Host"] = "smtp.example.test";
            values["Smtp:User"] = user;
        }

        if (password is not null)
            values["Smtp:Password"] = password;

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<IApplicationDbContext>(_ => new UnusedDbContext());
        services.AddNotifications(configuration);

        using var providerBuilt = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });

        Assert.NotNull(providerBuilt);
    }

    /// <summary>The Host registers the real DbContext; the graph check only needs something registered.</summary>
    private sealed class UnusedDbContext : IApplicationDbContext
    {
        public DbSet<TEntity> Set<TEntity>() where TEntity : class => throw new NotSupportedException();

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(0);
    }

    private static IEmailSender Resolve(Dictionary<string, string?>? values = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values ?? [])
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddNotifications(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        return scope.ServiceProvider.GetRequiredService<IEmailSender>();
    }
}
