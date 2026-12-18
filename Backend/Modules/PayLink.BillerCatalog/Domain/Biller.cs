using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerCatalog.Domain;

public class Biller : BaseEntity
{
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string ApiVersion { get; private set; } = "v1";
    public Money MinAmount { get; private set; } = new(0m);
    public Money MaxAmount { get; private set; } = new(0m);
    public string RequiredFieldsJson { get; private set; } = "[]";
    public bool SupportsInquiry { get; private set; }
    public bool SupportsReconciliation { get; private set; }
    public bool Active { get; private set; }

    // Required by EF Core
    private Biller() { }

    public Biller(
        string code,
        string name,
        Money minAmount,
        Money maxAmount,
        string requiredFieldsJson,
        bool supportsInquiry,
        bool supportsReconciliation,
        string apiVersion = "v1")
    {
        var normalizedCode = NormalizeCode(code);
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Biller name is required.");
        if (minAmount is null || maxAmount is null)
            throw new DomainException("Min and max amounts are required.");
        if (minAmount.Amount <= 0)
            throw new DomainException("Min amount must be greater than zero.");
        if (minAmount.Amount > maxAmount.Amount)
            throw new DomainException("Min amount cannot exceed max amount.");
        if (string.IsNullOrWhiteSpace(requiredFieldsJson))
            throw new DomainException("Required fields definition is required.");

        Code = normalizedCode;
        Name = name.Trim();
        MinAmount = minAmount;
        MaxAmount = maxAmount;
        RequiredFieldsJson = requiredFieldsJson.Trim();
        SupportsInquiry = supportsInquiry;
        SupportsReconciliation = supportsReconciliation;
        ApiVersion = string.IsNullOrWhiteSpace(apiVersion) ? "v1" : apiVersion.Trim();
        Active = true;
    }

    public void Update(
        string name,
        Money minAmount,
        Money maxAmount,
        string requiredFieldsJson,
        bool supportsInquiry,
        bool supportsReconciliation,
        string apiVersion)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Biller name is required.");
        if (minAmount is null || maxAmount is null)
            throw new DomainException("Min and max amounts are required.");
        if (minAmount.Amount <= 0)
            throw new DomainException("Min amount must be greater than zero.");
        if (minAmount.Amount > maxAmount.Amount)
            throw new DomainException("Min amount cannot exceed max amount.");
        if (string.IsNullOrWhiteSpace(requiredFieldsJson))
            throw new DomainException("Required fields definition is required.");

        Name = name.Trim();
        MinAmount = minAmount;
        MaxAmount = maxAmount;
        RequiredFieldsJson = requiredFieldsJson.Trim();
        SupportsInquiry = supportsInquiry;
        SupportsReconciliation = supportsReconciliation;
        ApiVersion = string.IsNullOrWhiteSpace(apiVersion) ? "v1" : apiVersion.Trim();
        MarkAsUpdated();
    }

    public void Activate()
    {
        if (Active) return;
        Active = true;
        MarkAsUpdated();
    }

    public void Deactivate()
    {
        if (!Active) return;
        Active = false;
        MarkAsUpdated();
    }

    private static string NormalizeCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainException("Biller code is required.");
        return code.Trim().ToUpperInvariant();
    }
}