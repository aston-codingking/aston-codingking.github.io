using Autodesk.Revit.Attributes;
using TeleVerktyg.Core;
using TeleVerktyg.Revit;
using TeleVerktyg.Ui;

namespace TeleVerktyg.Commands;

[Transaction(TransactionMode.Manual)]
public sealed class CheckCommand : TeleCommand
{
    protected override string Title => "Kontrollera";

    protected override bool Run()
    {
        var w = Options("numrera", "Letar efter objekt utan nummer, dubbletter, objekt utan rum och objekt ovanpå varandra.", "Kontrollera");
        var parameter = w.AddChoice("parameter", "Numret finns i parametern", Params.TextNames(AllInModel()), Params.MarkName);
        if (w.ShowDialog() != true) return false;

        string name = parameter();
        var devices = CollectOrStop(w).ToDictionary(f => f.Id.Value);
        var locator = new Locator(Doc);
        var items = devices.Values.Select(f =>
        {
            var place = locator.Find(f);
            // Utan position: sprid ut så att de inte ser ut att överlappa.
            var p = Devices.Position(f) ?? new Autodesk.Revit.DB.XYZ(-1e6 - f.Id.Value, 0, 0);
            return new CheckItem(f.Id.Value, f.Symbol.Id.Value, Params.GetText(f, name), place.Level, place.Room,
                p.X * Devices.MetresPerFoot, p.Y * Devices.MetresPerFoot, p.Z * Devices.MetresPerFoot);
        }).ToDictionary(i => i.Id);

        var findings = Checks.Run(items.Values.ToList());
        if (findings.Count == 0) throw new UserException($"Inga fel hittades på {items.Count} objekt.");

        var rows = findings.Select(f =>
        {
            var i = items[f.Id];
            return new ResultRow([f.Id], f.Problem, i.Number, i.Level, i.Room, Devices.TypeName(devices[f.Id]), f.Id.ToString());
        }).ToList();
        string summary = $"{findings.Count} anmärkningar på {findings.Select(f => f.Id).Distinct().Count()} av {items.Count} objekt: "
            + string.Join(", ", findings.GroupBy(f => f.Problem.StartsWith("Samma") ? "Samma nummer" : f.Problem)
                .Select(g => $"{g.Key.ToLower()} ({g.Count()})")) + ".";
        ShowResult(summary, ["Anmärkning", "Nummer", "Plan", "Rum", "Typ", "Id"], rows);
        return true;
    }
}
