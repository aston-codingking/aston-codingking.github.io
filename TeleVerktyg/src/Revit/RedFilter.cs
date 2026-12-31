using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace TeleVerktyg.Revit;

/// <summary>
/// Ett vyfilter som färgar objekt utan nummer röda. Revit räknar om filtret självt,
/// så färgen försvinner så fort objektet får ett värde, även när det skrivs in för hand.
/// </summary>
public static class RedFilter
{
    private const string Name = "TeleVerktyg - saknar nummer";

    public static ParameterFilterElement? Existing(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(ParameterFilterElement)).Cast<ParameterFilterElement>()
            .FirstOrDefault(f => f.Name == Name);

    public static bool IsOn(View view) => Existing(view.Document) is { } f && Target(view).IsFilterApplied(f.Id);

    /// <summary>Returnerar ett meddelande om något begränsar markeringen, annars null.</summary>
    public static string? TurnOn(View view, ICollection<BuiltInCategory> categories, Parameter sample)
    {
        var doc = view.Document;
        // Är filtret redan på behöver bara reglerna uppdateras, ingen ny fråga om vymallen.
        if (!IsOn(view) && !ConfirmTarget(view)) return null;

        // Bara kategorier där parametern går att filtrera på kan vara med.
        var usable = categories.Select(c => new ElementId(c))
            .Where(c => ParameterFilterUtilities.GetFilterableParametersInCommon(doc, [c]).Contains(sample.Id)).ToList();
        if (usable.Count == 0)
            throw new UserException($"Parametern \"{sample.Definition.Name}\" går inte att använda i ett vyfilter.");

        using var tx = new Transaction(doc, "Rödmarkera utan nummer");
        tx.Start();
        var filter = Existing(doc);
        if (filter == null) filter = ParameterFilterElement.Create(doc, Name, usable);
        else
        {
            filter.ClearRules();
            filter.SetCategories(usable);
        }
        filter.SetElementFilter(IsEmpty(doc, usable, sample.Id));
        Target(view).SetFilterOverrides(filter.Id, Red(doc));
        Target(view).SetFilterVisibility(filter.Id, true);
        if (tx.Commit() != TransactionStatus.Committed) throw new UserException("Revit avbröt rödmarkeringen.");

        return usable.Count == categories.Count ? null
            : "Rödmarkeringen saknar " + string.Join(", ", categories.Select(c => new ElementId(c)).Except(usable)
                .Select(id => Category.GetCategory(doc, id)?.Name)) + $", eftersom de inte har parametern \"{sample.Definition.Name}\".";
    }

    public static void TurnOff(View view)
    {
        if (Existing(view.Document) is not { } filter || !ConfirmTarget(view)) return;
        using var tx = new Transaction(view.Document, "Ta bort rödmarkering");
        tx.Start();
        Target(view).RemoveFilter(filter.Id);
        tx.Commit();
    }

    /// <summary>Vyn själv, eller dess vymall om det är mallen som styr filtren.</summary>
    private static View Target(View view)
    {
        if (view.Document.GetElement(view.ViewTemplateId) is not View template) return view;
        bool free = template.GetNonControlledTemplateParameterIds().Contains(new ElementId(BuiltInParameter.VIS_GRAPHICS_FILTERS));
        return free ? view : template;
    }

    private static bool ConfirmTarget(View view)
    {
        if (!view.AreGraphicsOverridesAllowed())
            throw new UserException("Den aktiva vyn stöder inte färgfilter. Öppna en planvy.");
        var target = Target(view);
        return target.Id == view.Id || TaskDialog.Show("Rödmarkering",
            $"Vyns filter styrs av vymallen \"{target.Name}\". Ska ändringen göras i mallen? Den syns då i alla vyer som använder mallen.",
            TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No) == TaskDialogResult.Yes;
    }

    private static ElementFilter IsEmpty(Document doc, ICollection<ElementId> categories, ElementId parameter)
    {
        var blank = new ElementParameterFilter(ParameterFilterRuleFactory.CreateEqualsRule(parameter, ""));
        var noValue = new ElementParameterFilter(ParameterFilterRuleFactory.CreateHasNoValueParameterRule(parameter));
        var either = new LogicalOrFilter(blank, noValue);
        return ParameterFilterElement.ElementFilterIsAcceptableForParameterFilterElement(doc, categories.ToHashSet(), either)
            ? either : blank;
    }

    private static OverrideGraphicSettings Red(Document doc)
    {
        var red = new Color(230, 0, 0);
        var settings = new OverrideGraphicSettings()
            .SetProjectionLineColor(red).SetCutLineColor(red)
            .SetSurfaceForegroundPatternColor(red).SetCutForegroundPatternColor(red);
        var solid = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
            .FirstOrDefault(p => p.GetFillPattern() is { IsSolidFill: true, Target: FillPatternTarget.Drafting });
        return solid == null ? settings
            : settings.SetSurfaceForegroundPatternId(solid.Id).SetCutForegroundPatternId(solid.Id);
    }
}
