using System.Text.Json;
using System.Text.RegularExpressions;

namespace TeleVerktyg.Core;

/// <summary>En typbeteckning från bipkoder.se. Code är TypeGroupID, t.ex. B3X1 för datauttag.</summary>
public sealed record BipEntry(string Key, string Code, string Name, string Group, string BsabWr, bool IsTele, int Digits = 2)
{
    public string Label => Code.Length == 0 ? Name : $"{Name} ({Code}) - {Group}";
}

public sealed class BipCatalog
{
    private static readonly string[] ElGroups = ["Kablar", "Kanalisation, förläggningsmaterial", "Skarvar och förbindningsdon"];

    public IReadOnlyList<BipEntry> Entries { get; }
    /// <summary>Koder som kan sättas på apparater.</summary>
    public IReadOnlyList<BipEntry> Devices { get; }

    private BipCatalog(List<BipEntry> entries)
    {
        Entries = entries;
        Devices = entries.Where(e => e.IsTele).OrderBy(e => e.Name, StringComparer.Create(Numbers.Swedish, true)).ThenBy(e => e.Code).ToList();
    }

    /// <summary>Läser typbeteckningar.json: disciplin, grupp, typbeteckning.</summary>
    public static BipCatalog Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var entries = new List<BipEntry>();
        foreach (var discipline in new[] { "Tele", "El" })
        {
            if (!doc.RootElement.TryGetProperty(discipline, out var groups)) continue;
            foreach (var group in groups.EnumerateObject())
            {
                if (discipline == "El" && !ElGroups.Contains(group.Name)) continue;
                foreach (var e in group.Value.EnumerateObject())
                {
                    // Små x är platshållare för löpnumret: xx = två siffror, xxx = tre. Några poster slutar på xy.
                    // Stort X hör till koden (B3X1 = datauttag).
                    string placeholder = Regex.Match(e.Name.Trim(), "x+y?$").Value;
                    var code = e.Name.Trim()[..^placeholder.Length];
                    entries.Add(new BipEntry(e.Name.Trim(), code, Text(e.Value, "underkategori"), group.Name.Trim(),
                        Text(e.Value, "BSABwr"), discipline == "Tele",
                        placeholder.Length == 0 ? 2 : placeholder.Length));
                }
            }
        }
        return entries.Any(e => e.IsTele) ? new BipCatalog(entries) : throw new FormatException("BIP-listan saknar telekoder.");
    }

    public BipEntry? ByKey(string key) => Entries.FirstOrDefault(e => e.Key == key);

    /// <summary>Hittar koden i ett TypeID ("B3X101"), ett objektnummer ("B3X101") eller enbart koden.</summary>
    public BipEntry? FromId(string id)
    {
        id = id.Trim();
        return Entries.Where(e => id.StartsWith(e.Code, StringComparison.OrdinalIgnoreCase)
                                  && id.Length - e.Code.Length is 0 or 2 or 3 or 4
                                  && id[Math.Min(id.Length, e.Code.Length)..].All(char.IsAsciiDigit))
            .MaxBy(e => e.Code.Length);
    }

    /// <summary>Föreslår kod utifrån familjens och typens namn. Null hellre än en osäker gissning.</summary>
    public BipEntry? Suggest(string name, bool isFireAlarm = false)
    {
        // En kod som redan står i namnet väger tyngst.
        foreach (Match m in Regex.Matches(name.ToUpperInvariant(), "(?<![A-Z0-9])[A-Z][0-9][A-Z][0-9](?:[0-9]{2,4})?(?![A-Z0-9])"))
            if (Devices.FirstOrDefault(e => e.Code == m.Value[..4]) is { } coded) return coded;

        string text = name.ToLowerInvariant();
        foreach (var (pattern, code, fireOnly) in BipRules.All)
            if ((!fireOnly || isFireAlarm) && Regex.IsMatch(text, pattern))
                return Devices.FirstOrDefault(e => e.Code == code);

        // Hela benämningen i namnet, om bara en kod har den.
        var hits = Devices.Where(e => e.Name.Length >= 9 && text.Contains(e.Name.ToLowerInvariant())).ToList();
        return hits.Count == 1 ? hits[0] : null;
    }

    /// <summary>Kod för en kabeltyp som användaren skrivit in.</summary>
    public BipEntry? Cable(string cableType)
    {
        string text = cableType.ToLowerInvariant();
        string? code = Regex.IsMatch(text, "fiber|\\bom[1-5]\\b|\\bos[12]\\b") ? "WH1"
            : Regex.IsMatch(text, "koax|coax") ? "WG4"
            : Regex.IsMatch(text, "\\bcat ?\\.?[5-8]|kat ?\\.?[5-8]|\\b[usf]+/?[uf]tp\\b|teleledning|telekabel") ? "WG3"
            : Regex.IsMatch(text, "knx|busskabel") ? "WF1" : null;
        return FromId(text.ToUpperInvariant()) ?? Entries.FirstOrDefault(e => e.Code == code);
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
}

