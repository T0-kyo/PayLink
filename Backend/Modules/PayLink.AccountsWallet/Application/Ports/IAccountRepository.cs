using PayLink.AccountsWallet.Domain.Entities;

namespace PayLink.AccountsWallet.Application.Ports;

/// <summary>Repositories only modify the shared context – they NEVER call SaveChangesAsync (guardrail #4).</summary>
public interface IAccountRepository
{
    Task<Account?> GetByIdAsync(Guid accountId, CancellationToken ct);
    Task<Account?> GetByPhoneAsync(string phone, CancellationToken ct);
    Task<bool> ExistsByPhoneAsync(string phone, CancellationToken ct);
    void Add(Account account);
}
