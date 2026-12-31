using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using TeleVerktyg.Core;
using TeleVerktyg.Revit;
using TeleVerktyg.Ui;

namespace TeleVerktyg.Commands;

[Transaction(TransactionMode.Manual)]
public sealed class NumberCommand : TeleCommand
{
    private const string DoNotWrite = "(skriv inte)";
    private static readonly (string Name, Restart Value)[] Restarts =
    [
        ("För varje BIP-kod", Restart.PerCode), ("Aldrig", Restart.Never),
        ("För varje plan", Restart.PerLevel), ("För varje rum", Restart.PerRoom),
    ];

    protected override string Title => "Numrera uttag";

    protected override bool Run()
    {
        var all = AllInModel().ToList();
        var typeNames = Params.TypeTextNames(all);
        var w = Options("numrera", "Numrerar med BIP-koder från bipkoder.se. Inget skrivs förrän du har godkänt listan.", "Nästa");
        var pattern = w.AddText("bipmonster2",
            "Mönster. {bip}{nr} ger B3X101, B3X102 ... Fler fält: {typeid} {plan} {plannr} {rum}", "{bip}{nr}", s =>
            {
                try { NumberPattern.Parse(s); return null; }
                catch (FormatException e) { return e.Message; }
            });
        var start = w.AddNumber("start", "Första löpnummer", 1, 0, whole: true);
        var restart = w.AddChoice("bipomstart", "Börja om löpnumret", Restarts.Select(r => r.Name).ToList(), Restarts[0].Name);
        var parameter = w.AddChoice("parameter", "Skriv numret till parameter", Params.TextNames(all), Params.MarkName);
        var typeParameter = w.AddChoice("typeid", "Skriv typens TypeID (t.ex. B3X101) till parameter",
            [DoNotWrite, .. typeNames], typeNames.Contains("TypeID") ? "TypeID" : DoNotWrite);
        Func<bool> bsab = typeNames.Contains("BSABwr") ? w.AddCheck("bsabwr", "Fyll även i BSABwr från BIP", true) : () => false;
        var onlyEmpty = w.AddCheck("baratomma", "Behåll befintliga nummer, numrera bara tomma", true);
        var red = w.AddCheck("rod", "Rödmarkera det som saknar nummer i den aktiva vyn", true);
        if (w.ShowDialog() != true) return false;

        string name = parameter(), typeIdName = typeParameter() == DoNotWrite ? "" : typeParameter();
        var inScope = CollectOrStop(w);

        // 1. Koppla familjetyper till BIP-koder.
        var (catalog, origin) = BipSource.Load();
        var bip = new BipTypes(catalog, typeIdName);
        var ofType = all.Concat(inScope).DistinctBy(f => f.Id).GroupBy(f => f.Symbol.Id.Value).ToDictionary(g => g.Key, g => g.ToList());
        var typeRows = inScope.GroupBy(f => f.Symbol.Id.Value).ToDictionary(g => g.Key, g =>
        {
            var (entry, source) = bip.Find(g.First());
            return new BipRow(Devices.TypeName(g.First()), g.Count(), entry, source);
        });
        if (new BipWindow(Owner, typeRows.Values.ToList(), catalog, origin).ShowDialog() != true) return false;
        foreach (var r in typeRows.Values) BipTypes.Remember(r.TypeName, r.Entry);
        Settings.Save();

        var typeIds = TypeIds.Assign(
            typeRows.Where(t => t.Value.Entry != null)
                .Select(t => (t.Key, t.Value.TypeName, t.Value.Entry!.Code, t.Value.Entry.Digits, bip.CurrentTypeId(ofType[t.Key][0]))),
            ofType.Values.Select(g => bip.CurrentTypeId(g[0])).Concat(SymbolTypeIds(typeIdName)).Where(t => t.Length > 0));

        // 2. Numrera objekten. Nummer på allt som inte numreras om är upptagna, även utanför urvalet.
        var toNumber = inScope.Where(f => !onlyEmpty() || string.IsNullOrWhiteSpace(Params.GetText(f, name))).ToList();
        var renumbered = toNumber.Select(f => f.Id).ToHashSet();
        var taken = all.Where(f => !renumbered.Contains(f.Id)).Select(f => Params.GetText(f, name)).Where(t => t.Length > 0);
        var locator = new Locator(Doc);
        var places = toNumber.ToDictionary(f => f.Id.Value, locator.Find);
        var items = toNumber.Select(f =>
        {
            var place = places[f.Id.Value];
            var p = Devices.Position(f);
            long type = f.Symbol.Id.Value;
            return new NumberItem(f.Id.Value, place.Level, place.LevelElevationFeet * Devices.MetresPerFoot, place.Room,
                (p?.X ?? 0) * Devices.MetresPerFoot, (p?.Y ?? 0) * Devices.MetresPerFoot,
                typeRows[type].Entry?.Code ?? "", typeIds.GetValueOrDefault(type, ""),
                typeRows[type].Entry?.Digits ?? 2);
        });
        var result = Numbering.Assign(items, NumberPattern.Parse(pattern()), (int)start(),
            Restarts.First(r => r.Name == restart()).Value, taken);

        // 3. Samla allt som ska skrivas.
        var writes = result.Assigned.Select(a => new ParamWrite(a.Key, name, a.Value)).ToList();
        int numberWrites = writes.Count;
        foreach (var (type, id) in typeIds)
        {
            if (typeIdName.Length > 0) writes.AddRange(BipTypes.WriteType(ofType[type], typeIdName, id));
            if (bsab() && typeRows[type].Entry!.BsabWr is { Length: > 0 } code) writes.AddRange(BipTypes.WriteType(ofType[type], "BSABwr", code));
        }

        // 4. Förhandsgranska, skriv och rödmarkera.
        string summary = $"{numberWrites} objekt får nummer i \"{name}\"."
            + (writes.Count > numberWrites ? $" TypeID och BSABwr: {writes.Count - numberWrites} värden uppdateras." : "")
            + (result.Skipped.Count > 0 ? $" {result.Skipped.Count} objekt får inget nummer." : "")
            + (inScope.Count > toNumber.Count ? $" {inScope.Count - toNumber.Count} har redan nummer och lämnas orörda." : "");
        // Fler objekt än löpnumret rymmer: numren blir en siffra längre, säg till om det.
        var full = toNumber.Where(f => typeRows[f.Symbol.Id.Value].Entry is { } e
                && result.Assigned.GetValueOrDefault(f.Id.Value) is { } v && NumberPattern.IsOverflow(v, e.Code, e.Digits))
            .Select(f => typeRows[f.Symbol.Id.Value].Entry!.Code).Distinct().ToList();
        if (full.Count > 0 && pattern().Trim() == "{bip}{nr}")
            summary += $" Obs: {string.Join(", ", full)} har fler objekt än löpnumret rymmer, så de sista får en siffra extra. "
                + "Använd {bip}{nr:3} om alla ska ha tre siffror.";
        var byId = toNumber.ToDictionary(f => f.Id.Value);
        var rows = result.Skipped.Select(s => Row(s.Key, $"({s.Value})"))
            .Concat(result.Assigned.Select(a => Row(a.Key, a.Value))).ToList();

        var action = ShowResult(summary, ["Nytt nummer", "Nuvarande", "TypeID", "BIP-benämning", "Plan", "Rum", "Rumsnamn", "Typ"], rows,
            writes.Count > 0 ? "Skriv till modellen" : red() ? "Rödmarkera" : null);
        if (action != ResultAction.Apply) return true;
        if (writes.Count > 0) Write(writes);
        if (red()) TryMarkRed(w.SelectedCategories, name);
        return true;

        ResultRow Row(long id, string value)
        {
            var place = places[id];
            long type = byId[id].Symbol.Id.Value;
            return new ResultRow([id], value, Params.GetText(byId[id], name), typeIds.GetValueOrDefault(type, ""),
                typeRows[type].Entry?.Name ?? "", place.Level, place.Room, place.RoomName, Devices.TypeName(byId[id]));
        }
    }

    /// <summary>TypeID på alla typer i projektet, även sådana som inte är utplacerade ännu.</summary>
    private IEnumerable<string> SymbolTypeIds(string parameter) => parameter.Length == 0 ? []
        : new FilteredElementCollector(Doc).OfClass(typeof(FamilySymbol)).Select(s => Params.GetText(s, parameter));
}
