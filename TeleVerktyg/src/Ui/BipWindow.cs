using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using TeleVerktyg.Core;

namespace TeleVerktyg.Ui;

public sealed class BipRow(string typeName, int count, BipEntry? entry, string source)
{
    public string TypeName { get; } = typeName;
    public int Count { get; } = count;
    public BipEntry? Entry { get; set; } = entry;
    public string Source { get; } = source;
}

/// <summary>Här godkänner eller ändrar användaren vilken BIP-kod varje familjetyp har.</summary>
public sealed class BipWindow : Window
{
    private static readonly BipEntry None = new("", "", "(ingen kod)", "", "", true);

    public BipWindow(IntPtr owner, List<BipRow> rows, BipCatalog catalog, string origin)
    {
        Title = "BIP-koder";
        Width = 940;
        Height = 620;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        new WindowInteropHelper(this).Owner = owner;

        var intro = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12),
            Text = $"Kontrollera koden för varje familjetyp. Skriv början av benämningen i listan för att hoppa dit, t.ex. \"data\". "
                 + $"Typer utan kod numreras inte. Dina val sparas till nästa gång. Källa: bipkoder.se ({origin}).",
        };

        var grid = new Grid { Margin = new Thickness(12, 0, 12, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(380) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        AddRow(grid, Header("Familjetyp"), Header("Antal"), Header("BIP-kod"), Header("Källa"));

        BipEntry[] choices = [None, .. catalog.Devices];
        // Typer utan kod först, de behöver åtgärdas.
        foreach (var row in rows.OrderBy(r => r.Entry != null).ThenBy(r => r.TypeName, NaturalComparer.Instance))
        {
            var combo = new ComboBox
            {
                ItemsSource = choices, DisplayMemberPath = nameof(BipEntry.Label), Margin = new Thickness(0, 2, 0, 2),
                MaxDropDownHeight = 420,
                SelectedItem = row.Entry == null ? None : catalog.ByKey(row.Entry.Key) ?? None,
            };
            TextSearch.SetTextPath(combo, nameof(BipEntry.Name));
            var source = Cell(row.Source);
            if (row.Entry == null) source.Foreground = Brushes.Firebrick;
            combo.SelectionChanged += (_, _) =>
            {
                row.Entry = combo.SelectedItem is BipEntry { Key.Length: > 0 } e ? e : null;
                source.Text = row.Entry == null ? "Ingen kod" : "Eget val";
                source.Foreground = row.Entry == null ? Brushes.Firebrick : SystemColors.ControlTextBrush;
            };
            AddRow(grid, Cell(row.TypeName), Cell(row.Count.ToString()), combo, source);
        }

        var ok = new Button { Content = "Fortsätt", IsDefault = true, MinWidth = 100, Padding = new Thickness(12, 4, 12, 4) };
        ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Avbryt", IsCancel = true, MinWidth = 80, Margin = new Thickness(8, 0, 0, 0) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12), Children = { ok, cancel },
        };
        DockPanel.SetDock(intro, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = new DockPanel
        {
            Children = { intro, buttons, new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } },
        };
    }

    private static TextBlock Cell(string text) => new()
    {
        Text = text, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
    };

    private static TextBlock Header(string text)
    {
        var t = Cell(text);
        t.FontWeight = FontWeights.SemiBold;
        t.Margin = new Thickness(0, 0, 12, 4);
        return t;
    }

    private static void AddRow(Grid grid, params FrameworkElement[] cells)
    {
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int c = 0; c < cells.Length; c++)
        {
            // Källan får luft till kodlistan.
            if (c == 3) cells[c].Margin = new Thickness(12, cells[c].Margin.Top, 0, cells[c].Margin.Bottom);
            Grid.SetRow(cells[c], grid.RowDefinitions.Count - 1);
            Grid.SetColumn(cells[c], c);
            grid.Children.Add(cells[c]);
        }
    }
}
