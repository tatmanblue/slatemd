using System.Text.Json;
using System.Text.Json.Serialization;

namespace SlateMD;

internal sealed record EditorPreferences
{
    [JsonConverter(typeof(JsonStringEnumConverter<ColorTheme>))]
    public ColorTheme Theme { get; init; }

    [JsonConverter(typeof(JsonStringEnumConverter<DocumentMode>))]
    public DocumentMode Mode { get; init; }
    public double SplitFraction { get; init; } = 0.5;
    public bool Outline { get; init; } = true;
    public bool Wrap { get; init; } = true;
    public bool LineNumbers { get; init; } = true;
    public bool Monospace { get; init; } = true;
    public int Zoom { get; init; } = 100;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlateMD", "settings.json");

    public static EditorPreferences Load(string path)
    {
        try
        {
            EditorPreferences? settings = JsonSerializer.Deserialize<EditorPreferences>(File.ReadAllText(path));
            return settings is not null && Enum.IsDefined(settings.Mode) ? settings : new();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A read-only profile must not block shutdown.
        }
    }
}
