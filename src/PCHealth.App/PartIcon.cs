using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PCHealth.App;

/// <summary>
/// Our own pixel icons for each kind of part, in Nya's pixel style. Deliberately not vendor logos
/// (AMD, NVIDIA, Intel, Windows…): those are trademarks whose owners don't allow them in other apps.
/// The brand still shows as text in the part's name.
/// </summary>
static class PartIcon
{
    static readonly Dictionary<string, string[]> Maps = new()
    {
        ["cpu"] =
        [
            "..#.##.#..",
            ".########.",
            "##......##",
            ".#.####.#.",
            "##.#..#.##",
            "##.#..#.##",
            ".#.####.#.",
            "##......##",
            ".########.",
            "..#.##.#..",
        ],
        ["gpu"] =
        [
            "..........",
            "##########",
            "#..####..#",
            "#.#....#.#",
            "#.#.##.#.#",
            "#.#.##.#.#",
            "#.#....#.#",
            "#..####..#",
            "##########",
            ".#.#.#....",
        ],
        ["memory"] =
        [
            "..........",
            "..........",
            "##########",
            "#.##.##.##",
            "#.##.##.##",
            "#.##.##.##",
            "##########",
            "#.#.##.#.#",
            "..........",
            "..........",
        ],
        ["board"] =
        [
            "##########",
            "#..#.....#",
            "#..#.###.#",
            "####.###.#",
            "#....###.#",
            "#.##.....#",
            "#.##.#.#.#",
            "#....#.#.#",
            "#.##.....#",
            "##########",
        ],
        ["disk"] =
        [
            ".########.",
            "#........#",
            "#.######.#",
            "#.#....#.#",
            "#.#.##.#.#",
            "#.#....#.#",
            "#.######.#",
            "#........#",
            "#.....##.#",
            ".########.",
        ],
        ["network"] =
        [
            ".########.",
            "#........#",
            "#.######.#",
            "#.#....#.#",
            "#.#....#.#",
            "#.##..##.#",
            "#..####..#",
            "#........#",
            "#........#",
            ".########.",
        ],
        ["logs"] =
        [
            ".######...",
            "#......#..",
            "#.####.#..",
            "#......#..",
            "#.###..#..",
            "#......#..",
            "#.####.#..",
            "#......#..",
            ".######...",
            "..........",
        ],
        ["os"] =
        [
            "..........",
            "##########",
            "##########",
            "#........#",
            "#........#",
            "#........#",
            "#........#",
            "#........#",
            "##########",
            "..........",
        ],
    };

    public static Path Create(string kind, double size, Brush fill)
    {
        var map = Maps.GetValueOrDefault(kind == "storage" ? "disk" : kind) ?? Maps["board"];
        var g = new GeometryGroup();
        for (int y = 0; y < map.Length; y++)
            for (int x = 0; x < map[y].Length; x++)
                if (map[y][x] == '#') g.Children.Add(new RectangleGeometry(new Rect(x, y, 1.02, 1.02)));
        // Fixed 10 × 10 box so every icon lines up, whatever rows it uses
        g.Children.Add(new RectangleGeometry(new Rect(0, 0, 0.001, 0.001)));
        g.Children.Add(new RectangleGeometry(new Rect(9.999, 9.999, 0.001, 0.001)));
        g.Freeze();
        return new Path
        {
            Data = g, Fill = fill, Stretch = Stretch.Uniform, Width = size, Height = size,
            SnapsToDevicePixels = true, VerticalAlignment = VerticalAlignment.Center,
        };
    }
}
