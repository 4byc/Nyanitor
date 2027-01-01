using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using PCHealth.Core;
using Path = Avalonia.Controls.Shapes.Path;

namespace Nyanitor.Linux;

/// <summary>Our own pixel icons in Nya's style, the same as on Windows, plus those Windows takes from its icon font.</summary>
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
        ["home"] =
        [
            "....##....",
            "...####...",
            "..##..##..",
            ".##....##.",
            "##......##",
            ".#......#.",
            ".#..##..#.",
            ".#..##..#.",
            ".#..##..#.",
            ".########.",
        ],
        ["settings"] =
        [
            "..........",
            ".##.......",
            "#..#######",
            ".##.......",
            ".......##.",
            "#######..#",
            ".......##.",
            "..##......",
            "##..######",
            "..##......",
        ],
        ["back"] =
        [
            "..........",
            "...#......",
            "..##......",
            ".##.......",
            "##########",
            "##########",
            ".##.......",
            "..##......",
            "...#......",
            "..........",
        ],
    };

    public static Path Create(string kind, double size, IBrush fill)
    {
        var map = Maps.GetValueOrDefault(kind == "storage" ? "disk" : kind) ?? Maps["board"];
        // Fixed 10 × 10 box so every icon lines up, whatever rows it uses
        var g = new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 0.001, 0.001)), new RectangleGeometry(new Rect(9.999, 9.999, 0.001, 0.001)) } };
        for (int y = 0; y < map.Length; y++)
            for (int x = 0; x < map[y].Length; x++)
                if (map[y][x] == '#') g.Children.Add(new RectangleGeometry(new Rect(x, y, 1.02, 1.02)));
        var path = new Path { Data = g, Fill = fill, Stretch = Stretch.Uniform, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetEdgeMode(path, EdgeMode.Aliased);
        return path;
    }
}
