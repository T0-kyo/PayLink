using System.Text.Json;
using PayLink.BillerCatalog.Domain;
using PayLink.Contracts.Billers;


namespace PayLink.BillerCatalog.Application.Mapping;

public static class BillerMapper
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static BillerInfo ToInfo(Biller biller)
    {
        return new BillerInfo(
            biller.Id,
            biller.Code,
            biller.Name,
            biller.ApiVersion,
            biller.MinAmount,
            biller.MaxAmount,
            ParseRequiredFields(biller.RequiredFieldsJson),
            biller.SupportsInquiry,
            biller.SupportsReconciliation,
            biller.Active);
    }

    private static IReadOnlyList<RequiredFieldInfo> ParseRequiredFields(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            var fields = JsonSerializer.Deserialize<List<RequiredFieldInfo>>(json, JsonOptions);
            return fields ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}