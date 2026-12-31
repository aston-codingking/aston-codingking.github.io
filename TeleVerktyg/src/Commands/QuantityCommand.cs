using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using TeleVerktyg.Core;
using TeleVerktyg.Revit;
using TeleVerktyg.Ui;

namespace TeleVerktyg.Commands;

[Transaction(TransactionMode.Manual)]
public sealed class QuantityCommand : TeleCommand
{
    private const string NoCable = "Nej", FromRack = "Uppskatta från rack som jag pekar ut",
        FromCircuits = "Hämta från elkretsar i modellen";

    private sealed record Line(string Phase, string Level, double Elevation, string Room, string Category, string Family,
        string Type, string Size, string Unit, string Bip, string Bsab);

    protected override string Title => "Mängdförteckning";

    protected override bool Run()
    {
        var w = Options("mangd", "Räknar objekt per plan och typ. Rivna objekt räknas inte.", "Räkna");
        var perRoom = w.AddCheck("rum", "Dela upp per rum", false);
        var perPhase = w.AddCheck("fas", "Dela upp per fas (skiljer befintligt från nytt)", false);
        var containment = w.AddCheck("kanalisation", "Ta med kabelstegar, rör och deras delar från hela modellen", true);
        var cables = w.AddChoice("kablar", "Ta med kablar", [NoCable, FromRack, FromCircuits], FromRack);
        if (w.ShowDialog() != true) return false;

        var devices = Devices.Collect(UiDoc, w.SelectedCategories, w.SelectedScope);
        var locator = new Locator(Doc);
        var (catalog, _) = BipSource.Load();
        string typeIdName = Settings.Get("numrera.typeid", "TypeID");
        var bip = new BipTypes(catalog, typeIdName);
        // Kodning per typ: slå upp en gång, inte för varje objekt.
        var codes = devices.DistinctBy(f => f.Symbol.Id).ToDictionary(f => f.Symbol.Id, f =>
        {
            // Oprövade förslag hör inte hemma i en mängdförteckning.
            var (entry, source) = bip.Find(f);
            if (source == "Förslag") entry = null;
            string id = bip.CurrentTypeId(f);
            return (Bip: id.Length > 0 ? id : entry?.Code ?? "", Bsab: Bsab(f.Symbol, entry));
        });
        var found = new List<(Line Line, long Id, double Amount)>();

        foreach (var f in devices)
        {
            var place = locator.Find(f);
            found.Add((new Line(Phase(f), place.Level, place.LevelElevationFeet, perRoom() ? place.Room : "",
                f.Category.Name, f.Symbol.FamilyName, f.Symbol.Name, "", "st", codes[f.Symbol.Id].Bip, codes[f.Symbol.Id].Bsab), f.Id.Value, 1));
        }

        double cableMetres = 0;
        CablePlan? plan = null;
        if (cables() != NoCable && devices.Count > 0)
        {
            plan = CablePlan.Ask(Owner, Doc, devices, route: cables() == FromRack);
            if (plan == null) return false;
            if (cables() == FromRack)
                foreach (var r in plan.Estimate(UiDoc, locator, devices)) AddCable(r.Device, r.Device, r.CableType, r.Length * r.Count);
            else
                foreach (var c in plan.Circuits(devices)) AddCable(c.Circuit, c.Device, c.CableType, c.Length);
        }

        if (containment())
        {
            foreach (var c in InModel(BuiltInCategory.OST_CableTray, BuiltInCategory.OST_Conduit).OfType<MEPCurve>())
            {
                var type = Doc.GetElement(c.GetTypeId()) as ElementType;
                double metres = (c.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH)?.AsDouble() ?? 0) * Devices.MetresPerFoot;
                var level = locator.LevelOf(c, 0);
                found.Add((new Line(Phase(c), level?.Name ?? "", level?.ProjectElevation ?? 0, "", c.Category.Name,
                    type?.FamilyName ?? "", type?.Name ?? "", Size(c), "m", TypeId(type), Bsab(type, catalog.FromId(TypeId(type)))), c.Id.Value, metres));
            }
            foreach (var f in InModel(BuiltInCategory.OST_CableTrayFitting, BuiltInCategory.OST_ConduitFitting).OfType<FamilyInstance>())
            {
                var level = locator.LevelOf(f, Devices.Position(f)?.Z ?? 0);
                found.Add((new Line(Phase(f), level?.Name ?? "", level?.ProjectElevation ?? 0, "", f.Category.Name,
                    f.Symbol.FamilyName, f.Symbol.Name, Size(f), "st", TypeId(f.Symbol), Bsab(f.Symbol, catalog.FromId(TypeId(f.Symbol)))), f.Id.Value, 1));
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
                var cells = new List<object?> { l.Level, l.Category, l.Family, l.Type, l.Size, l.Unit == "st" ? (int)sum : sum, l.Unit, l.Bip, l.Bsab };
                if (perRoom()) cells.Insert(1, l.Room);
                if (perPhase()) cells.Insert(0, l.Phase);
                return new ResultRow(g.Select(x => x.Id).ToList(), cells.ToArray());
            }).ToList();

        var headers = new List<string> { "Plan", "Kategori", "Familj", "Typ", "Storlek", "Mängd", "Enhet", "BIP", "BSABwr" };
        if (perRoom()) headers.Insert(1, "Rum");
        if (perPhase()) headers.Insert(0, "Fas");

        double containmentMetres = found.Where(x => x.Line.Unit == "m").Sum(x => x.Amount) - cableMetres;
        string summary = $"{devices.Count} apparater på {rows.Count} rader."
            + (containment() ? $" Kabelstegar och rör: {Math.Ceiling(containmentMetres)} m." : "")
            + (plan == null ? "" : $" Kabel: cirka {Math.Ceiling(cableMetres)} m. " + string.Join(" ", plan.Notes));
        ShowResult(summary, headers.ToArray(), rows);
        return true;

        // Kabeln räknas på planet där apparaten sitter.
        void AddCable(Element source, FamilyInstance device, string type, double metres)
        {
            var place = locator.Find(device);
            cableMetres += metres;
            found.Add((new Line(Phase(device), place.Level, place.LevelElevationFeet, perRoom() ? place.Room : "",
                "Kabel", "Till " + device.Category.Name, type, "", "m", catalog.Cable(type)?.Code ?? "", catalog.Cable(type)?.BsabWr ?? ""), source.Id.Value, metres));
        }

        string TypeId(Element? type) => type == null ? "" : Params.GetText(type, typeIdName);

        // Värdet i modellen går före BIP-listan.
        string Bsab(Element? type, BipEntry? entry) =>
            type != null && Params.GetText(type, "BSABwr") is { Length: > 0 } own ? own : entry?.BsabWr ?? "";

        string Phase(Element e) => perPhase() ? Doc.GetElement(e.CreatedPhaseId)?.Name ?? "" : "";
    }

    private static string Size(Element e) => e.get_Parameter(BuiltInParameter.RBS_CALCULATED_SIZE)?.AsString() ?? "";

    private IEnumerable<Element> InModel(params BuiltInCategory[] categories) =>
        new FilteredElementCollector(Doc).WherePasses(new ElementMulticategoryFilter(categories))
            .WhereElementIsNotElementType().Where(Devices.IsCurrent);
}
