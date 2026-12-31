using System.Text.RegularExpressions;

namespace TeleVerktyg.Core;

public enum Restart { Never, PerLevel, PerRoom }

/// <summary>Ett objekt att numrera. Koordinater i meter.</summary>
public sealed record NumberItem(long Id, string Level, double LevelElevation, string Room, double X, double Y);

public sealed record NumberResult(Dictionary<long, string> Assigned, List<long> WithoutRoom);

/// <summary>
/// Mönster med fälten {plan}, {plannr}, {rum} och {nr}. {nr:3} ger 001, 002 ...
/// </summary>
public sealed class NumberPattern
{
    private static readonly Regex Token = new(@"\{(plan|plannr|rum|nr)(?::([1-9]))?\}", RegexOptions.IgnoreCase);
    private readonly string _pattern;

    private NumberPattern(string pattern) => _pattern = pattern;

    public bool UsesRoom => _pattern.Contains("{rum}", StringComparison.OrdinalIgnoreCase);

    public static NumberPattern Parse(string pattern)
    {
        pattern = pattern.Trim();
        if (Token.Replace(pattern, "").IndexOfAny(['{', '}']) >= 0
            || Token.Matches(pattern).Any(m => m.Groups[2].Success && !IsNumber(m)))
            throw new FormatException("Mönstret innehåller ett okänt fält. Använd {plan}, {plannr}, {rum} och {nr} eller {nr:3}.");
        if (!Token.Matches(pattern).Any(IsNumber))
            throw new FormatException("Mönstret måste innehålla löpnumret {nr}, till exempel {nr:3}.");
        return new NumberPattern(pattern);
    }

    public string Format(string level, string room, int number) => Token.Replace(_pattern, m =>
        m.Groups[1].Value.ToLowerInvariant() switch
        {
            "plan" => level,
            "plannr" => LevelNumber(level),
            "rum" => room,
            _ => number.ToString("D" + (m.Groups[2].Success ? m.Groups[2].Value : "1")),
        });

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
        var withoutRoom = new List<long>();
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
            if (item.Room.Length == 0 && pattern.UsesRoom)
            {
                withoutRoom.Add(item.Id);
                continue;
            }
            var key = restart switch
            {
                Restart.PerLevel => (item.Level, ""),
                Restart.PerRoom => (item.Level, item.Room),
                _ => ("", ""),
            };
            int number = next.GetValueOrDefault(key, start);
            string value;
            do value = pattern.Format(item.Level, item.Room, number++); while (!used.Add(value));
            next[key] = number;
            assigned[item.Id] = value;
        }
        return new NumberResult(assigned, withoutRoom);
    }
}
