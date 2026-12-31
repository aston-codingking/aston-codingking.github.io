using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using TeleVerktyg.Revit;

namespace TeleVerktyg.Commands;

/// <summary>Slår på eller av rödmarkeringen i den aktiva vyn.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class MarkCommand : TeleCommand
{
    protected override string Title => "Rödmarkera";

    protected override bool Run()
    {
        if (RedFilter.IsOn(Doc.ActiveView))
        {
            RedFilter.TurnOff(Doc.ActiveView);
            return true;
        }
        var w = Options("numrera", "Färgar objekt utan nummer röda i den aktiva vyn. Färgen försvinner när objektet får ett nummer. "
            + "Klicka på knappen igen för att ta bort markeringen.", "Rödmarkera", scope: false);
        var parameter = w.AddChoice("parameter", "Numret finns i parametern", Params.TextNames(AllInModel()), Params.MarkName);
        if (w.ShowDialog() != true) return false;
        MarkRed(w.SelectedCategories, parameter());
        return true;
    }
}
