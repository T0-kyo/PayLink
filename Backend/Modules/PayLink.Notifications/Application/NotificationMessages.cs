using System.Text.Json;
using PayLink.Notifications.Application.Templates;
using PayLink.Notifications.Domain;
using PayLink.Shared.ValueObjects;

namespace PayLink.Notifications.Application;

/// <summary>What we store (as JSON) in NOTIFICATIONS.payload.</summary>
internal sealed record NotificationPayload(string BillerCode, decimal Amount, decimal? Fee, string? Reason)
{
    public string ToJson() => JsonSerializer.Serialize(this);

    public static NotificationPayload FromJson(string json) =>
        JsonSerializer.Deserialize<NotificationPayload>(json)
        ?? throw new InvalidOperationException("Notification payload is empty.");
}

internal readonly record struct NotificationMessage(string Title, string Body);

/// <summary>
/// Turns a stored payload into the text we send, using the template configured for that trigger.
/// No wording lives in code: the text comes from the "NotificationTemplates" section.
/// </summary>
internal static class NotificationMessageBuilder
{
    public static NotificationMessage Build(
        NotificationTrigger trigger,
        string payloadJson,
        NotificationTemplates templates)
    {
        var payload = NotificationPayload.FromJson(payloadJson);
        var template = templates.For(trigger);

        return new NotificationMessage(
            NotificationTemplateRenderer.Render(template.Title, payload),
            NotificationTemplateRenderer.Render(template.Body, payload));
    }
}

/// <summary>
/// Replaces {Amount}, {BillerCode}, {Fee} and {Reason} in a template.
/// Text inside [[ ]] is dropped when a token in it has no value, which keeps optional
/// sentences (such as the failure reason or the service fee) out of the message when absent.
/// </summary>
internal static class NotificationTemplateRenderer
{
    private const string OptionalOpen = "[[";
    private const string OptionalClose = "]]";

    public static string Render(string template, NotificationPayload payload)
    {
        if (string.IsNullOrWhiteSpace(template))
            return string.Empty;

        var rendered = ResolveOptionalBlocks(template, payload);

        return ReplaceTokens(rendered, payload).Trim();
    }

    private static string ResolveOptionalBlocks(string template, NotificationPayload payload)
    {
        var result = template;

        while (true)
        {
            var start = result.IndexOf(OptionalOpen, StringComparison.Ordinal);
            if (start < 0)
                return result;

            var end = result.IndexOf(OptionalClose, start, StringComparison.Ordinal);
            if (end < 0)
                return result;

            var inner = result[(start + OptionalOpen.Length)..end];
            var keep = HasAllTokens(inner, payload);

            result = result[..start] + (keep ? inner : string.Empty) + result[(end + OptionalClose.Length)..];
        }
    }

    private static bool HasAllTokens(string block, NotificationPayload payload)
    {
        foreach (var token in TokenNames)
        {
            if (!block.Contains("{" + token + "}", StringComparison.Ordinal))
                continue;

            if (TokenValue(token, payload) is null)
                return false;
        }

        return true;
    }

    private static string ReplaceTokens(string template, NotificationPayload payload)
    {
        var result = template;

        foreach (var token in TokenNames)
        {
            var value = TokenValue(token, payload);
            result = result.Replace("{" + token + "}", value ?? string.Empty, StringComparison.Ordinal);
        }

        return result;
    }

    private static readonly string[] TokenNames = ["Amount", "BillerCode", "Fee", "Reason"];

    private static string? TokenValue(string token, NotificationPayload payload) => token switch
    {
        "Amount" => new Money(payload.Amount).ToString(),
        "BillerCode" => string.IsNullOrWhiteSpace(payload.BillerCode) ? null : payload.BillerCode,
        "Fee" => payload.Fee is { } fee ? new Money(fee).ToString() : null,
        "Reason" => string.IsNullOrWhiteSpace(payload.Reason) ? null : payload.Reason,
        _ => null
    };
}
