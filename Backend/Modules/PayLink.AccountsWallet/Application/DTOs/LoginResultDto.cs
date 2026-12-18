namespace PayLink.AccountsWallet.Application.DTOs;

public sealed record LoginResultDto(string AccessToken, string TokenType, DateTime ExpiresAtUtc);
