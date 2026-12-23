using System.Text.Json;

namespace AuFileExplorer.Tests.Fixtures;

public sealed record SearchGold(int Revision, GoldQuery[] Queries)
{
    public static SearchGold Load()
    {
        using var stream = typeof(SearchGold).Assembly.GetManifestResourceStream(typeof(SearchGold), "search-gold.json")
            ?? throw new InvalidDataException("Missing search-gold.json.");
        return JsonSerializer.Deserialize<SearchGold>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true
        }) ?? throw new InvalidDataException("Empty search-gold.json.");
    }
}

public sealed record GoldQuery(
    string Scope, string Mode, string Text, Dictionary<string, JsonElement> Filters, bool Ocr,
    Dictionary<string, string> Matches, Dictionary<string, string> Excluded);
