using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using Microsoft.Win32;
using TeleVerktyg.Core;

namespace TeleVerktyg.Ui;

/// <summary>En rad i resultattabellen och de objekt i modellen den gäller.</summary>
public sealed class ResultRow(IReadOnlyList<long> ids, params object?[] cells)
{
    public IReadOnlyList<long> Ids { get; } = ids;
    public object?[] Cells { get; } = cells;
    public string[] Text { get; } = cells.Select(Numbers.Format).ToArray();
}

public enum ResultAction { Close, Show, Apply }

/// <summary>Tabell med sortering, CSV-export, "visa i modellen" och valfri skrivknapp.</summary>
public sealed class ResultWindow : Window
{
    private readonly string[] _headers;
    private readonly DataGrid _grid;
    private List<ResultRow> _rows;

    public ResultAction Action { get; private set; } = ResultAction.Close;
    public List<long> SelectedIds { get; private set; } = [];

    public ResultWindow(IntPtr owner, string title, string summary, string[] headers, List<ResultRow> rows,
        string? applyText = null)
    {
        _headers = headers;
        _rows = rows;
        Title = title;
        Width = 960;
        Height = 620;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        new WindowInteropHelper(this).Owner = owner;

        _grid = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Extended,
            HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            Margin = new Thickness(12, 0, 12, 0), ItemsSource = _rows,
        };
        for (int i = 0; i < headers.Length; i++)
            _grid.Columns.Add(new DataGridTextColumn
            {
                Header = headers[i], Binding = new Binding($"Text[{i}]") { Mode = BindingMode.OneTime }, SortMemberPath = i.ToString(),
            });
        _grid.Sorting += Sort;

        var text = new TextBlock { Text = summary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12),
        };
        if (applyText != null) AddButton(buttons, applyText, () => Finish(ResultAction.Apply));
        AddButton(buttons, "Visa valda i modellen", ShowSelected);
        AddButton(buttons, "Exportera till Excel (CSV)", Export);
        AddButton(buttons, "Stäng", () => Finish(ResultAction.Close)).IsCancel = true;

        DockPanel.SetDock(text, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = new DockPanel { Children = { text, buttons, _grid } };
    }

    private static Button AddButton(Panel panel, string text, Action click)
    {
        // "_" är genvägsmarkör i WPF, dubbla så att parameternamn visas rätt.
        var b = new Button { Content = text.Replace("_", "__"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0) };
        b.Click += (_, _) => click();
        panel.Children.Add(b);
        return b;
    }

    private void Finish(ResultAction action)
    {
        Action = action;
        Close();
    }

    private void ShowSelected()
    {
        SelectedIds = _grid.SelectedItems.Cast<ResultRow>().SelectMany(r => r.Ids).Distinct().ToList();
        if (SelectedIds.Count == 0)
            MessageBox.Show(this, "Markera en eller flera rader först.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
        else
            Finish(ResultAction.Show);
    }

    private void Export()
    {
        var dialog = new SaveFileDialog { Filter = "CSV för Excel (*.csv)|*.csv", FileName = Title + ".csv" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            Csv.Write(dialog.FileName, _headers, _rows.Select(r => r.Cells));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Filen kunde inte sparas. Är den öppen i Excel?\n\n" + e.Message, Title,
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Sort(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        int i = int.Parse(e.Column.SortMemberPath);
        bool descending = e.Column.SortDirection == System.ComponentModel.ListSortDirection.Ascending;
        var ordered = _rows.OrderBy(r => r.Cells[i] switch { double d => d, int n => n, _ => 0.0 })
            .ThenBy(r => r.Text[i], NaturalComparer.Instance).ToList();
        if (descending) ordered.Reverse();
        _rows = ordered;
        _grid.ItemsSource = _rows;
        // Måste sättas sist: byte av ItemsSource nollställer riktningen på alla kolumner.
        e.Column.SortDirection = descending
            ? System.ComponentModel.ListSortDirection.Descending
            : System.ComponentModel.ListSortDirection.Ascending;
    }
}
