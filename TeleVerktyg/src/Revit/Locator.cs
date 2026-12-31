using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;

namespace TeleVerktyg.Revit;

public sealed record Place(string Level, double LevelElevationFeet, string Room, string RoomName);

/// <summary>
/// Hittar plan och rum. Rum söks i den egna modellen, sedan i länkade modeller
/// (vanligen A-modellen) och sist bland MEP-utrymmen (Spaces).
/// </summary>
public sealed class Locator
{
    private const double Offset = 0.3 / Devices.MetresPerFoot;
    private const double MidRoomHeight = 1.0 / Devices.MetresPerFoot;

    private readonly Document _doc;
    private readonly List<Level> _levels;
    private readonly bool _hasRooms, _hasSpaces;
    private readonly List<(Document Doc, Transform ToLink)> _links = [];

    public Locator(Document doc)
    {
        _doc = doc;
        _levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.ProjectElevation).ToList();
        _hasRooms = Has(doc, BuiltInCategory.OST_Rooms);
        _hasSpaces = Has(doc, BuiltInCategory.OST_MEPSpaces);
        foreach (var link in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
            if (link.GetLinkDocument() is { } linked && Has(linked, BuiltInCategory.OST_Rooms))
                _links.Add((linked, link.GetTotalTransform().Inverse));
    }

    public Place Find(FamilyInstance f)
    {
        var point = Devices.Position(f);
        var level = LevelOf(f, point?.Z ?? 0);
        var room = f.Room ?? (point == null ? null : RoomAt(f, point, level));
        return new Place(level?.Name ?? "", level?.ProjectElevation ?? 0, room?.Number ?? "",
            room?.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? "");
    }

    public Level? LevelOf(Element e, double z)
    {
        if (e is MEPCurve { ReferenceLevel: { } reference }) return reference;
        foreach (var id in new[]
                 {
                     e.LevelId,
                     e.get_Parameter(BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM)?.AsElementId(),
                     e.get_Parameter(BuiltInParameter.FAMILY_LEVEL_PARAM)?.AsElementId(),
                 })
            if (id != null && id != ElementId.InvalidElementId && _doc.GetElement(id) is Level level)
                return level;
        // Objekt på ytor saknar ofta plan: ta närmaste plan under.
        return _levels.LastOrDefault(l => l.ProjectElevation <= z + 0.01) ?? _levels.FirstOrDefault();
    }

    private SpatialElement? RoomAt(FamilyInstance f, XYZ point, Level? level)
    {
        // Uttag sitter ofta i väggen och takapparater över rummets överkant,
        // så prova även en bit ut från väggen och på en meters höjd.
        var candidates = new List<XYZ>();
        if (f.HasSpatialElementCalculationPoint) candidates.Add(f.GetSpatialElementCalculationPoint());
        candidates.Add(point);
        var facing = new XYZ(f.FacingOrientation.X, f.FacingOrientation.Y, 0);
        if (facing.GetLength() > 0.1)
        {
            facing = facing.Normalize() * Offset;
            candidates.Add(point + facing);
            candidates.Add(point - facing);
        }
        if (level != null)
            candidates.AddRange(candidates.Select(c => new XYZ(c.X, c.Y, level.ProjectElevation + MidRoomHeight)).ToList());

        if (_hasRooms && First(candidates, _doc.GetRoomAtPoint) is { } own) return own;
        foreach (var (linked, toLink) in _links)
            if (First(candidates, c => linked.GetRoomAtPoint(toLink.OfPoint(c))) is { } room) return room;
        return _hasSpaces ? First(candidates, _doc.GetSpaceAtPoint) : null;
    }

    private static T? First<T>(List<XYZ> points, Func<XYZ, T?> find) where T : class =>
        points.Select(find).FirstOrDefault(r => r != null);

    private static bool Has(Document doc, BuiltInCategory category) =>
        new FilteredElementCollector(doc).OfCategory(category).WhereElementIsNotElementType().Any();
}
