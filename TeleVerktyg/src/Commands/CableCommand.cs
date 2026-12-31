using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;
using TeleVerktyg.Core;
using TeleVerktyg.Revit;
using TeleVerktyg.Ui;

namespace TeleVerktyg.Commands;

[Transaction(TransactionMode.Manual)]
public sealed class CableCommand : TeleCommand
{
    private const string FixedCount = "(samma för alla)", DoNotWrite = "(skriv inte)";

    protected override string Title => "Kabellängder";

    protected override bool Run()
    {
        var all = AllInModel().ToList();
        var w = Options("kabel", "Räknar vinkelrät väg via kanalisationen till närmaste rack. Du pekar ut racken i nästa steg.", "Välj rack");
        var height = w.AddNumber("hojd", "Kanalisationens höjd över golv (m)", 2.7, 0);
        var reserve = w.AddNumber("reserv", "Reserv per kabel, båda ändar tillsammans (m)", 5, 0);
        var extra = w.AddNumber("tillagg", "Påslag för omvägar (%)", 10, 0);
        var max = w.AddNumber("max", "Varna över (m)", 90, 1);
        var count = w.AddNumber("antal", "Kablar per uttag", 1, 0, whole: true);
        var countParameter = w.AddChoice("antalparameter", "Eller läs antal kablar från parameter",
            [FixedCount, .. Params.CountNames(all)], FixedCount);
        var parameter = w.AddChoice("parameter", "Skriv längden till parameter", [DoNotWrite, .. Params.LengthNames(all)], DoNotWrite);
        if (w.ShowDialog() != true) return false;

        // Läs urvalet innan racken pekas ut, eftersom markeringen då kan ändras.
        var devices = CollectOrStop(w);
        var racks = UiDoc.Selection
            .PickObjects(ObjectType.Element, new InstanceFilter(), "Välj ett eller flera rack och klicka på Finish uppe till vänster")
            .Select(r => Doc.GetElement(r)).OfType<FamilyInstance>().ToList();
        if (racks.Count == 0) throw new UserException("Inget rack valdes.");

        string mark = Settings.Get("numrera.parameter", Params.MarkName);
        var locator = new Locator(Doc);
        var rackPoints = racks.Select(r => Point(r) ?? throw new UserException($"Racket {RackName(r)} saknar position.")).ToList();
        var settings = new CableSettings(height(), reserve(), extra());
        var rackIds = racks.Select(r => r.Id).ToHashSet();

        var rows = new List<ResultRow>();
        var lengths = new Dictionary<long, object>();
        double total = 0;
        int cables = 0, tooLong = 0, noPosition = 0, countMissing = 0;
        foreach (var f in devices.Where(d => !rackIds.Contains(d.Id)))
        {
            if (Point(f) is not { } point) { noPosition++; continue; }
            var (rack, length) = Cable.Nearest(point, rackPoints, settings);
            int n = (int)count();
            if (countParameter() != FixedCount)
            {
                if (Params.GetCount(f, countParameter()) is { } own and >= 0) n = own;
                else countMissing++;
            }
            bool over = length > max();
            if (over) tooLong++;
            total += length * n;
            cables += n;
            lengths[f.Id.Value] = Math.Round(length, 1);
            var place = locator.Find(f);
            rows.Add(new ResultRow([f.Id.Value], Params.GetText(f, mark), place.Level, place.Room, Devices.TypeName(f),
                RackName(racks[rack]), length, n, length * n, over ? $"Över {max()} m" : "OK"));
        }
        if (rows.Count == 0) throw new UserException("Det finns inga uttag att räkna på utöver racken.");

        string summary = $"{rows.Count} uttag, {cables} kablar, totalt cirka {Math.Ceiling(total)} m. "
            + (tooLong > 0 ? $"{tooLong} uttag ligger över {max()} m. " : $"Alla uttag ligger inom {max()} m. ")
            + "Längderna är uppskattningar och följer inte ritade stegar.";
        if (countMissing > 0) summary += $" {countMissing} uttag saknar värde i \"{countParameter()}\" och räknas med {(int)count()} kablar.";
        if (noPosition > 0) summary += $" {noPosition} objekt utan position är inte med.";

        bool write = parameter() != DoNotWrite;
        if (ShowResult(summary, ["Nummer", "Plan", "Rum", "Typ", "Rack", "Längd (m)", "Kablar", "Totalt (m)", "Status"], rows,
                write ? $"Skriv längd till \"{parameter()}\"" : null) == ResultAction.Apply)
            Write(parameter(), lengths);
        return true;

        CablePoint? Point(FamilyInstance f)
        {
            if (Devices.Position(f) is not { } p) return null;
            double level = locator.LevelOf(f, p.Z)?.ProjectElevation ?? 0;
            const double m = Devices.MetresPerFoot;
            return new CablePoint(p.X * m, p.Y * m, p.Z * m, level * m);
        }

        string RackName(FamilyInstance r) => Params.GetText(r, mark) is { Length: > 0 } t ? t : $"{r.Symbol.Name} ({r.Id.Value})";
    }

    private sealed class InstanceFilter : ISelectionFilter
    {
        public bool AllowElement(Element e) => e is FamilyInstance;
        public bool AllowReference(Reference reference, XYZ position) => false;
    }
}
