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

    protected OptionsWindow Options(string key, string intro, string okText)
    {
        var categories = Devices.Categories(Doc);
        if (categories.All(c => c.Count == 0))
            throw new UserException("Modellen innehåller inga objekt i de kategorier som TeleVerktyg läser.");
        var w = new OptionsWindow(Owner, key, Title, intro, okText);
        w.AddCategories(categories);
        w.AddScope(UiDoc.Selection.GetElementIds().Count > 0);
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

    protected void Write(string parameter, IReadOnlyDictionary<long, object> values)
    {
        if (Doc.IsReadOnly) throw new UserException("Modellen är skrivskyddad.");
        var (written, skipped) = Params.Write(Doc, Title, parameter, values);
        var dialog = new TaskDialog(Title)
        {
            MainInstruction = $"{written} objekt uppdaterade",
            MainContent = skipped.Count == 0
                ? "Ångra med Ctrl+Z om det inte blev rätt."
                : $"{skipped.Count} objekt hoppades över. Visa detaljer för orsak.",
        };
        if (skipped.Count > 0) dialog.ExpandedContent = string.Join("\n", skipped.Take(50));
        dialog.Show();
    }
}
