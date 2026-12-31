using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TeleVerktyg.Core;
using TeleVerktyg.Revit;
using TeleVerktyg.Ui;

namespace TeleVerktyg.Commands;

public sealed record CableRun(FamilyInstance Device, FamilyInstance Rack, double Length, int Count, string CableType);

/// <summary>Kabelinställningar och beräkning som delas av Kabellängder och Mängdförteckning.</summary>
public sealed class CablePlan
{
    private const string FixedCount = "(samma för alla)", FromCategory = "(per kategori nedan)", Unknown = "Kabeltyp ej angiven";

    private readonly Document _doc;
    private readonly Func<FamilyInstance, string> _cableType;
    private Func<double> _height = () => 0, _reserve = () => 0, _extra = () => 0, _count = () => 1;
    private Func<string> _countParameter = () => FixedCount;

    public List<string> Notes { get; } = [];

    private CablePlan(Document doc, OptionsWindow w, List<FamilyInstance> devices, bool route)
    {
        _doc = doc;
        if (route)
        {
            _height = w.AddNumber("hojd", "Kanalisationens höjd över golv (m)", 2.7, 0);
            _reserve = w.AddNumber("reserv", "Reserv per kabel, båda ändar tillsammans (m)", 5, 0);
            _extra = w.AddNumber("tillagg", "Påslag för omvägar (%)", 10, 0);
            _count = w.AddNumber("antal", "Kablar per uttag", 1, 0, whole: true);
            _countParameter = w.AddChoice("antalparameter", "Eller läs antal kablar från parameter",
                [FixedCount, .. Params.CountNames(devices)], FixedCount);
        }
        var typeParameter = w.AddChoice("typparameter", "Läs kabeltyp från parameter",
            [FromCategory, .. Params.AnyTextNames(devices)], FromCategory);
        var perCategory = devices.Select(d => d.Category).DistinctBy(c => c.Id).OrderBy(c => c.Name)
            .ToDictionary(c => c.Id, c => w.AddText("typ." + c.BuiltInCategory, $"Kabeltyp för {c.Name}", ""));
        _cableType = f =>
        {
            string own = typeParameter() == FromCategory ? "" : Params.GetInstanceOrTypeText(f, typeParameter()).Trim();
            if (own.Length == 0 && perCategory.TryGetValue(f.Category.Id, out var fallback)) own = fallback().Trim();
            return own.Length == 0 ? Unknown : own;
        };
    }

    /// <summary>Visar inställningarna. Null om användaren avbröt.</summary>
    public static CablePlan? Ask(IntPtr owner, Document doc, List<FamilyInstance> devices, bool route)
    {
        var w = new OptionsWindow(owner, "kabel", "Kabel", route
            ? "Räknar vinkelrätt via kanalisationen till närmaste rack. Du pekar ut racken i nästa steg."
            : "Längderna hämtas från kretsarna i modellen.", route ? "Välj rack" : "Räkna");
        var plan = new CablePlan(doc, w, devices, route);
        return w.ShowDialog() == true ? plan : null;
    }

    public List<CableRun> Estimate(UIDocument uidoc, Locator locator, List<FamilyInstance> devices)
    {
        var racks = uidoc.Selection
            .PickObjects(ObjectType.Element, new InstanceFilter(), "Välj ett eller flera rack och klicka på Finish uppe till vänster")
            .Select(r => _doc.GetElement(r)).OfType<FamilyInstance>().ToList();
        if (racks.Count == 0) throw new UserException("Inget rack valdes.");
        var points = racks.Select(r => Point(locator, r) ?? throw new UserException($"Racket med id {r.Id} saknar position.")).ToList();
        var rackIds = racks.Select(r => r.Id).ToHashSet();
        var settings = new CableSettings(_height(), _reserve(), _extra());

        var runs = new List<CableRun>();
        int noPosition = 0, noCount = 0;
        foreach (var f in devices.Where(d => !rackIds.Contains(d.Id)))
        {
            if (Point(locator, f) is not { } point) { noPosition++; continue; }
            var (rack, length) = Cable.Nearest(point, points, settings);
            int n = (int)_count();
            if (_countParameter() != FixedCount)
            {
                if (Params.GetCount(f, _countParameter()) is { } own and >= 0) n = own;
                else noCount++;
            }
            runs.Add(new CableRun(f, racks[rack], length, n, _cableType(f)));
        }
        Notes.Add("Kabellängderna är uppskattningar och följer inte ritade stegar.");
        if (noCount > 0) Notes.Add($"{noCount} uttag saknar värde i \"{_countParameter()}\" och räknas med {(int)_count()} kablar.");
        if (noPosition > 0) Notes.Add($"{noPosition} objekt utan position är inte med.");
        return runs;
    }

    /// <summary>Kretsar som innehåller någon av apparaterna. Längden är den Revit själv räknat fram.</summary>
    public List<(ElectricalSystem Circuit, FamilyInstance Device, double Length, string CableType)> Circuits(List<FamilyInstance> devices)
    {
        var byId = devices.ToDictionary(d => d.Id);
        var result = new List<(ElectricalSystem, FamilyInstance, double, string)>();
        int noLength = 0;
        foreach (var c in new FilteredElementCollector(_doc).OfClass(typeof(ElectricalSystem)).Cast<ElectricalSystem>())
        {
            var device = c.Elements.Cast<Element>().Select(e => byId.GetValueOrDefault(e.Id)).FirstOrDefault(f => f != null);
            if (device == null) continue;
            double metres = (c.get_Parameter(BuiltInParameter.RBS_ELEC_CIRCUIT_LENGTH_PARAM)?.AsDouble() ?? 0) * Devices.MetresPerFoot;
            if (metres <= 0) { noLength++; continue; }
            result.Add((c, device, metres, _cableType(device)));
        }
        if (noLength > 0) Notes.Add($"{noLength} kretsar saknar längd, oftast för att de inte är kopplade till en central, och är inte med.");
        if (result.Count == 0) Notes.Add("Inga kretsar med längd hittades för de valda apparaterna.");
        return result;
    }

    private static CablePoint? Point(Locator locator, FamilyInstance f)
    {
        if (Devices.Position(f) is not { } p) return null;
        const double m = Devices.MetresPerFoot;
        return new CablePoint(p.X * m, p.Y * m, p.Z * m, (locator.LevelOf(f, p.Z)?.ProjectElevation ?? 0) * m);
    }

    private sealed class InstanceFilter : ISelectionFilter
    {
        public bool AllowElement(Element e) => e is FamilyInstance;
        public bool AllowReference(Reference reference, XYZ position) => false;
    }
}
