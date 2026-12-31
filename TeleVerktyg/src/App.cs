using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using TeleVerktyg.Commands;

namespace TeleVerktyg;

public sealed class App : IExternalApplication
{
    private const string Tab = "Tele";

    public Result OnStartup(UIControlledApplication application)
    {
        try { application.CreateRibbonTab(Tab); }
        catch (Autodesk.Revit.Exceptions.ArgumentException) { /* fliken finns redan */ }

        var panel = application.CreateRibbonPanel(Tab, "TeleVerktyg");
        AddButton<NumberCommand>(panel, "Numrera\nuttag", "numrera",
            "Numrerar uttag och apparater per plan och rum. Du får se resultatet innan något skrivs.");
        AddButton<MarkCommand>(panel, "Rödmarkera\nutan nummer", "rod",
            "Färgar objekt utan nummer röda i den aktiva vyn. Klicka igen för att ta bort färgen.");
        AddButton<CheckCommand>(panel, "Kontrollera", "kontroll",
            "Hittar objekt utan nummer, dubbletter, objekt utan rum och objekt som ligger ovanpå varandra.");
        AddButton<CableCommand>(panel, "Kabel-\nlängder", "kabel",
            "Uppskattar kabellängd från varje uttag till närmaste rack och varnar för för långa länkar.");
        AddButton<QuantityCommand>(panel, "Mängd-\nförteckning", "mangd",
            "Räknar apparater, kablar, stegar och rör och exporterar till Excel (CSV).");
        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

    private static void AddButton<T>(RibbonPanel panel, string text, string icon, string tip) where T : IExternalCommand =>
        panel.AddItem(new PushButtonData(typeof(T).Name, text, typeof(T).Assembly.Location, typeof(T).FullName)
        {
            ToolTip = tip,
            LargeImage = LoadIcon(icon + "32.png"),
            Image = LoadIcon(icon + "16.png"),
        });

    private static ImageSource? LoadIcon(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        return stream == null ? null : BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }
}