/// <summary>Svenska och engelska ord i familjenamn. Ordningen är viktig: det mest specifika först.</summary>
public static class BipRules
{
    public static readonly (string Pattern, string Code, bool FireOnly)[] All =
    [
        ("magnetkontakt.*branddörr|branddörr.*magnetkontakt", "H7B1", false),
        ("branddörrstängning", "H7S2", false),
        ("rökdetektor med larmdon|smoke detector with sounder", "H1B5", false),
        ("linjerök|beam detector", "H1B7", false),
        ("sampl.*detektor|aspirat", "H1B4", false),
        ("multidetektor|flersensor|multi-?sensor", "H1B3", false),
        ("värmedetektor|heat detector", "H1B2", false),
        ("rökdetektor|smoke detector", "H1B1", false),
        ("larmtryckknapp|manual call point|pull station", "H1S1", false),
        ("brandlarms?central|fire alarm control panel", "H1K4", false),
        ("brandförsvarstabl", "H1S3", false),
        ("akustisk|siren|sounder|larmklocka", "H1P5", true),
        ("optisk|blixtljus|strobe|beacon", "H1P3", true),
        ("larmdon", "H1P2", true),
        ("utrymningshögtalare", "H6P5", false),
        ("magnetkontakt|magnetic contact", "H2B1", false),
        ("rörelsedetektor|motion detector|\\bpir\\b", "H2B2", false),
        ("glaskross|glass ?break", "H2B3", false),
        ("kortläsare|kodläsare|card reader", "H4B1", false),
        ("öppnaknapp|öppningsknapp|dörröppnarknapp|exit button", "H4S2", false),
        ("eltryckeslås", "H4X1", false),
        ("dörrcentral", "H4X4", false),
        ("övervakningskamera|\\bkamera|camera|cctv", "F3B1", false),
        ("projektionsduk|projection screen", "F3P3", false),
        ("projektor|projector", "F3P2", false),
        ("fiberuttag|fib(er|re) outlet", "B3X3", false),
        ("tv-?uttag|antennuttag|tv outlet", "F2X1", false),
        ("teleuttag|telefonuttag|(tele)?phone outlet", "B3X2", false),
        ("datauttag|nätverksuttag|data ?outlet|rj-?45", "B3X1", false),
        ("kopplingspanel|patch ?panel", "B3K3", false),
        ("högtalare|speaker", "F1P2", false),
        ("mikrofon|microphone", "F1B1", false),
        ("porttelefon|intercom", "E2B1", false),
        ("sekundärur|väggur\\b", "G1P2", false),
        ("nätverksswitch|network switch", "J2K3", false),
        ("teleskåp|korskopplingsskåp|väggskåp", "UH3", false),
        ("telestativ|korskopplingsstativ|\\b19\"? ?rack|\\brack\\b", "UA3", false),
    ];
}

public static class TypeIds
{
    /// <summary>
    /// Ger varje typ TypeID = kod + löpnummer med så många siffror som koden anger. Typer som redan har ett TypeID
    /// med rätt kod behåller det, och nummer som finns i projektet återanvänds inte.
    /// </summary>
    public static Dictionary<long, string> Assign(IEnumerable<(long TypeId, string Name, string Code, int Digits, string Current)> types,
        IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken.Select(t => t.Trim()), StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<long, string>();
        foreach (var t in types.OrderBy(t => t.Name, NaturalComparer.Instance).ThenBy(t => t.TypeId))
        {
            string current = t.Current.Trim();
            if (Regex.IsMatch(current, "^" + Regex.Escape(t.Code) + "[0-9]{2,3}$", RegexOptions.IgnoreCase))
            {
                result[t.TypeId] = current;
                continue;
            }
            int n = 1;
            string id;
            do id = t.Code + (n++).ToString("D" + t.Digits); while (!used.Add(id));
            result[t.TypeId] = id;
        }
        return result;
    }
}
