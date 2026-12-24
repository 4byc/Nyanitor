// Makes the Nyanitor icon (.ico, sizes 16/32/48/256) from Janitor Nya's pixel art in assets/nya.txt.
// Plain .NET only: pixels are filled directly and stored as PNGs inside an ICO container.
//   dotnet run --project tools/MakeArt -- assets/nya.txt assets/nyanitor.ico installer/art
// (the third argument is optional: installer dialog & banner pictures)
// Same colors as the Midnight theme in src/PCHealth.App/Theme.cs (the icon doesn't follow the theme).
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PCHealth.Core;

if (args.Length is < 2 or > 3) { Console.Error.WriteLine("usage: MakeArt <nya.txt> <out.ico> [installer-art-dir]"); return 1; }
var face = NyaArt.Face(Mood.Happy, File.ReadAllText(args[0]));

uint Argb(string hex) => 0xFF000000 | Convert.ToUInt32(hex.TrimStart('#'), 16);
var colors = new Dictionary<char, uint>
{
    ['o'] = Argb("#2A1E38"), ['w'] = Argb("#F3ECF8"), ['g'] = Argb("#7CC8FF"), ['p'] = Argb("#FF5FA2"),
};
uint bg = Argb("#17121F"), frame = Argb("#FF5FA2");

byte[] Png(int size)
{
    var px = new uint[size * size];
    // 48 px and up: dark purple rounded square with a pink border (like the NyaLauncy icon in the XMB); small: face only
    bool boxed = size >= 48;
    int scale = boxed ? (int)(size * 0.72) / NyaArt.Size : size / NyaArt.Size;
    if (boxed)
    {
        double r = size * 0.2, border = Math.Max(2, size / 24.0);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double d = RoundedDistance(x + 0.5, y + 0.5, size, r); // <0 inside
                if (d < -border) px[y * size + x] = bg;
                else if (d < 0) px[y * size + x] = frame;
            }
    }
    int off = (size - NyaArt.Size * scale) / 2;
    for (int y = 0; y < NyaArt.Size; y++)
        for (int x = 0; x < NyaArt.Size; x++)
            if (colors.TryGetValue(face[y][x], out var c))
                for (int dy = 0; dy < scale; dy++)
                    for (int dx = 0; dx < scale; dx++)
                        px[(off + y * scale + dy) * size + off + x * scale + dx] = c;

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

int[] sizes = [16, 32, 48, 256];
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
// Large preview for the README
File.WriteAllBytes(Path.ChangeExtension(args[1], ".png"), images[^1]);
Console.WriteLine($"{args[1]}: {string.Join("/", sizes)} px");

// Installer pictures (WixUI): dialog 493x312 (purple left panel + Nya, white right side for text), banner 493x58
if (args.Length > 2)
{
    void Bmp(string path, int w, int h, int panelW, int scale, int faceX, int faceY)
    {
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = x < panelW ? bg : (x == panelW ? frame : 0xFFFFFFFF);
        for (int y = 0; y < NyaArt.Size; y++)
            for (int x = 0; x < NyaArt.Size; x++)
                if (colors.TryGetValue(face[y][x], out var c))
                    for (int dy = 0; dy < scale; dy++)
                        for (int dx = 0; dx < scale; dx++)
                            px[(faceY + y * scale + dy) * w + faceX + x * scale + dx] = c;
        var enc = new BmpBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4), PixelFormats.Bgr24, null, 0)));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
    Directory.CreateDirectory(args[2]);
    Bmp(Path.Combine(args[2], "dialog.bmp"), 493, 312, 164, 6, (164 - 96) / 2, (312 - 96) / 2);
    // Banner: title text on the left, purple panel + small Nya on the right
    BmpBanner(Path.Combine(args[2], "banner.bmp"));
    Console.WriteLine($"{args[2]}: dialog.bmp, banner.bmp");

    void BmpBanner(string path)
    {
        const int w = 493, h = 58, panel = 70;
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = x >= w - panel ? bg : (x == w - panel - 1 ? frame : 0xFFFFFFFF);
        int scale = 3, fx = w - panel + (panel - 48) / 2, fy = (h - 48) / 2;
        for (int y = 0; y < NyaArt.Size; y++)
            for (int x = 0; x < NyaArt.Size; x++)
                if (colors.TryGetValue(face[y][x], out var c))
                    for (int dy = 0; dy < scale; dy++)
                        for (int dx = 0; dx < scale; dx++)
                            px[(fy + y * scale + dy) * w + fx + x * scale + dx] = c;
        var enc = new BmpBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4), PixelFormats.Bgr24, null, 0)));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
return 0;
