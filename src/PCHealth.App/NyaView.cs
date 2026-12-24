using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>Draws Janitor Nya (pixel art from assets/nya.txt) in the active theme's colors.</summary>
static class NyaView
{
    static readonly Lazy<string> Source = new(() =>
    {
        using var s = typeof(NyaView).Assembly.GetManifestResourceStream("nya.txt")!;
        return new StreamReader(s).ReadToEnd();
    });

    public static FrameworkElement Face(Mood mood, double size)
    {
        var rows = NyaArt.Face(mood, Source.Value);
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            // Transparent box the size of the canvas so every face has the same size even when edge rows are empty
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, NyaArt.Size, NyaArt.Size));
            for (int y = 0; y < NyaArt.Size; y++)
                for (int x = 0; x < NyaArt.Size; x++)
                    if (Color(rows[y][x]) is { } b)
                        dc.DrawRectangle(b, null, new Rect(x, y, 1, 1));
        }
        group.Freeze();
        var img = new Image { Source = new DrawingImage(group), Width = size, Height = size, Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
        RenderOptions.SetEdgeMode(img, EdgeMode.Aliased);
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        System.Windows.Automation.AutomationProperties.SetName(img, "Nya");
        return img;
    }

    static Brush? Color(char c) => c switch
    {
        'o' => Theme.P.NyaLine,
        'w' => Theme.P.NyaFur,
        'g' => Theme.P.NyaGlass,
        'p' => Theme.P.NyaCheek,
        _ => null,
    };
}
