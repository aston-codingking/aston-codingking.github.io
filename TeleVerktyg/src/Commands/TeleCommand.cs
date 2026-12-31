using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TeleVerktyg.Revit;
using TeleVerktyg.Ui;

namespace TeleVerktyg.Commands;

/// <summary>Gemensam ram: felhantering, kategorier och att visa objekt i modellen.</summary>
public abstract class TeleCommand : IExternalCommand
{
    protected UIDocument UiDoc { get; private set; } = null!;
    protected Document Doc => UiDoc.Document;
    protected IntPtr Owner { get; private set; }
    protected abstract string Title { get; }

    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        try
        {
            if (data.Application.ActiveUIDocument is not { } uidoc || uidoc.Document.IsFamilyDocument)
                throw new UserException("Öppna ett projekt först.");
            UiDoc = uidoc;
            Owner = data.Application.MainWindowHandle;
            return Run() ? Result.Succeeded : Result.Cancelled;
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
        catch (UserException e)
        {
            TaskDialog.Show(Title, e.Message);
            return Result.Cancelled;
        }
        catch (Exception e)
        {
            new TaskDialog(Title)
            {
                MainInstruction = "Något gick fel",
                MainContent = e.Message,
                ExpandedContent = e.ToString(),
            }.Show();
            return Result.Failed;
        }
    }

    /// <summary>Returnerar false om användaren avbröt.</summary>
    protected abstract bool Run();

    protected OptionsWindow Options(string key, string intro, string okText, bool scope = true)
    {
        var categories = Devices.Categories(Doc);
        if (categories.All(c => c.Count == 0))
            throw new UserException("Modellen innehåller inga objekt i de kategorier som TeleVerktyg läser.");
        var w = new OptionsWindow(Owner, key, Title, intro, okText);
        w.AddCategories(categories);
        if (scope) w.AddScope(UiDoc.Selection.GetElementIds().Count > 0);
        return w;
    }

    protected List<FamilyInstance> CollectOrStop(OptionsWindow w)
    {
        var items = Devices.Collect(UiDoc, w.SelectedCategories, w.SelectedScope);
        return items.Count > 0 ? items : throw new UserException("Hittade inga objekt med de valen.");
    }

    protected IEnumerable<FamilyInstance> AllInModel() =>
        Devices.Collect(Doc, Devices.Categories(Doc).Select(c => c.Category).ToList());

    protected ResultAction ShowResult(string summary, string[] headers, List<ResultRow> rows, string? applyText = null)
    {
        var w = new ResultWindow(Owner, Title, summary, headers, rows, applyText);
        w.ShowDialog();
        if (w.Action == ResultAction.Show)
        {
            var ids = w.SelectedIds.Select(id => new ElementId(id)).ToList();
            UiDoc.Selection.SetElementIds(ids);
            UiDoc.ShowElements(ids);
        }
        return w.Action;
    }

    /// <summary>
    /// Rödmarkerar efter att nummer har skrivits. Ett fel får inte avbryta kommandot,
    /// eftersom Revit då ångrar även det som redan är skrivet.
    /// </summary>
    protected void TryMarkRed(List<BuiltInCategory> categories, string parameter)
    {
        try { MarkRed(categories, parameter); }
        catch (Exception e) when (e is UserException or Autodesk.Revit.Exceptions.ApplicationException)
        {
            TaskDialog.Show(Title, "Vyn kunde inte rödmarkeras. Nummer som har skrivits finns kvar.\n\n" + e.Message);
        }
    }

    protected void MarkRed(List<BuiltInCategory> categories, string parameter)
    {
        var sample = AllInModel().Where(f => categories.Contains(f.Category.BuiltInCategory))
            .SelectMany(f => f.GetParameters(parameter)).FirstOrDefault(p => p.StorageType == StorageType.String)
            ?? throw new UserException($"Inget av objekten har parametern \"{parameter}\".");
        if (RedFilter.TurnOn(Doc.ActiveView, categories, sample) is { } note) TaskDialog.Show(Title, note);
    }

    protected void Write(IEnumerable<ParamWrite> writes)
    {
        if (Doc.IsReadOnly) throw new UserException("Modellen är skrivskyddad.");
        var (written, skipped) = Params.Write(Doc, Title, writes);
        var dialog = new TaskDialog(Title)
        {
            MainInstruction = $"{written} värden skrivna",
            MainContent = skipped.Count == 0
                ? "Ångra med Ctrl+Z om det inte blev rätt."
                : $"{skipped.Count} värden hoppades över. Visa detaljer för orsak.",
        };
        if (skipped.Count > 0) dialog.ExpandedContent = string.Join("\n", skipped.Take(50));
        dialog.Show();
    }
}
