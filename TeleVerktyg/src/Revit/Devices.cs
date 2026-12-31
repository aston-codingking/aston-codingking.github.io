using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace TeleVerktyg.Revit;

public enum Scope { WholeModel, ActiveView, Selection }

public sealed record CategoryChoice(BuiltInCategory Category, string Name, int Count, bool TeleByDefault);

public static class Devices
{
    public const double MetresPerFoot = 0.3048;

    private static readonly (BuiltInCategory Category, string Name, bool Default)[] Known =
    [
        (BuiltInCategory.OST_DataDevices, "Data (Data Devices)", true),
        (BuiltInCategory.OST_CommunicationDevices, "Kommunikation (Communication Devices)", true),
        (BuiltInCategory.OST_TelephoneDevices, "Telefoni (Telephone Devices)", true),
        (BuiltInCategory.OST_SecurityDevices, "Säkerhet (Security Devices)", true),
        (BuiltInCategory.OST_FireAlarmDevices, "Brandlarm (Fire Alarm Devices)", true),
        (BuiltInCategory.OST_NurseCallDevices, "Kallelse (Nurse Call Devices)", true),
        (BuiltInCategory.OST_AudioVisualDevices, "AV (Audio Visual Devices)", true),
        (BuiltInCategory.OST_ElectricalEquipment, "Elutrustning (Electrical Equipment)", false),
        (BuiltInCategory.OST_ElectricalFixtures, "Eluttag (Electrical Fixtures)", false),
        (BuiltInCategory.OST_SpecialityEquipment, "Specialutrustning (Specialty Equipment)", false),
        (BuiltInCategory.OST_GenericModel, "Generiska modeller (Generic Models)", false),
    ];

    public static List<CategoryChoice> Categories(Document doc) =>
        Known.Select(k => new CategoryChoice(k.Category, k.Name, Collect(doc, [k.Category]).Count, k.Default)).ToList();

    public static List<FamilyInstance> Collect(Document doc, ICollection<BuiltInCategory> categories) =>
        Filter(new FilteredElementCollector(doc), categories);

    public static List<FamilyInstance> Collect(UIDocument uidoc, ICollection<BuiltInCategory> categories, Scope scope)
    {
        var doc = uidoc.Document;
        switch (scope)
        {
            case Scope.Selection:
                var ids = uidoc.Selection.GetElementIds();
                return ids.Count == 0 ? [] : Filter(new FilteredElementCollector(doc, ids), categories);
            case Scope.ActiveView:
                var view = doc.ActiveView.Id;
                if (!FilteredElementCollector.IsViewValidForElementIteration(doc, view))
                    throw new UserException("Den aktiva vyn visar inga modellobjekt. Öppna en planvy eller välj hela modellen.");
                return Filter(new FilteredElementCollector(doc, view), categories);
            default:
                return Collect(doc, categories);
        }
    }

    private static List<FamilyInstance> Filter(FilteredElementCollector collector, ICollection<BuiltInCategory> categories)
    {
        if (categories.Count == 0) return [];
        return collector
            .WherePasses(new ElementMulticategoryFilter(categories))
            .OfClass(typeof(FamilyInstance))
            .Cast<FamilyInstance>()
            .Where(IsCurrent)
            // En delkomponent i ett uttag ska inte räknas som ett eget uttag.
            .Where(f => f.SuperComponent?.Category is not { } parent || !categories.Contains(parent.BuiltInCategory))
            .ToList();
    }

    /// <summary>Inte rivet och inte i ett alternativt designförslag.</summary>
    public static bool IsCurrent(Element e) =>
        e.DemolishedPhaseId == ElementId.InvalidElementId && (e.DesignOption == null || e.DesignOption.IsPrimary);

    public static XYZ? Position(FamilyInstance f)
    {
        if (f.Location is LocationPoint p) return p.Point;
        var box = f.get_BoundingBox(null);
        return box == null ? null : (box.Min + box.Max) / 2;
    }

    public static string TypeName(FamilyInstance f) => $"{f.Symbol.FamilyName}: {f.Symbol.Name}";
}

/// <summary>Fel som visas för användaren som det är, utan teknisk information.</summary>
public sealed class UserException(string message) : Exception(message);
