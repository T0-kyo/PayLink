using Microsoft.EntityFrameworkCore;
using PayLink.Host.BackgroundServices;
using PayLink.Host.Configuration;
using PayLink.Host.Persistence;
using PayLink.Host.Middleware;
using PayLink.Host.Behaviors;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;

using PayLink.PaymentProcessing;
using PayLink.PaymentProcessing.Endpoints;

using PayLink.BillerIntegration;
using PayLink.BillerIntegration.Endpoints;

using PayLink.BillerCatalog;
using PayLink.BillerCatalog.Endpoints;

using PayLink.Notifications;
using PayLink.Notifications.Endpoints;

using PayLink.Reconciliation;
using PayLink.Reconciliation.Endpoints;

using PayLink.Audit;
using PayLink.Audit.Endpoints;


DotNetEnv.Env.Load("../../.env");

var builder = WebApplication.CreateBuilder(args);


builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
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


builder.Services.AddMediatR(cfg =>
{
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


builder.Services.AddPaymentProcessing();
builder.Services.AddBillerIntegration(builder.Configuration);
builder.Services.AddBillerCatalog();
builder.Services.AddNotifications(builder.Configuration);
builder.Services.AddReconciliation(builder.Configuration);
builder.Services.AddAudit();


var app = builder.Build();


app.UseExceptionHandler();


if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapHealthChecks("/health");
app.MapGet("/", () => Results.Ok(new { service = "paylink-core", status = "running" }));


app.MapPaymentProcessingEndpoints();
app.MapBillerIntegrationEndpoints();
app.MapBillerCatalogEndpoints();
app.MapNotificationsEndpoints();
app.MapReconciliationEndpoints();
app.MapAuditEndpoints();


app.Run();