namespace TeleVerktyg.Core;

/// <summary>Punkt i meter samt höjden på det plan den hör till.</summary>
public readonly record struct CablePoint(double X, double Y, double Z, double LevelElevation);

public sealed record CableSettings(double TrayHeight, double ReservePerCable, double ExtraPercent);

public static class Cable
{
    /// <summary>
    /// Uppskattad kabellängd: från uttaget upp till kanalisationen, vinkelrätt längs
    /// x och y, eventuellt till annat plan, och ned till racket. Plus procentpåslag och reserv.
    /// </summary>
    public static double Estimate(CablePoint outlet, CablePoint rack, CableSettings s)
    {
        double outletTray = outlet.LevelElevation + s.TrayHeight;
        double rackTray = rack.LevelElevation + s.TrayHeight;
        double route = Math.Abs(outletTray - outlet.Z)
                     + Math.Abs(outlet.X - rack.X) + Math.Abs(outlet.Y - rack.Y)
                     + Math.Abs(outletTray - rackTray)
                     + Math.Abs(rackTray - rack.Z);
        return route * (1 + s.ExtraPercent / 100) + s.ReservePerCable;
    }

    /// <summary>Kortaste vägen till något av racken.</summary>
    public static (int Rack, double Length) Nearest(CablePoint outlet, IReadOnlyList<CablePoint> racks, CableSettings s) =>
        racks.Select((r, i) => (i, Estimate(outlet, r, s))).MinBy(t => t.Item2);
}
