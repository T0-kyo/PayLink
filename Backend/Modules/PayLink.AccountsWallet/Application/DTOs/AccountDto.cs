using System.Text.Json.Serialization;
using PayLink.AccountsWallet.Domain.Enums;

namespace PayLink.AccountsWallet.Application.DTOs;

public sealed record AccountDto(
    Guid Id,
    Guid WalletId,
    string Phone,
    string Name,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] AccountType Type,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] VerificationLevel VerificationLevel,
    bool IsBlocked);
