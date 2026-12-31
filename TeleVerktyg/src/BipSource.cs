using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using TeleVerktyg.Core;

namespace TeleVerktyg;

/// <summary>
/// Hämtar kodlistan från bipkoder.se högst en gång i veckan. Utan nätverk används
/// den senast hämtade listan, annars den som följer med tillägget.
/// </summary>
public static class BipSource
{
    private const string Url = "https://storage.googleapis.com/storage.infopack.io/bim-alliance/bipkoder-data/latest/typbeteckningar.json";
    private static readonly string CachePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TeleVerktyg", "bipkoder.json");
    private static (BipCatalog Catalog, string Origin)? _loaded;

    public static (BipCatalog Catalog, string Origin) Load() => _loaded ??= Read();

    private static (BipCatalog, string) Read()
    {
        if (!File.Exists(CachePath) || DateTime.Now - File.GetLastWriteTime(CachePath) > TimeSpan.FromDays(7)) TryDownload();
        try
        {
            return (BipCatalog.Parse(File.ReadAllText(CachePath)), $"hämtad {File.GetLastWriteTime(CachePath):yyyy-MM-dd}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException)
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("bip.json")!;
            return (BipCatalog.Parse(new StreamReader(stream).ReadToEnd()), "medföljande lista, BIP 3.0.3");
        }
    }

    private static void TryDownload()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            string json = Task.Run(() => http.GetStringAsync(Url)).GetAwaiter().GetResult();
            BipCatalog.Parse(json);   // spara aldrig en lista som inte går att läsa
            Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
            File.WriteAllText(CachePath, json);
        }
        catch (Exception) { /* offline, spärrat eller ändrat format: den lista som finns används */ }
    }
}
