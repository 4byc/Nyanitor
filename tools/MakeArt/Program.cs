// Makes the app icon (.ico, plus a large .png) and the installer pictures from the pixel art in assets/icon.txt.
// Plain .NET only: pixels are filled directly and stored as PNGs inside an ICO container.
//   dotnet run --project tools/MakeArt -- assets/icon.txt assets/<app>.ico installer/art
// (the third argument is optional: installer dialog & banner pictures)
// Nyanitor and NyaPad use this same program, each with its own icon.txt.
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

if (args.Length is < 2 or > 3) { Console.Error.WriteLine("usage: MakeArt <icon.txt> <out.ico> [installer-art-dir]"); return 1; }

uint Argb(string hex) => 0xFF000000 | Convert.ToUInt32(hex.TrimStart('#'), 16);
var colors = new Dictionary<char, uint>
{
    ['o'] = Argb("#2A1E38"), ['w'] = Argb("#F3ECF8"), ['g'] = Argb("#7CC8FF"), ['p'] = Argb("#FF5FA2"),
    ['e'] = Argb("#4ADE80"), ['k'] = Argb("#1B2340"), ['r'] = Argb("#FF6B6B"),
};

var lines = File.ReadAllLines(args[0]);
uint Setting(string name) => Argb(lines.First(l => l.StartsWith(name + " "))[(name.Length + 1)..].Trim());
string[] Art(int size)
{
    var art = lines.SkipWhile(l => l != $"[{size}]").Skip(1).Take(size).ToArray();
    if (art.Length != size || art.Any(l => l.Length != size || l.Any(c => c != '.' && !colors.ContainsKey(c)))) throw new FormatException($"[{size}] must be {size} lines of {size} known characters");
    return art;
}
uint tile = Setting("tile"), frame = Setting("frame");
string[] large = Art(24), small = Art(16);

void Draw(uint[] px, int width, string[] art, int scale, int left, int top)
{
    for (int y = 0; y < art.Length; y++)
        for (int x = 0; x < art.Length; x++)
            if (colors.TryGetValue(art[y][x], out var c))
                for (int dy = 0; dy < scale; dy++)
                    for (int dx = 0; dx < scale; dx++)
                        px[(top + y * scale + dy) * width + left + x * scale + dx] = c;
}

byte[] Png(int size)
{
    var px = new uint[size * size];
    // A rounded tile; from 32 px up with a border
    double r = size * 0.2, border = size < 32 ? 0 : Math.Max(1, size / 24.0);
    for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double d = RoundedDistance(x + 0.5, y + 0.5, size, r); // <0 inside
            if (d < -border) px[y * size + x] = tile;
            else if (d < 0) px[y * size + x] = frame;
        }
    var art = size < 24 ? small : large;
    int scale = size / art.Length, off = (size - art.Length * scale) / 2;
    Draw(px, size, art, scale, off, off);

    var bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, px, size * 4);
    var enc = new PngBitmapEncoder();
    enc.Frames.Add(BitmapFrame.Create(bmp));
    using var ms = new MemoryStream();
    enc.Save(ms);
    return ms.ToArray();
}

static double RoundedDistance(double x, double y, int size, double r)
{
    double cx = Math.Clamp(x, r, size - r), cy = Math.Clamp(y, r, size - r);
    double inside = Math.Min(Math.Min(x, size - x), Math.Min(y, size - y));
    bool corner = (x < r || x > size - r) && (y < r || y > size - r);
    return corner ? Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r : -inside;
}

int[] sizes = [16, 24, 32, 48, 64, 256];
var images = sizes.Select(Png).ToList();
using (var w = new BinaryWriter(File.Create(args[1])))
{
    w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
    int offset = 6 + 16 * sizes.Length;
    for (int i = 0; i < sizes.Length; i++)
    {
        w.Write((byte)(sizes[i] % 256)); w.Write((byte)(sizes[i] % 256)); // 256 is written as 0
        w.Write((byte)0); w.Write((byte)0);
        w.Write((short)1); w.Write((short)32);
        w.Write(images[i].Length); w.Write(offset);
        offset += images[i].Length;
    }
    foreach (var img in images) w.Write(img);
}
// Large picture, for the README
File.WriteAllBytes(Path.ChangeExtension(args[1], ".png"), images[^1]);
Console.WriteLine($"{args[1]}: {string.Join("/", sizes)} px");

// Installer pictures (WixUI): dialog 493x312 (colored left panel with the icon's art, white right side for text),
// banner 493x58 (title text on the left, colored panel on the right)
if (args.Length > 2)
{
    Directory.CreateDirectory(args[2]);
    Bmp("dialog.bmp", 312, 0, 164, 4);
    Bmp("banner.bmp", 58, 493 - 70, 493, 2);
    Console.WriteLine($"{args[2]}: dialog.bmp, banner.bmp");

    void Bmp(string name, int h, int from, int to, int scale)
    {
        const int w = 493;
        var px = new uint[w * h];
        int edge = from == 0 ? to : from - 1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = x >= from && x < to ? tile : x == edge ? frame : 0xFFFFFFFF;
        Draw(px, w, large, scale, from + (to - from - 24 * scale) / 2, (h - 24 * scale) / 2);
        var enc = new BmpBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4), PixelFormats.Bgr24, null, 0)));
        using var fs = File.Create(Path.Combine(args[2], name));
        enc.Save(fs);
    }
}
return 0;
