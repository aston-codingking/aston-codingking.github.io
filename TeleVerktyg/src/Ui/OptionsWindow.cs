using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Autodesk.Revit.DB;
using TeleVerktyg.Core;
using TeleVerktyg.Revit;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace TeleVerktyg.Ui;

/// <summary>Enkelt formulär: kategorier, urval och fält som varje kommando lägger till. Minns senaste val.</summary>
public sealed class OptionsWindow : Window
{
    private readonly StackPanel _body = new() { Margin = new Thickness(16) };
    private readonly string _key;
    private readonly List<(CheckBox Box, BuiltInCategory Category)> _categories = [];
    private readonly List<Action> _save = [];
    private readonly List<Func<string?>> _validate = [];
    private Func<Scope> _scope = () => Scope.WholeModel;

    public OptionsWindow(IntPtr owner, string key, string title, string intro, string okText)
    {
        _key = key;
        Title = title;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        new WindowInteropHelper(this).Owner = owner;

        _body.Children.Add(new TextBlock { Text = intro, TextWrapping = TextWrapping.Wrap });

        var ok = new Button { Content = okText, IsDefault = true, MinWidth = 100, Padding = new Thickness(12, 4, 12, 4) };
        ok.Click += (_, _) => Accept();
        var cancel = new Button { Content = "Avbryt", IsCancel = true, MinWidth = 80, Margin = new Thickness(8, 0, 0, 0) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(16, 0, 16, 16), Children = { ok, cancel },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = new DockPanel
        {
            Children = { buttons, new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } },
        };
    }

    public List<BuiltInCategory> SelectedCategories =>
        _categories.Where(c => c.Box.IsChecked == true).Select(c => c.Category).ToList();

    public Scope SelectedScope => _scope();

    public void AddCategories(IEnumerable<CategoryChoice> choices)
    {
        Heading("Kategorier (antal i modellen)");
        foreach (var c in choices)
        {
            var box = new CheckBox { Content = $"{c.Name}: {c.Count}", IsEnabled = c.Count > 0, Margin = new Thickness(0, 2, 0, 2) };
            string key = "kategori." + c.Category;
            box.IsChecked = c.Count > 0 && Settings.Get(key, c.TeleByDefault.ToString()) == bool.TrueString;
            _categories.Add((box, c.Category));
            _body.Children.Add(box);
            if (c.Count > 0) _save.Add(() => Settings.Set(key, (box.IsChecked == true).ToString()));
        }
        _validate.Add(() => SelectedCategories.Count == 0 ? "Välj minst en kategori." : null);
    }

    public void AddScope(bool hasSelection)
    {
        string[] names = hasSelection ? ["Hela modellen", "Aktiv vy", "Markerade objekt"] : ["Hela modellen", "Aktiv vy"];
        var combo = new ComboBox { ItemsSource = names, SelectedIndex = hasSelection ? 2 : 0 };
        Labelled("Gäller", combo);
        _scope = () => (Scope)combo.SelectedIndex;
    }

    public Func<string> AddText(string key, string label, string fallback, Func<string, string?>? check = null)
    {
        var box = new TextBox { Text = Settings.Get(_key + "." + key, fallback), Padding = new Thickness(2) };
        Labelled(label, box);
        _save.Add(() => Settings.Set(_key + "." + key, box.Text));
        if (check != null) _validate.Add(() => check(box.Text));
        return () => box.Text;
    }

    public Func<double> AddNumber(string key, string label, double fallback, double min, bool whole = false)
    {
        var text = AddText(key, label, fallback.ToString(Numbers.Swedish), s =>
            !Numbers.TryParse(s, out double v) || v < min || v > 100_000 || (whole && v != Math.Floor(v))
                ? $"\"{label}\" ska vara ett {(whole ? "heltal" : "tal")} från {min} och uppåt." : null);
        return () => Numbers.TryParse(text(), out double v) ? v : fallback;
    }

    /// <summary>Lista. Senaste valet återställs om det fortfarande finns.</summary>
    public Func<string> AddChoice(string key, string label, IReadOnlyList<string> items, string fallback)
    {
        var combo = new ComboBox { ItemsSource = items };
        string last = Settings.Get(_key + "." + key, fallback);
        combo.SelectedItem = items.Contains(last) ? last : items.Contains(fallback) ? fallback : items.FirstOrDefault();
        Labelled(label, combo);
        _save.Add(() => Settings.Set(_key + "." + key, Selected()));
        _validate.Add(() => combo.SelectedItem == null ? $"Välj \"{label}\"." : null);
        return Selected;
        string Selected() => combo.SelectedItem as string ?? "";
    }

    public Func<bool> AddCheck(string key, string label, bool fallback)
    {
        var box = new CheckBox
        {
            Content = label, Margin = new Thickness(0, 10, 0, 0),
            IsChecked = Settings.Get(_key + "." + key, fallback.ToString()) == bool.TrueString,
        };
        _body.Children.Add(box);
        _save.Add(() => Settings.Set(_key + "." + key, (box.IsChecked == true).ToString()));
        return () => box.IsChecked == true;
    }

    private void Accept()
    {
        if (_validate.Select(v => v()).FirstOrDefault(m => m != null) is { } problem)
        {
            MessageBox.Show(this, problem, Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _save.ForEach(s => s());
        Settings.Save();
        DialogResult = true;
    }

    private void Heading(string text) =>
        _body.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) });

    private void Labelled(string label, UIElement control)
    {
        _body.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 3) });
        _body.Children.Add(control);
    }
}
