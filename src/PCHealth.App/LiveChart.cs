using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>Scrolling line chart. One axis, with grid lines and values under the mouse.</summary>
class LiveChart : FrameworkElement
{
    double Left => Spark ? 2 : 44;
    double Right => Spark ? 2 : 8;
    double Top => Spark ? 4 : 8;
    double Bottom => Spark ? 4 : Compact ? 4 : 22;
    static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(5); // longer gaps break the line (e.g. after the PC slept)

    readonly int _index;
    readonly LiveChartDef _def;
    readonly Pen[] _pens;
    readonly IReadOnlyList<LiveSample> _samples;
    readonly int[] _show; // which series (lines) to draw
    double? _hoverX;

    public TimeSpan Range { get; set; }

    /// <summary>Small version for inside a box: no "1 min ago / now" labels under the chart.</summary>
    public bool Compact { get; init; }

    /// <summary>Sparkline for a row in the Hardware tree: just the line(s), no axis, no hover box.</summary>
    public bool Spark { get; init; }

    public LiveChart(int index, IReadOnlyList<LiveSample> samples, int[]? series = null)
    {
        _index = index;
        _def = LiveMonitor.Charts[index];
        _samples = samples;
        _show = series ?? [.. Enumerable.Range(0, _def.Series.Length)];
        _pens = _def.Series.Select(s =>
        {
            var pen = new Pen(Ui.B(s.Color), 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            return pen;
        }).ToArray();
        MinHeight = 60;
        ClipToBounds = true;
        MouseMove += (_, e) => { _hoverX = e.GetPosition(this).X; InvalidateVisual(); };
        MouseLeave += (_, _) => { _hoverX = null; InvalidateVisual(); };
    }

    /// <summary>For testing: show the hover line at position 0–1.</summary>
    public void HoverAt(double fraction) { _hoverX = Left + fraction * (ActualWidth - Left - Right); InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        L.Apply();
        double w = ActualWidth - Left - Right, h = ActualHeight - Top - Bottom;
        dc.DrawRectangle(Theme.P.Card, null, new Rect(0, 0, ActualWidth, ActualHeight)); // so the mouse is detected over empty space
        if (w <= 0 || h <= 0) return;

        var end = _samples.Count > 0 ? _samples[^1].Time : DateTime.Now;
        var start = end - Range;
        int first = 0;
        while (first < _samples.Count && _samples[first].Time < start) first++;

        double min = double.MaxValue, max = double.MinValue;
        for (int i = first; i < _samples.Count; i++)
            foreach (int s in _show)
                if (_samples[i].Values[_index][s] is float f) { min = Math.Min(min, f); max = Math.Max(max, f); }
        bool hasData = max > double.MinValue;
        if (!hasData && Spark)
        {
            dc.DrawLine(new Pen(Ui.CardBorder, 1), new Point(Left, Top + h / 2), new Point(Left + w, Top + h / 2));
            return;
        }
        if (!hasData && Compact)
        {
            // Small box: just the message, no empty axis
            var msg = Label(L.T("Sensor not readable", "Sensor tidak terbaca"), 12, Ui.Muted);
            dc.DrawText(msg, new Point((ActualWidth - msg.Width) / 2, (ActualHeight - msg.Height) / 2));
            return;
        }
        if (!hasData) { min = 0; max = 100; }
        var (lo, hi, step) = Axis(min, max);

        double X(DateTime t) => Left + (t - start) / Range * w;
        double Y(double v) => Top + h - (v - lo) / (hi - lo) * h;

        // Grid lines & axis labels (a sparkline only gets a faint baseline)
        var grid = new Pen(Ui.CardBorder, 1);
        if (Spark) dc.DrawLine(grid, new Point(Left, Top + h + 0.5), new Point(Left + w, Top + h + 0.5));
        else {
        int every = h < 90 ? 2 : 1; // short box: skip every other axis label so they don't crowd
        int topTick = (int)Math.Round((hi - lo) / step), tick = -1;
        for (double v = lo; v <= hi + step / 1000; v += step)
        {
            tick++;
            // Very short (a small box in a small window): only the bottom and top labels
            if (h < 56 ? tick != 0 && tick != topTick : tick % every != 0) continue;
            double y = Math.Round(Y(v)) + 0.5;
            dc.DrawLine(grid, new Point(Left, y), new Point(Left + w, y));
            var ft = Label(v.ToString("N0"), 11, Ui.Muted);
            dc.DrawText(ft, new Point(Left - 8 - ft.Width, y - ft.Height / 2));
        }
        }
        if (!Compact && !Spark)
        {
            dc.DrawText(Label(L.T($"{Range.TotalMinutes:0} min ago", $"{Range.TotalMinutes:0} menit lalu"), 11, Ui.Muted), new Point(Left, Top + h + 6));
            var now = Label(L.T("now", "sekarang"), 11, Ui.Muted);
            dc.DrawText(now, new Point(Left + w - now.Width, Top + h + 6));
        }

        if (!hasData)
        {
            var none = Label(L.T("Sensor not readable", "Sensor tidak terbaca"), 13, Ui.Muted);
            dc.DrawText(none, new Point(Left + (w - none.Width) / 2, Top + (h - none.Height) / 2));
            return;
        }

        foreach (int s in _show)
        {
            var geo = new StreamGeometry();
            Point? last = null;
            using (var g = geo.Open())
            {
                DateTime prev = default;
                for (int i = first; i < _samples.Count; i++)
                {
                    if (_samples[i].Values[_index][s] is not float v) { last = null; continue; }
                    var p = new Point(X(_samples[i].Time), Y(v));
                    if (last is null || _samples[i].Time - prev > MaxGap) g.BeginFigure(p, false, false);
                    else g.LineTo(p, true, true);
                    last = p;
                    prev = _samples[i].Time;
                }
            }
            geo.Freeze();
            dc.DrawGeometry(null, _pens[s], geo);
        }

        if (!Spark && _hoverX is double hx && hx >= Left && hx <= Left + w) DrawHover(dc, hx, first, X, Y, w);
    }

    void DrawHover(DrawingContext dc, double hx, int first, Func<DateTime, double> X, Func<double, double> Y, double w)
    {
        LiveSample? near = null;
        for (int i = first; i < _samples.Count; i++)
            if (near is null || Math.Abs(X(_samples[i].Time) - hx) < Math.Abs(X(near.Time) - hx)) near = _samples[i];
        if (near is null) return;

        double x = X(near.Time);
        dc.DrawLine(new Pen(Ui.Faint, 1), new Point(x, Top), new Point(x, ActualHeight - Bottom));

        var lines = new List<(Brush? Color, FormattedText Text)> { (null, Label(near.Time.ToString("HH:mm:ss"), 11, Ui.Muted)) };
        foreach (int s in _show)
        {
            var v = near.Values[_index][s];
            if (v is float f) dc.DrawEllipse(_pens[s].Brush, new Pen(Theme.P.Card, 2), new Point(x, Y(f)), 5, 5);
            lines.Add((_pens[s].Brush, Label($"{_def.Series[s].Name}  {Format(v, _def.Unit)}", 12, Ui.Text)));
        }

        double bw = lines.Max(l => l.Text.Width) + 34, bh = lines.Sum(l => l.Text.Height + 3) + 11;
        double bx = x + 12 + bw > Left + w ? x - 12 - bw : x + 12;
        bx = Math.Max(0, bx);
        dc.DrawRoundedRectangle(Theme.P.Card, new Pen(Ui.CardBorder, 1), new Rect(bx, Top, bw, bh), 6, 6);
        double y = Top + 7;
        foreach (var (color, text) in lines)
        {
            if (color is not null) dc.DrawRoundedRectangle(color, null, new Rect(bx + 10, y + text.Height / 2 - 1.5, 10, 3), 1.5, 1.5);
            dc.DrawText(text, new Point(bx + (color is null ? 10 : 25), y));
            y += text.Height + 3;
        }
    }

    // Round the axis limit to a number that's easy to read
    (double Lo, double Hi, double Step) Axis(double min, double max)
    {
        if (_def.FixedMax is double fm) return (0, fm, fm / 4);
        if (_def.FromZero) min = 0;
        double span = Math.Max(max - min, _def.FromZero ? 10 : 20) * 1.1;
        double raw = span / 4, mag = Math.Pow(10, Math.Floor(Math.Log10(raw))), n = raw / mag;
        double step = (n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10) * mag;
        double lo = Math.Floor(min / step) * step;
        double hi = Math.Max(Math.Ceiling(max / step) * step, lo + 4 * step);
        return (lo, hi, step);
    }

    public static string Format(double? v, string unit) =>
        v is double d ? $"{d.ToString(NumberFormat(unit))} {unit}" : "n/a";

    public static string NumberFormat(string unit) => unit is "W" or "°C" or "MB/s" or "Mbps" ? "N1" : "N0";

    FormattedText Label(string text, double size, Brush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
