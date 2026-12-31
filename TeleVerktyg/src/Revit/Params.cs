using Autodesk.Revit.DB;
using TeleVerktyg.Core;

namespace TeleVerktyg.Revit;

public static class Params
{
    public static string MarkName => LabelUtils.GetLabelFor(BuiltInParameter.ALL_MODEL_MARK);

    /// <summary>Skrivbara textparametrar på objekten.</summary>
    public static List<string> TextNames(IEnumerable<FamilyInstance> items) =>
        Names(items, f => f.Parameters.Cast<Parameter>().Where(IsWritableText));

    /// <summary>Skrivbara text- och längdparametrar.</summary>
    public static List<string> LengthNames(IEnumerable<FamilyInstance> items) =>
        Names(items, f => f.Parameters.Cast<Parameter>().Where(p => IsWritableText(p) || IsWritableLength(p)));

    /// <summary>Heltals- och textparametrar på objekt eller typ, för antal kablar.</summary>
    public static List<string> CountNames(IEnumerable<FamilyInstance> items) =>
        Names(items, f => f.Parameters.Cast<Parameter>().Concat(f.Symbol.Parameters.Cast<Parameter>()).Where(IsCount));

    public static string GetText(Element e, string name) =>
        e.GetParameters(name).FirstOrDefault(p => p.StorageType == StorageType.String && p.HasValue)?.AsString() ?? "";

    public static int? GetCount(FamilyInstance f, string name)
    {
        foreach (var p in f.GetParameters(name).Concat(f.Symbol.GetParameters(name)).Where(p => IsCount(p) && p.HasValue))
        {
            if (p.StorageType == StorageType.Integer) return p.AsInteger();
            if (int.TryParse(p.AsString(), out int n)) return n;
        }
        return null;
    }

    /// <summary>
    /// Skriver värden i en transaktion. Text skrivs som text, tal (meter) till text- eller längdparameter.
    /// Returnerar antal skrivna och orsaker till de som hoppades över.
    /// </summary>
    public static (int Written, List<string> Skipped) Write(Document doc, string transactionName, string name,
        IReadOnlyDictionary<long, object> values)
    {
        int written = 0;
        var skipped = new List<string>();
        using var tx = new Transaction(doc, transactionName);
        tx.Start();
        foreach (var (id, value) in values)
        {
            var e = doc.GetElement(new ElementId(id));
            var reason = e == null ? "objektet finns inte" : TryWrite(doc, e, name, value);
            if (reason == null) written++;
            else skipped.Add($"Id {id}: {reason}");
        }
        if (tx.Commit() != TransactionStatus.Committed)
            throw new UserException("Revit avbröt ändringen. Inget har skrivits.");
        return (written, skipped);
    }

    private static string? TryWrite(Document doc, Element e, string name, object value)
    {
        if (doc.IsWorkshared && WorksharingUtils.GetCheckoutStatus(doc, e.Id) == CheckoutStatus.OwnedByOtherUser)
            return "lånat av en annan användare";
        var p = e.GetParameters(name).FirstOrDefault(p => IsWritableText(p) || (value is double && IsWritableLength(p)));
        if (p == null) return $"saknar skrivbar parameter \"{name}\"";
        bool isMark = p.Id == new ElementId(BuiltInParameter.ALL_MODEL_MARK);
        if (e.GroupId != ElementId.InvalidElementId && !isMark
            && p.Definition is not InternalDefinition { VariesAcrossGroups: true })
            return "ligger i en grupp där parametern är låst";
        try
        {
            bool ok = p.StorageType == StorageType.Double
                ? p.Set((double)value / Devices.MetresPerFoot)
                : p.Set(Numbers.Format(value));
            return ok ? null : "Revit godtog inte värdet";
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex) { return ex.Message; }
    }

    private static bool IsWritableText(Parameter p) => !p.IsReadOnly && p.StorageType == StorageType.String;

    private static bool IsWritableLength(Parameter p) =>
        !p.IsReadOnly && p.StorageType == StorageType.Double && p.Definition.GetDataType() == SpecTypeId.Length;

    private static bool IsCount(Parameter p) =>
        p.StorageType == StorageType.String
        || (p.StorageType == StorageType.Integer && p.Definition.GetDataType() == SpecTypeId.Int.Integer);

    // Ett exemplar per typ räcker, parametrarna är desamma inom typen.
    private static List<string> Names(IEnumerable<FamilyInstance> items, Func<FamilyInstance, IEnumerable<Parameter>> pick) =>
        items.DistinctBy(f => f.Symbol.Id).SelectMany(pick).Select(p => p.Definition.Name)
            .Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
}
