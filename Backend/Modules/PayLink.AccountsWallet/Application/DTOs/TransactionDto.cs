using System.Text.Json.Serialization;
using PayLink.AccountsWallet.Domain.Enums;

namespace PayLink.AccountsWallet.Application.DTOs;

public sealed record TransactionDto(
    Guid Id,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] LedgerEntryType EntryType,
    decimal Amount,
    string Reference,
    DateTime CreatedAt);
