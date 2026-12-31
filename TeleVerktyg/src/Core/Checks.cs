namespace TeleVerktyg.Core;

public sealed record CheckItem(long Id, long TypeId, string Number, string Level, string Room, double X, double Y, double Z);

public sealed record Finding(long Id, string Problem);

public static class Checks
{
    public static List<Finding> Run(IReadOnlyList<CheckItem> items, double overlapMetres = 0.02)
    {
        var findings = new List<Finding>();
        foreach (var i in items)
        {
            if (string.IsNullOrWhiteSpace(i.Number)) findings.Add(new(i.Id, "Saknar nummer"));
            if (i.Room.Length == 0) findings.Add(new(i.Id, "Hittar inget rum"));
        }

        foreach (var g in items.Where(i => !string.IsNullOrWhiteSpace(i.Number))
                     .GroupBy(i => i.Number.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            findings.AddRange(g.Select(i => new Finding(i.Id, $"Samma nummer på {g.Count()} objekt")));

        // Svep längs x så att bara nära grannar jämförs.
        var overlapping = new HashSet<long>();
        foreach (var g in items.GroupBy(i => i.TypeId))
        {
            var sorted = g.OrderBy(i => i.X).ToList();
            for (int a = 0; a < sorted.Count; a++)
                for (int b = a + 1; b < sorted.Count && sorted[b].X - sorted[a].X <= overlapMetres; b++)
                    if (Math.Abs(sorted[a].Y - sorted[b].Y) <= overlapMetres
                        && Math.Abs(sorted[a].Z - sorted[b].Z) <= overlapMetres)
                    {
                        overlapping.Add(sorted[a].Id);
                        overlapping.Add(sorted[b].Id);
                    }
        }
        findings.AddRange(items.Where(i => overlapping.Contains(i.Id)).Select(i => new Finding(i.Id, "Ligger ovanpå likadant objekt")));
        return findings;
    }
}
