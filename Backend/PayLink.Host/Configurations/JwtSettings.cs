using System.ComponentModel.DataAnnotations;

namespace PayLink.Host.Configuration;

/// <summary>
/// Options Pattern (guardrail #2). Section "Jwt" in configuration.
/// Supply <see cref="SigningKey"/> via environment variable (Jwt__SigningKey), .env, or user-secrets – never commit real secrets to Git.
/// </summary>
public sealed class JwtSettings
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; init; } = string.Empty;

    [Required]
    public string Audience { get; init; } = string.Empty;

    [Required, MinLength(32, ErrorMessage = "Jwt:SigningKey must be at least 32 characters long.")]
    public string SigningKey { get; init; } = string.Empty;

    [Range(5, 1440)]
    public int ExpiryMinutes { get; init; }
}
