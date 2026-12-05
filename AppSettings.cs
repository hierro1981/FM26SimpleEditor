using System.Text.Json;

namespace FM26SimpleEditor;

public sealed record AppSettings(string Language = "it", int RecommendationCount = 10, bool ShowNotes = true, bool CheckUpdates = true)
{
    public string[] PlayerSearchColumns { get; init; } = Array.Empty<string>();
    public const string FileName = "FM26SimpleEditor.config.json";
    public static bool HasLanguage(string directory)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, FileName)));
            return doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("language", out var value) && value.ValueKind == JsonValueKind.String &&
                value.GetString() is "it" or "en" or "fr" or "de";
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or JsonException) { return false; }
    }
    public static AppSettings Load(string directory)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, FileName)));
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                var root = document.RootElement;
                string language = root.TryGetProperty("language", out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is "it" or "en" or "fr" or "de" ? value.GetString()! : "it";
                int count = root.TryGetProperty("recommendationCount", out var number) && number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out int n) && n is >= 1 and <= 100 ? n : 10;
                bool notes = !root.TryGetProperty("showNotes", out var nvalue) || nvalue.ValueKind != JsonValueKind.False;
                bool updates = !root.TryGetProperty("checkUpdates", out var uvalue) || uvalue.ValueKind != JsonValueKind.False;
                var columns = root.TryGetProperty("playerSearchColumns", out var c) && c.ValueKind == JsonValueKind.Array
                    ? c.EnumerateArray().Where(a => a.ValueKind == JsonValueKind.String).Select(a => a.GetString()!)
                        .Intersect(Labels.SearchAttributes, StringComparer.Ordinal).ToArray() : [];
                return new(language, count, notes, updates) { PlayerSearchColumns = columns.Length == 0 ? Array.Empty<string>() : columns };
            }
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or JsonException) { }
        return new("it");
    }
    public static void Save(string directory, string language) => Save(directory, Load(directory) with { Language = language });
    public static void Save(string directory, AppSettings settings)
    {
        string language = settings.Language;
        if (settings.RecommendationCount is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(settings));
        if (language is not ("it" or "en" or "fr" or "de")) throw new ArgumentException("Unsupported language", nameof(language));
        Directory.CreateDirectory(directory);
        string destination = Path.Combine(directory, FileName);
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new { language, recommendationCount = settings.RecommendationCount, showNotes = settings.ShowNotes, checkUpdates = settings.CheckUpdates, playerSearchColumns = settings.PlayerSearchColumns }, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, destination, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public static class UiNotes { public static bool Show = true; }
public static class TextSearch
{
    public static bool Contains(string? text, string? query) => System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(text ?? "", query ?? "", System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
}
