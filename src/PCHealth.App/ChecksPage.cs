using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>Logs page: one box per log check (Event Log, BSOD, Drivers); click for its details.</summary>
static class ChecksPage
{
    public static UIElement Build(IReadOnlyDictionary<string, CheckResult> results, string? scanningCheck, int columns, Action<string> open)
    {
        var grid = new UniformGrid { Columns = columns, Margin = new Thickness(-6, 0, -6, 0) };
        foreach (var name in MainWindow.LogChecks)
        {
            results.TryGetValue(name, out var r);
            var sp = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            FrameworkElement icon = r is null
                ? new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderBrush = Ui.CardBorder, BorderThickness = new Thickness(2) }
                : Ui.Icon(r.Level, 26);
            DockPanel.SetDock(icon, Dock.Left);
            head.Children.Add(icon);
            if (r is not null)
            {
                var pill = Ui.Pill(r.Level);
                DockPanel.SetDock(pill, Dock.Right);
                head.Children.Add(pill);
            }
            var title = Ui.T(Scanner.Title(name), 15, weight: FontWeights.SemiBold, margin: new Thickness(10, 0, 0, 0), wrap: false);
            title.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(title);
            sp.Children.Add(head);

            if (r is null)
                sp.Children.Add(Ui.T(name == scanningCheck ? L.T("Scanning…", "Memindai…") : L.T("Waiting for the scan…", "Menunggu scan…"), 13, Ui.Muted));
            else
            {
                sp.Children.Add(Ui.T(r.Verdict, 13.5));
                foreach (var h in r.Highlights.Take(2))
                    sp.Children.Add(Ui.T(h, 12.5, Ui.Muted, margin: new Thickness(0, 3, 0, 0), wrap: false));
            }

            var b = Motion.Press(new Button { Content = sp, Style = (Style)Application.Current.FindResource("Tile"), MinHeight = 140, VerticalContentAlignment = VerticalAlignment.Top }, hover: 1.015);
            System.Windows.Automation.AutomationProperties.SetName(b, Scanner.Title(name));
            string n = name;
            b.Click += (_, _) => open(n);
            grid.Children.Add(b);
        }
        return grid;
    }
}
