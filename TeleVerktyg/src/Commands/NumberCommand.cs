using Autodesk.Revit.Attributes;
using TeleVerktyg.Core;
using TeleVerktyg.Revit;
using TeleVerktyg.Ui;

namespace TeleVerktyg.Commands;

[Transaction(TransactionMode.Manual)]
public sealed class NumberCommand : TeleCommand
{
    private static readonly string[] RestartNames = ["Aldrig", "För varje plan", "För varje rum"];

    protected override string Title => "Numrera uttag";

    protected override bool Run()
    {
        var w = Options("numrera", "Numrerar plan för plan och rum för rum. Inget skrivs förrän du har godkänt listan.", "Förhandsgranska");
        var pattern = w.AddText("monster", "Mönster. Fält: {plan} {plannr} {rum} {nr}, där {nr:3} ger 001", "{plannr}-{nr:3}", s =>
        {
            try { NumberPattern.Parse(s); return null; }
            catch (FormatException e) { return e.Message; }
        });
        var start = w.AddNumber("start", "Första löpnummer", 1, 0, whole: true);
        var restart = w.AddChoice("omstart", "Börja om löpnumret", RestartNames, RestartNames[1]);
        var parameter = w.AddChoice("parameter", "Skriv till parameter", Params.TextNames(AllInModel()), Params.MarkName);
        var onlyEmpty = w.AddCheck("baratomma", "Behåll befintliga nummer, numrera bara tomma", true);
        if (w.ShowDialog() != true) return false;

        string name = parameter();
        var inScope = CollectOrStop(w);
        var toNumber = inScope.Where(f => !onlyEmpty() || string.IsNullOrWhiteSpace(Params.GetText(f, name))).ToList();
        if (toNumber.Count == 0) throw new UserException($"Alla {inScope.Count} objekt har redan nummer.");

        // Nummer på allt som inte numreras om är upptagna, även utanför urvalet.
        var renumbered = toNumber.Select(f => f.Id).ToHashSet();
        var taken = AllInModel().Where(f => !renumbered.Contains(f.Id)).Select(f => Params.GetText(f, name)).Where(t => t.Length > 0);

        var locator = new Locator(Doc);
        var places = toNumber.ToDictionary(f => f.Id.Value, locator.Find);
        var items = toNumber.Select(f =>
        {
            var place = places[f.Id.Value];
            var p = Devices.Position(f);
            return new NumberItem(f.Id.Value, place.Level, place.LevelElevationFeet * Devices.MetresPerFoot, place.Room,
                (p?.X ?? 0) * Devices.MetresPerFoot, (p?.Y ?? 0) * Devices.MetresPerFoot);
        });
        var result = Numbering.Assign(items, NumberPattern.Parse(pattern()), (int)start(),
            (Restart)Array.IndexOf(RestartNames, restart()), taken);

        var byId = toNumber.ToDictionary(f => f.Id.Value);
        var rows = result.Assigned.Select(a => Row(a.Key, a.Value))
            .Concat(result.WithoutRoom.Select(id => Row(id, "(hittar inget rum)"))).ToList();
        string summary = $"{result.Assigned.Count} objekt får nummer i parametern \"{name}\".";
        if (result.WithoutRoom.Count > 0) summary += $" {result.WithoutRoom.Count} numreras inte eftersom de saknar rum.";

        bool canApply = result.Assigned.Count > 0;
        if (ShowResult(summary, ["Nytt nummer", "Nuvarande", "Plan", "Rum", "Rumsnamn", "Typ"], rows,
                canApply ? "Skriv till modellen" : null) == ResultAction.Apply)
            Write(name, result.Assigned.ToDictionary(a => a.Key, a => (object)a.Value));
        return true;

        ResultRow Row(long id, string value)
        {
            var place = places[id];
            return new ResultRow([id], value, Params.GetText(byId[id], name), place.Level, place.Room, place.RoomName,
                Devices.TypeName(byId[id]));
        }
    }
}
