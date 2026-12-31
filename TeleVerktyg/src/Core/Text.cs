using System.Globalization;
using System.IO;
using System.Text;

namespace TeleVerktyg.Core;

/// <summary>Sorterar "A2" före "A10".</summary>
public sealed class NaturalComparer : IComparer<string?>
{
    public static readonly NaturalComparer Instance = new();

    public int Compare(string? a, string? b)
    {
        a ??= ""; b ??= "";
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                string na = TakeDigits(a, ref i), nb = TakeDigits(b, ref j);
                int c = na.Length != nb.Length ? na.Length.CompareTo(nb.Length) : string.CompareOrdinal(na, nb);
                if (c != 0) return c;
            }
            else
            {
                int c = char.ToUpperInvariant(a[i++]).CompareTo(char.ToUpperInvariant(b[j++]));
                if (c != 0) return c;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    private static string TakeDigits(string s, ref int i)
    {
        int start = i;
        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
        return s[start..i].TrimStart('0');
    }
}

public static class Numbers
{
    public static readonly CultureInfo Swedish = CultureInfo.GetCultureInfo("sv-SE");

    /// <summary>Tolkar tal med både decimalkomma och decimalpunkt.</summary>
    public static bool TryParse(string? text, out double value) =>
        double.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        && double.IsFinite(value);

    public static string Format(object? value) => value switch
    {
        null => "",
        double d => d.ToString("0.0", Swedish),
        _ => value.ToString() ?? "",
    };
}

public static class Csv
{
    /// <summary>Semikolonseparerat med BOM, så att svensk Excel öppnar filen rätt direkt.</summary>
    public static void Write(string path, IEnumerable<string> headers, IEnumerable<IEnumerable<object?>> rows) =>
        File.WriteAllText(path, Build(headers, rows), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

    public static string Build(IEnumerable<string> headers, IEnumerable<IEnumerable<object?>> rows)
    {
        var sb = new StringBuilder();
        AppendLine(sb, headers);
        foreach (var row in rows) AppendLine(sb, row);
        return sb.ToString();
    }

    private static void AppendLine(StringBuilder sb, IEnumerable<object?> cells) =>
        sb.Append(string.Join(';', cells.Select(c => Escape(Numbers.Format(c))))).Append("\r\n");

    private static string Escape(string s) =>
        s.IndexOfAny([';', '"', '\r', '\n']) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
}
