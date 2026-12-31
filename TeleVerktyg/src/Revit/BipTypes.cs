using Autodesk.Revit.DB;
using TeleVerktyg.Core;

namespace TeleVerktyg.Revit;

/// <summary>Kopplar familjetyper till BIP-koder: först TypeID i modellen, sedan sparat val, sist förslag på namnet.</summary>
public sealed class BipTypes(BipCatalog catalog, string typeIdParameter)
{
    private const string Prefix = "bip.", NoCode = "-";

    public (BipEntry? Entry, string Source) Find(FamilyInstance f)
    {
        string saved = Settings.Get(Prefix + Devices.TypeName(f), "");
        var inModel = catalog.FromId(CurrentTypeId(f));
        // Två poster kan ha samma kod (F3B1). Då avgör det sparade valet.
        if (inModel != null) return (catalog.ByKey(saved) is { } same && same.Code == inModel.Code ? same : inModel, "Från modellen");
        if (saved == NoCode) return (null, "Ingen kod");
        if (saved.Length > 0 && catalog.ByKey(saved) is { } entry) return (entry, "Sparat val");
        bool fire = f.Category.BuiltInCategory == BuiltInCategory.OST_FireAlarmDevices;
        return catalog.Suggest(Devices.TypeName(f), fire) is { } guess ? (guess, "Förslag") : (null, "Välj kod");
    }

    public static void Remember(string typeName, BipEntry? entry) => Settings.Set(Prefix + typeName, entry?.Key ?? NoCode);

    /// <summary>TypeID från typen, eller från objektet om projektet har parametern där.</summary>
    public string CurrentTypeId(FamilyInstance f) => ReadType(f, typeIdParameter);

    public static string ReadType(FamilyInstance f, string parameter) =>
        parameter.Length == 0 ? "" : Params.GetText(f.Symbol, parameter) is { Length: > 0 } t ? t : Params.GetText(f, parameter);

    /// <summary>Skrivningar som sätter ett värde på typen, eller på alla dess objekt om parametern ligger där.</summary>
    public static IEnumerable<ParamWrite> WriteType(IReadOnlyList<FamilyInstance> ofType, string parameter, string value)
    {
        var symbol = ofType[0].Symbol;
        if (Params.HasWritableText(symbol, parameter))
        {
            if (Params.GetText(symbol, parameter) != value) yield return new(symbol.Id.Value, parameter, value);
        }
        else
            foreach (var f in ofType.Where(f => Params.HasWritableText(f, parameter) && Params.GetText(f, parameter) != value))
                yield return new(f.Id.Value, parameter, value);
    }
}
