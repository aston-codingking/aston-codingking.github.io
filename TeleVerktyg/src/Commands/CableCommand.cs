using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using TeleVerktyg.Revit;
using TeleVerktyg.Ui;

namespace TeleVerktyg.Commands;

[Transaction(TransactionMode.Manual)]
public sealed class CableCommand : TeleCommand
{
    private const string DoNotWrite = "(skriv inte)";

    protected override string Title => "Kabellängder";

    protected override bool Run()
    {
        var w = Options("kabel", "Välj vilka uttag som ska räknas. Kabelinställningarna kommer i nästa steg.", "Nästa");
        var max = w.AddNumber("max", "Varna över (m)", 90, 1);
        var parameter = w.AddChoice("parameter", "Skriv längden till parameter",
            [DoNotWrite, .. Params.LengthNames(AllInModel())], DoNotWrite);
        if (w.ShowDialog() != true) return false;

        // Läs urvalet innan racken pekas ut, eftersom markeringen då kan ändras.
        var devices = CollectOrStop(w);
        if (CablePlan.Ask(Owner, Doc, devices, route: true) is not { } plan) return false;
        var locator = new Locator(Doc);
        var runs = plan.Estimate(UiDoc, locator, devices);
        if (runs.Count == 0) throw new UserException("Det finns inga uttag att räkna på utöver racken.");

        string mark = Settings.Get("numrera.parameter", Params.MarkName);
        var rows = runs.Select(r =>
        {
            var place = locator.Find(r.Device);
            return new ResultRow([r.Device.Id.Value], Params.GetText(r.Device, mark), place.Level, place.Room,
                Devices.TypeName(r.Device), RackName(r.Rack), r.CableType, r.Length, r.Count, r.Length * r.Count,
                r.Length > max() ? $"Över {max()} m" : "OK");
        }).ToList();

        int tooLong = runs.Count(r => r.Length > max());
        string summary = $"{runs.Count} uttag, {runs.Sum(r => r.Count)} kablar, totalt cirka {Math.Ceiling(runs.Sum(r => r.Length * r.Count))} m. "
            + (tooLong > 0 ? $"{tooLong} uttag ligger över {max()} m. " : $"Alla uttag ligger inom {max()} m. ")
            + string.Join(" ", plan.Notes);

        bool write = parameter() != DoNotWrite;
        if (ShowResult(summary, ["Nummer", "Plan", "Rum", "Typ", "Rack", "Kabeltyp", "Längd (m)", "Kablar", "Totalt (m)", "Status"],
                rows, write ? $"Skriv längd till \"{parameter()}\"" : null) == ResultAction.Apply)
            Write(runs.Select(r => new ParamWrite(r.Device.Id.Value, parameter(), Math.Round(r.Length, 1))));
        return true;

        string RackName(FamilyInstance r) => Params.GetText(r, mark) is { Length: > 0 } t ? t : $"{r.Symbol.Name} ({r.Id.Value})";
    }
}
