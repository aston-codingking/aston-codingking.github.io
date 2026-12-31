using System.Text.RegularExpressions;

namespace TeleVerktyg.Core;

public enum Restart { Never, PerLevel, PerRoom, PerCode }

/// <summary>Ett objekt att numrera. Koordinater i meter.</summary>
public sealed record NumberItem(long Id, string Level, double LevelElevation, string Room, double X, double Y,
    string Bip = "", string TypeId = "", int BipDigits = 2);

public sealed record NumberResult(Dictionary<long, string> Assigned, Dictionary<long, string> Skipped);

/// <summary>
/// Mönster med fälten {bip}, {typeid}, {plan}, {plannr}, {rum} och {nr}. {nr:4} ger 0001, 0002 ...
/// Efter {bip} får {nr} utan siffra så många siffror som BIP-kodens x anger: B3X1xx ger B3X101.
/// </summary>
public sealed class NumberPattern
{
    private static readonly Regex Token = new(@"\{(bip|typeid|plan|plannr|rum|nr)(?::([1-9]))?\}", RegexOptions.IgnoreCase);
    private readonly string _pattern;

    private NumberPattern(string pattern) => _pattern = pattern;

    public bool UsesRoom => _pattern.Contains("{rum}", StringComparison.OrdinalIgnoreCase);

    public bool UsesBip => Token.Matches(_pattern).Any(m => m.Groups[1].Value.ToLowerInvariant() is "bip" or "typeid");

    public static NumberPattern Parse(string pattern)
    {
        pattern = pattern.Trim();
        if (Token.Replace(pattern, "").IndexOfAny(['{', '}']) >= 0
            || Token.Matches(pattern).Any(m => m.Groups[2].Success && !IsNumber(m)))
            throw new FormatException("Mönstret innehåller ett okänt fält. Använd {bip}, {typeid}, {plan}, {plannr}, {rum} och {nr} eller {nr:3}.");
        if (!Token.Matches(pattern).Any(IsNumber))
            throw new FormatException("Mönstret måste innehålla löpnumret {nr}, till exempel {bip}{nr}.");
        return new NumberPattern(pattern);
    }

    public string Format(NumberItem item, int number) => Token.Replace(_pattern, m =>
        m.Groups[1].Value.ToLowerInvariant() switch
        {
            "bip" => item.Bip,
            "typeid" => item.TypeId,
            "plan" => item.Level,
            "plannr" => LevelNumber(item.Level),
            "rum" => item.Room,
            _ => number.ToString("D" + (m.Groups[2].Success ? m.Groups[2].Value : UsesBip ? item.BipDigits.ToString() : "1")),
        });

    /// <summary>Har numret fler siffror efter koden än BIP anger?</summary>
    public static bool IsOverflow(string value, string code, int digits) =>
        value.StartsWith(code, StringComparison.OrdinalIgnoreCase) && value.Length - code.Length > digits;

    /// <summary>"Plan 10" blir "10". Saknas siffror används hela namnet.</summary>
    public static string LevelNumber(string level)
    {
        var m = Regex.Match(level, "[0-9]+");
        return m.Success ? m.Value : level;
    }

    private static bool IsNumber(Match m) => m.Groups[1].Value.Equals("nr", StringComparison.OrdinalIgnoreCase);
}

public static class Numbering
{
    /// <summary>
    /// Numrerar plan för plan, rum för rum och inom rummet uppifrån och ned, vänster till höger.
    /// Nummer som redan är upptagna hoppas över, så resultatet är alltid unikt.
    /// </summary>
    public static NumberResult Assign(IEnumerable<NumberItem> items, NumberPattern pattern, int start,
        Restart restart, IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken.Select(t => t.Trim()), StringComparer.OrdinalIgnoreCase);
        var assigned = new Dictionary<long, string>();
        var skipped = new Dictionary<long, string>();
        var next = new Dictionary<(string, string), int>();

        var ordered = items
            .OrderBy(i => i.LevelElevation)
            .ThenBy(i => i.Level, NaturalComparer.Instance)
            .ThenBy(i => i.Room.Length == 0)
            .ThenBy(i => i.Room, NaturalComparer.Instance)
            .ThenByDescending(i => Math.Round(i.Y))   // rader om 1 m
            .ThenBy(i => i.X)
            .ThenBy(i => i.Id);

        foreach (var item in ordered)
        {
            string? reason = item.Bip.Length == 0 && pattern.UsesBip ? "saknar BIP-kod"
                : item.Room.Length == 0 && pattern.UsesRoom ? "hittar inget rum" : null;
            if (reason != null)
            {
                skipped[item.Id] = reason;
                continue;
            }
            var key = restart switch
            {
                Restart.PerLevel => (item.Level, ""),
                Restart.PerCode => (item.Bip, ""),
                Restart.PerRoom => (item.Level, item.Room),
                _ => ("", ""),
            };
            int number = next.GetValueOrDefault(key, start);
            string value;
            do value = pattern.Format(item, number++); while (!used.Add(value));
            next[key] = number;
            assigned[item.Id] = value;
        }
        return new NumberResult(assigned, skipped);
    }
}
