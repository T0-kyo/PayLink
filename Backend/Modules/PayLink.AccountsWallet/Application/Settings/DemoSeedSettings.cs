namespace PayLink.AccountsWallet.Application.Settings;

/// <summary>
/// Optional demo account seeding controlled strictly via environment variables / local .env / user-secrets.
/// Keep passwords OUT of Git (leave Enabled=false and Accounts=[] in appsettings.json).
/// </summary>
public sealed class DemoSeedSettings
{
    public const string SectionName = "DemoSeed";

    public bool Enabled { get; init; }

    public List<DemoAccountSeed> Accounts { get; init; } = [];
}

public sealed class DemoAccountSeed
{
    public string Phone { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
    public string Role { get; init; } = "Customer";
    public bool Verified { get; init; }
    public decimal InitialBalance { get; init; }
}
