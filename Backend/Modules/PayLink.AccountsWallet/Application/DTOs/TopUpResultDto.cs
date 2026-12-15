using System.Text.Json.Serialization;
using PayLink.AccountsWallet.Domain.Enums;

namespace PayLink.AccountsWallet.Application.DTOs;

public sealed record TopUpResultDto(
    Guid TopUpId,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] TopUpStatus Status,
    string? FailureReason);
