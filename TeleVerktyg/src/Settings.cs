using System.IO;
using System.Text.Json;

namespace TeleVerktyg;

/// <summary>Minns senaste val i %AppData%\TeleVerktyg\installningar.json.</summary>
public static class Settings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TeleVerktyg", "installningar.json");
    private static readonly Dictionary<string, string> Values = Load();

    public static string Get(string key, string fallback) => Values.GetValueOrDefault(key, fallback);
    public static void Set(string key, string value) => Values[key] = value;

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Values));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* valen glöms, inget mer */ }
    }

    private static Dictionary<string, string> Load()
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }
}
