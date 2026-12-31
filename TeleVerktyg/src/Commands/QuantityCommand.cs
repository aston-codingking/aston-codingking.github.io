using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using TeleVerktyg.Core;
using TeleVerktyg.Revit;
using TeleVerktyg.Ui;

namespace TeleVerktyg.Commands;

[Transaction(TransactionMode.Manual)]
public sealed class QuantityCommand : TeleCommand
{
    private sealed record Line(string Phase, string Level, double Elevation, string Room, string Category, string Family,
        string Type, string Size, string Unit);

    protected override string Title => "Mängdförteckning";

    protected override bool Run()
    {
        var w = Options("mangd", "Räknar objekt per plan och typ. Rivna objekt räknas inte.", "Räkna");
        var perRoom = w.AddCheck("rum", "Dela upp per rum", false);
        var perPhase = w.AddCheck("fas", "Dela upp per fas (skiljer befintligt från nytt)", false);
        var containment = w.AddCheck("kanalisation", "Ta med kabelstegar, rör och deras delar från hela modellen", true);
        if (w.ShowDialog() != true) return false;

        var devices = Devices.Collect(UiDoc, w.SelectedCategories, w.SelectedScope);
        var locator = new Locator(Doc);
        var found = new List<(Line Line, long Id, double Amount)>();

        foreach (var f in devices)
        {
            var place = locator.Find(f);
            found.Add((new Line(Phase(f), place.Level, place.LevelElevationFeet, perRoom() ? place.Room : "",
                f.Category.Name, f.Symbol.FamilyName, f.Symbol.Name, "", "st"), f.Id.Value, 1));
        }

        if (containment())
        {
            foreach (var c in InModel(BuiltInCategory.OST_CableTray, BuiltInCategory.OST_Conduit).OfType<MEPCurve>())
            {
                var type = Doc.GetElement(c.GetTypeId()) as ElementType;
                double metres = (c.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH)?.AsDouble() ?? 0) * Devices.MetresPerFoot;
                var level = locator.LevelOf(c, 0);
                found.Add((new Line(Phase(c), level?.Name ?? "", level?.ProjectElevation ?? 0, "", c.Category.Name,
                    type?.FamilyName ?? "", type?.Name ?? "", Size(c), "m"), c.Id.Value, metres));
            }
            foreach (var f in InModel(BuiltInCategory.OST_CableTrayFitting, BuiltInCategory.OST_ConduitFitting).OfType<FamilyInstance>())
            {
                var level = locator.LevelOf(f, Devices.Position(f)?.Z ?? 0);
                found.Add((new Line(Phase(f), level?.Name ?? "", level?.ProjectElevation ?? 0, "", f.Category.Name,
                    f.Symbol.FamilyName, f.Symbol.Name, Size(f), "st"), f.Id.Value, 1));
            }
        }
        if (found.Count == 0) throw new UserException("Hittade inga objekt med de valen.");

        var natural = NaturalComparer.Instance;
        var rows = found.GroupBy(x => x.Line)
            .OrderBy(g => g.Key.Phase, natural).ThenBy(g => g.Key.Elevation).ThenBy(g => g.Key.Level, natural)
            .ThenBy(g => g.Key.Room, natural).ThenBy(g => g.Key.Category, natural).ThenBy(g => g.Key.Family, natural)
            .ThenBy(g => g.Key.Type, natural).ThenBy(g => g.Key.Size, natural)
            .Select(g =>
            {
                var l = g.Key;
                double sum = g.Sum(x => x.Amount);
                var cells = new List<object?> { l.Level, l.Category, l.Family, l.Type, l.Size, l.Unit == "st" ? (int)sum : sum, l.Unit };
                if (perRoom()) cells.Insert(1, l.Room);
                if (perPhase()) cells.Insert(0, l.Phase);
                return new ResultRow(g.Select(x => x.Id).ToList(), cells.ToArray());
            }).ToList();

        var headers = new List<string> { "Plan", "Kategori", "Familj", "Typ", "Storlek", "Mängd", "Enhet" };
        if (perRoom()) headers.Insert(1, "Rum");
        if (perPhase()) headers.Insert(0, "Fas");

        double containmentMetres = found.Where(x => x.Line.Unit == "m").Sum(x => x.Amount);
        string summary = $"{devices.Count} apparater på {rows.Count} rader."
            + (containment() ? $" Kabelstegar och rör: {Math.Ceiling(containmentMetres)} m." : "");
        ShowResult(summary, headers.ToArray(), rows);
        return true;

        string Phase(Element e) => perPhase() ? Doc.GetElement(e.CreatedPhaseId)?.Name ?? "" : "";
    }

    private static string Size(Element e) => e.get_Parameter(BuiltInParameter.RBS_CALCULATED_SIZE)?.AsString() ?? "";

    private IEnumerable<Element> InModel(params BuiltInCategory[] categories) =>
        new FilteredElementCollector(Doc).WherePasses(new ElementMulticategoryFilter(categories))
            .WhereElementIsNotElementType().Where(Devices.IsCurrent);
}
