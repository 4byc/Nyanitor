using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Shapes;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>One chart box (Hardware → Live, or a part's detail page): title, current value, chart.
/// <paramref name="series"/> limits it to some lines, e.g. only the CPU line on the CPU page.</summary>
class ChartTile : DockPanel
{
    readonly int _index;
    readonly IReadOnlyList<LiveSample> _samples;
    readonly List<Run> _values = [];
    readonly int[] _show;
    public LiveChart Chart { get; }
    public ContentControl Badge { get; } = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };

    public ChartTile(int index, IReadOnlyList<LiveSample> samples, int[]? series = null)
    {
        _index = index;
        _samples = samples;
        var def = LiveMonitor.Charts[index];
        _show = series ?? [.. Enumerable.Range(0, def.Series.Length)];

        var head = new DockPanel();
        SetDock(Badge, Dock.Right);
        head.Children.Add(Badge);
        var title = Ui.T(def.Title, 14, weight: FontWeights.SemiBold, wrap: false);
        title.Inlines.Add(new Run($"  {def.Unit}") { FontSize = 11.5, FontWeight = FontWeights.Normal, Foreground = Ui.Muted });
        head.Children.Add(title);
        SetDock(head, Dock.Top);
        Children.Add(head);

        // Legend doubles as the current value
        var legend = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
        foreach (var s in _show.Select(i => def.Series[i]))
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal };
            item.Children.Add(new Rectangle { Width = 10, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = Ui.B(s.Color), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            var t = Ui.T("", 12, wrap: false, margin: new Thickness(0, 0, 12, 0));
            t.Inlines.Add(new Run(s.Name + " ") { Foreground = Ui.Muted });
            var v = new Run("n/a") { FontWeight = FontWeights.SemiBold };
            _values.Add(v);
            t.Inlines.Add(v);
            item.Children.Add(t);
            legend.Children.Add(item);
        }
        SetDock(legend, Dock.Top);
        Children.Add(legend);
        Children.Add(Chart = new LiveChart(index, samples, _show));
    }

    public void Refresh(TimeSpan range)
    {
        L.Apply();
        string format = LiveChart.NumberFormat(LiveMonitor.Charts[_index].Unit);
        for (int s = 0; s < _values.Count; s++)
            _values[s].Text = (_samples.Count > 0 ? _samples[^1].Values[_index][_show[s]] : null)?.ToString(format) ?? "n/a";
        Chart.Range = range;
        Chart.InvalidateVisual();
    }
}

/// <summary>Chart detail: large chart with a min, average, max table.</summary>
class ChartDetail : StackPanel
{
    readonly int _index;
    readonly IReadOnlyList<LiveSample> _samples;
    readonly TextBlock[][] _cells;
    readonly LiveChart _chart;

    public ChartDetail(int index, IReadOnlyList<LiveSample> samples)
    {
        _index = index;
        _samples = samples;
        var def = LiveMonitor.Charts[index];
        Children.Add(_chart = new LiveChart(index, samples) { Height = 320 });

        var t = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        t.ColumnDefinitions.Add(new ColumnDefinition());
        for (int c = 0; c < 4; c++) t.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        t.RowDefinitions.Add(new RowDefinition());

        void Put(UIElement e, int row, int col) { Grid.SetRow(e, row); Grid.SetColumn(e, col); t.Children.Add(e); }
        string[] heads = [def.Unit, L.T("Now", "Sekarang"), "Min", L.T("Average", "Rata-rata"), L.T("Max", "Maks")];
        for (int c = 0; c < heads.Length; c++)
        {
            var head = Ui.T(heads[c], 12, Ui.Muted, wrap: false);
            head.TextAlignment = c == 0 ? TextAlignment.Left : TextAlignment.Right;
            Put(head, 0, c);
        }

        _cells = new TextBlock[def.Series.Length][];
        for (int s = 0; s < def.Series.Length; s++)
        {
            t.RowDefinitions.Add(new RowDefinition());
            var name = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
            name.Children.Add(new Rectangle { Width = 12, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = Ui.B(def.Series[s].Color), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            name.Children.Add(Ui.T(def.Series[s].Name, 13, wrap: false));
            Put(name, s + 1, 0);
            _cells[s] = new TextBlock[4];
            for (int c = 0; c < 4; c++)
            {
                var cell = Ui.T("", 13, weight: c == 0 ? FontWeights.SemiBold : FontWeights.Normal, margin: new Thickness(0, 5, 0, 0), wrap: false);
                cell.TextAlignment = TextAlignment.Right;
                Put(_cells[s][c] = cell, s + 1, c + 1);
            }
        }
        Children.Add(t);
    }

    public void Refresh(TimeSpan range)
    {
        L.Apply();
        _chart.Range = range;
        _chart.InvalidateVisual();
        var since = _samples.Count > 0 ? _samples[^1].Time - range : DateTime.MinValue;
        var window = _samples.Where(s => s.Time >= since).Select(s => s.Values[_index]).ToList();
        string format = LiveChart.NumberFormat(LiveMonitor.Charts[_index].Unit);
        for (int s = 0; s < _cells.Length; s++)
        {
            var v = window.Select(x => x[s]).OfType<float>().ToList();
            var now = window.Count > 0 ? window[^1][s] : null;
            _cells[s][0].Text = now?.ToString(format) ?? "n/a";
            _cells[s][1].Text = v.Count > 0 ? v.Min().ToString(format) : "–";
            _cells[s][2].Text = v.Count > 0 ? v.Average().ToString(format) : "–";
            _cells[s][3].Text = v.Count > 0 ? v.Max().ToString(format) : "–";
        }
    }
}
