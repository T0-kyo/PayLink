using Microsoft.EntityFrameworkCore;
using PayLink.BillerCatalog.Application.Mapping;
using PayLink.BillerCatalog.Domain;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerCatalog.Application;

public class BillerCatalogService(IApplicationDbContext db) : IBillerCatalogService
{
    public async Task<BillerInfo?> GetByCodeAsync(string billerCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            return null;

        var normalized = billerCode.Trim().ToUpperInvariant();

        var biller = await db.Set<Biller>()
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Code == normalized && b.Active, ct);

        return biller is null ? null : BillerMapper.ToInfo(biller);
    }

    public async Task<IReadOnlyList<BillerInfo>> GetActiveBillersAsync(CancellationToken ct = default)
    {
        var billers = await db.Set<Biller>()
            .AsNoTracking()
            .Where(b => b.Active)
            .OrderBy(b => b.Code)
            .ToListAsync(ct);

        return billers.Select(BillerMapper.ToInfo).ToList();
    }

    public async Task EnsurePaymentAllowedAsync(
        string billerCode,
        Money amount,
        string customerReference,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new DomainException("Biller code is required.");

        if (string.IsNullOrWhiteSpace(customerReference))
            throw new DomainException("Customer reference is required.");

        if (amount is null)
            throw new DomainException("Amount is required.");

        var biller = await LoadBillerAsync(billerCode, ct);

        if (!biller.Active)
            throw new DomainException($"Biller '{biller.Code}' is currently disabled.");

        if (amount.Amount < biller.MinAmount.Amount || amount.Amount > biller.MaxAmount.Amount)
            throw new DomainException(
                $"Amount must be between {biller.MinAmount.Amount:0.00} and {biller.MaxAmount.Amount:0.00} EGP for {biller.Code}.");
    }

    public async Task EnsureInquiryAllowedAsync(
        string billerCode,
        string customerReference,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new DomainException("Biller code is required.");

        if (string.IsNullOrWhiteSpace(customerReference))
            throw new DomainException("Customer reference is required.");

        var biller = await LoadBillerAsync(billerCode, ct);

        if (!biller.Active)
            throw new DomainException($"Biller '{biller.Code}' is currently disabled.");

        if (!biller.SupportsInquiry)
            throw new DomainException($"Biller '{biller.Code}' does not support inquiry.");
    }

    private async Task<Biller> LoadBillerAsync(string billerCode, CancellationToken ct)
    {
        var normalized = billerCode.Trim().ToUpperInvariant();

        var biller = await db.Set<Biller>()
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Code == normalized, ct);

        if (biller is null)
            throw new DomainException($"Biller '{billerCode}' is not configured.");

        return biller;
    }
}