# How to Create a New Module

Run these commands from the `Backend/` directory. 
Replace `YOUR_MODULE_NAME` with your module (e.g., `Wallet`).

### 1. Scaffold the Project

```bash
# Create the class library
dotnet new classlib -n PayLink.YOUR_MODULE_NAME -o Modules/PayLink.YOUR_MODULE_NAME
rm Modules/PayLink.YOUR_MODULE_NAME/Class1.cs

# Add to solution (Auto-detects the solution file in the current directory)
dotnet sln add Modules/PayLink.YOUR_MODULE_NAME/

# Create the required Hexagonal Folders
mkdir Modules/PayLink.YOUR_MODULE_NAME/Domain
mkdir Modules/PayLink.YOUR_MODULE_NAME/Application
mkdir Modules/PayLink.YOUR_MODULE_NAME/Infrastructure
mkdir Modules/PayLink.YOUR_MODULE_NAME/Endpoints
```

### 2. Add References & Packages

```bash
# Link Shared and Contracts
dotnet add Modules/PayLink.YOUR_MODULE_NAME/ reference PayLink.Shared/
dotnet add Modules/PayLink.YOUR_MODULE_NAME/ reference PayLink.Contracts/

# Add MediatR (Required for CQRS and Events)
dotnet add Modules/PayLink.YOUR_MODULE_NAME/ package MediatR

# Link Host and Tests to the new Module
dotnet add PayLink.Host/ reference Modules/PayLink.YOUR_MODULE_NAME/
dotnet add Tests/PayLink.UnitTests/ reference Modules/PayLink.YOUR_MODULE_NAME/
dotnet add Tests/PayLink.IntegrationTests/ reference Modules/PayLink.YOUR_MODULE_NAME/
```

---

### 3. Required Manual Wiring (Do not skip!)

You must manually connect your module to the Host. Follow these exact steps:

#### A. Create the Module Registration Class (DI only)
Inside `Modules/PayLink.YOUR_MODULE_NAME/`, create a file named `YOUR_MODULE_NAMEModule.cs`. 
This file is ONLY for registering your services (handlers, repositories, etc.).

```csharp
using Microsoft.Extensions.DependencyInjection;

namespace PayLink.YOUR_MODULE_NAME;

public static class YOUR_MODULE_NAMEModule
{
    public static IServiceCollection AddYOUR_MODULE_NAME(this IServiceCollection services)
    {
        // Register your handlers, repositories, and services here
        return services;
    }
}
```

**Then, inside your `Endpoints/` folder, create `YOUR_MODULE_NAMEEndpoints.cs`** to hold the actual API routes and the mapping extension method:

```csharp
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MediatR;

namespace PayLink.YOUR_MODULE_NAME.Endpoints;

public static class YOUR_MODULE_NAMEEndpoints
{
    public static IEndpointRouteBuilder MapYOUR_MODULE_NAMEEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/your-module-name");

        // Example Endpoint
        group.MapGet("/test", () => Results.Ok("Module is working!"));
        
        return app;
    }
}
```

#### B. Register in `PayLink.Host/Program.cs`
Open `Backend/PayLink.Host/Program.cs` and update it to include your module.

```csharp
// 1. Add the using statements at the top
using PayLink.YOUR_MODULE_NAME; 
using PayLink.YOUR_MODULE_NAME.Endpoints;

// ... inside builder.Services ...

builder.Services.AddPaymentProcessing();
builder.Services.AddYOUR_MODULE_NAME(); // <-- ADD THIS LINE

builder.Services.AddMediatR(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(PaymentProcessingModule).Assembly);
    // 2. Tell MediatR to scan your module's handlers
    cfg.RegisterServicesFromAssembly(typeof(YOUR_MODULE_NAMEModule).Assembly); // <-- ADD THIS LINE
    cfg.AddOpenBehavior(typeof(IdempotencyBehavior<,>));
});

// ... after builder.Build() ...

app.MapPaymentProcessingEndpoints();
app.MapYOUR_MODULE_NAMEEndpoints(); // <-- ADD THIS LINE
```

#### C. Update the Database Context
Open `Backend/PayLink.Host/Persistence/PayLinkDbContext.cs` to add your tables and configurations.

```csharp
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
// 1. Add the using statement for your module's entities
using PayLink.YOUR_MODULE_NAME.Domain; 

namespace PayLink.Host.Persistence;

public class PayLinkDbContext : DbContext, IApplicationDbContext
{
    // ... existing DbSets ...

    // 2. Add your module's tables here (Example: public DbSet<Wallet> Wallets { get; set; })
    // <-- ADD YOUR DBSETS HERE

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PayLinkDbContext).Assembly);
        
        // 3. Tell EF Core to find your IEntityTypeConfiguration classes
        // (You must add the using statement for your module at the top)
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(YOUR_MODULE_NAMEModule).Assembly); // <-- ADD THIS LINE
    }
}
```
**Don't forget:** Once you add your `DbSet` and configurations, you must create and apply the migration to update the database:

```bash
# 1. Create the migration files
dotnet ef migrations add Add[YourModuleName]Tables --project PayLink.Host --startup-project PayLink.Host

# 2. Apply the migration to the Postgres database
dotnet ef database update --project PayLink.Host --startup-project PayLink.Host
```
---

### 4. What NOT to do

*   **Do NOT add `Npgsql.EntityFrameworkCore.PostgreSQL`** to your module. Only the Host needs this. Your module uses `IApplicationDbContext`.
*   **Do NOT create a `DbContext`** in your module. Use the shared Unit of Work.
*   **Do NOT add Controllers to another module.** Keep your endpoints inside your own module's `Endpoints` folder.