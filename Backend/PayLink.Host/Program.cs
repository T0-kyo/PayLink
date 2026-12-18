using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.OpenApi;
using PayLink.AccountsWallet;
using PayLink.AccountsWallet.Endpoints;
using PayLink.Audit;
using PayLink.Audit.Endpoints;
using PayLink.BillerCatalog;
using PayLink.BillerCatalog.Endpoints;
using PayLink.BillerIntegration;
using PayLink.BillerIntegration.Endpoints;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Security;
using PayLink.FeesCommissions;
using PayLink.FeesCommissions.Endpoints;
using PayLink.Host.BackgroundServices;
using PayLink.Host.Behaviors;
using PayLink.Host.Configuration;
using PayLink.Host.Middleware;
using PayLink.Host.Persistence;
using PayLink.Host.Security;
using PayLink.Notifications;
using PayLink.Notifications.Endpoints;
using PayLink.PaymentProcessing;
using PayLink.PaymentProcessing.Endpoints;
using PayLink.Reconciliation;
using PayLink.Reconciliation.Endpoints;

DotNetEnv.Env.TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste the JWT returned by POST /api/accounts-wallet/auth/login"
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});
builder.Services.AddHealthChecks();

builder.Services.Configure<IdempotencySettings>(
    builder.Configuration.GetSection(IdempotencySettings.SectionName));

builder.Services.Configure<OutboxSettings>(
    builder.Configuration.GetSection(OutboxSettings.SectionName));

builder.Services.Configure<CleanupSettings>(
    builder.Configuration.GetSection(CleanupSettings.SectionName));

builder.Services.AddDbContext<PayLinkDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IApplicationDbContext>(provider =>
    provider.GetRequiredService<PayLinkDbContext>());

// Security: JWT authentication, authorization policies (with authenticated fallback), ICurrentUser, ITokenIssuer.
builder.Services.AddPayLinkSecurity(builder.Configuration);

// Register AuthorizationBehavior BEFORE AddMediatR so it executes OUTER to IdempotencyBehavior.
// Module registrations use TryAddEnumerable, so this will not be duplicated.
builder.Services.TryAddEnumerable(
    ServiceDescriptor.Transient(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>)));

builder.Services.AddMediatR(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(AccountsWalletModule).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(FeesCommissionsModule).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(PaymentProcessingModule).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(BillerIntegrationModule).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(BillerCatalogModule).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(NotificationsModule).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(ReconciliationModule).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(AuditModule).Assembly);

    cfg.AddOpenBehavior(typeof(IdempotencyBehavior<,>));
});

builder.Services.AddHostedService<OutboxBackgroundService>();
builder.Services.AddHostedService<DatabaseCleanupService>();

builder.Services.AddScoped<IOutboxWriter, OutboxWriter>();

builder.Services.AddAccountsWallet();
builder.Services.AddFeesCommissions();
builder.Services.AddPaymentProcessing();
builder.Services.AddBillerIntegration(builder.Configuration);
builder.Services.AddBillerCatalog();
builder.Services.AddNotifications(builder.Configuration);
builder.Services.AddReconciliation(builder.Configuration);
builder.Services.AddAudit();

var app = builder.Build();

// Apply EF Core migrations before hosted seeders and background workers start (enabled in Compose).
if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PayLinkDbContext>();
    await db.Database.MigrateAsync();
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();

// Explicit anonymous exceptions: health probe and service status banner.
app.MapHealthChecks("/health").AllowAnonymous();
app.MapGet("/", () => Results.Ok(new { service = "paylink-core", status = "running" })).AllowAnonymous();

app.MapAccountsWalletEndpoints();
app.MapFeesCommissionsEndpoints();
app.MapPaymentProcessingEndpoints();
app.MapBillerIntegrationEndpoints();
app.MapBillerCatalogEndpoints();
app.MapNotificationsEndpoints();
app.MapReconciliationEndpoints();
app.MapAuditEndpoints();

await app.RunAsync();
