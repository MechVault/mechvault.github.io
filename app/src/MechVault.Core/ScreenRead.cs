using System.IO.Compression;

namespace MechVault.Core;

public sealed class Pixels
{
    public int W { get; }
    public int H { get; }
    public int Stride { get; }
    public byte[] Bgra { get; }

    public Pixels(int w, int h, byte[] bgra, int stride = 0)
    {
        W = w; H = h; Stride = stride == 0 ? w * 4 : stride; Bgra = bgra;
    }

    public static Pixels White(int w, int h)
    {
        var b = new byte[w * h * 4];
        Array.Fill(b, (byte)255);
        return new Pixels(w, h, b);
    }
}

public readonly record struct Rect(int X, int Y, int W, int H)
{
    public bool IsEmpty => W <= 0 || H <= 0;
}

public static class BalanceReader
{
    public sealed record Currency(string Key, float HueMin, float HueMax);

    public static readonly Currency[] Currencies = { new("credits", 172f, 206f), new("acoins", 278f, 322f) };

    static float Hue(byte r, byte g, byte b, out float s, out float v)
    {
        float rf = r / 255f, gf = g / 255f, bf = b / 255f;
        float max = Math.Max(rf, Math.Max(gf, bf)), min = Math.Min(rf, Math.Min(gf, bf));
        v = max; s = max <= 0 ? 0 : (max - min) / max;
        if (max - min < 1e-4f) return 0;
        float h;
        if (max == rf) h = 60 * (((gf - bf) / (max - min)) % 6);
        else if (max == gf) h = 60 * (((bf - rf) / (max - min)) + 2);
        else h = 60 * (((rf - gf) / (max - min)) + 4);
        return h < 0 ? h + 360 : h;
    }

    public static Rect FindAmountRect(Pixels src, float hueMin, float hueMax) => FindAmount(src, hueMin, hueMax)?.Rect ?? default;

    public static AmountHit? FindAmount(Pixels src, float hueMin, float hueMax)
    {
        int W = src.W, H = src.H;
        int x0 = (int)(W * 0.45), y1 = Math.Min(H, Math.Max(20, (int)(H * 0.085)));
        int w = W - x0, h = y1;
        if (w <= 0 || h <= 0) return null;
        var col = new int[w];
        var mask = new bool[w * h];
        var hues = new float[w * h];
        var buf = src.Bgra;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * src.Stride + (x0 + x) * 4;
                float hu = Hue(buf[i + 2], buf[i + 1], buf[i], out var s, out var v);
                if (s > 0.55f && v > 0.55f && hu >= hueMin && hu <= hueMax) { col[x]++; mask[y * w + x] = true; hues[y * w + x] = hu; }
            }

        int minCol = Math.Max(2, h / 12), gap = Math.Max(3, W / 400);
        var clusters = new List<int[]>();
        int start = -1, last = -1;
        for (int x = 0; x < w; x++)
        {
            if (col[x] >= minCol)
            {
                if (start < 0) start = x;
                else if (x - last > gap) { clusters.Add(new[] { start, last }); start = x; }
                last = x;
            }
        }
        if (start >= 0) clusters.Add(new[] { start, last });

        clusters.RemoveAll(c => c[1] - c[0] < Math.Max(4, W / 300));
        if (clusters.Count < 2) return null;

        int[]? icon = null, plus = null;

        for (int a = 0; a < clusters.Count - 1 && icon is null; a++)
            for (int b = clusters.Count - 1; b > a; b--)
            {
                int dist = clusters[b][0] - clusters[a][1];
                if (dist > W * 0.03 && dist < W * 0.12) { icon = clusters[a]; plus = clusters[b]; break; }
            }
        if (icon is null || plus is null) return null;

        int top = h, bot = -1;
        for (int y = 0; y < h; y++)
            for (int x = plus[0]; x <= plus[1]; x++)
                if (mask[y * w + x]) { if (y < top) top = y; if (y > bot) bot = y; break; }
        if (bot - top < 8) return null;

        int left = icon[1] + 3, right = plus[0] - 2;
        if (right - left < 10) return null;

        int it = h, ib = -1, n = 0; double hs = 0;
        for (int y = 0; y < h; y++)
            for (int x = icon[0]; x <= icon[1]; x++)
                if (mask[y * w + x]) { if (y < it) it = y; if (y > ib) ib = y; n++; hs += hues[y * w + x]; }
        if (ib < it) return null;
        int iw = icon[1] - icon[0] + 1, ih = ib - it + 1;
        var rect = new Rect(x0 + left, top, right - left, bot - top + 1);
        return new AmountHit(rect, (x0 + (icon[0] + icon[1]) / 2.0) / W, ((it + ib) / 2.0) / H, iw / (double)ih, n / (double)(iw * ih),
            n > 0 ? hs / n : 0, Signature(src, rect));
    }

    static long Signature(Pixels src, Rect r)
    {
        const int GX = 24, GY = 4;
        var cells = new int[GX * GY];
        for (int y = 0; y < r.H; y++)
            for (int x = 0; x < r.W; x++)
            {
                int i = (r.Y + y) * src.Stride + (r.X + x) * 4;
                if (Math.Min(src.Bgra[i], Math.Min(src.Bgra[i + 1], src.Bgra[i + 2])) > 150) cells[(y * GY / r.H) * GX + x * GX / r.W]++;
            }
        double area = Math.Max(1.0, (r.W / (double)GX) * (r.H / (double)GY));
        ulong f = 14695981039346656037UL;
        foreach (var c in cells)
        {
            f ^= (ulong)Math.Min(7, (int)(c * 8 / area));
            f *= 1099511628211UL;
        }
        f ^= (ulong)r.W; f *= 1099511628211UL;
        return unchecked((long)f);
    }

    static void TrimEdgeSlivers(Pixels o, int ox, int oy, int w, int h)
    {
        var ink = new bool[w];
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
                if (o.Bgra[(oy + y) * o.Stride + (ox + x) * 4] == 0) { ink[x] = true; break; }
        int maxW = Math.Max(1, (int)(h * 0.15));
        int edge = Math.Max(1, h / 20);
        int a = 0; while (a < w && !ink[a]) a++;
        if (a < w && a <= edge)
        {
            int e = a; while (e < w && ink[e]) e++;
            if (e - a <= maxW && e < w) Blank(o, ox + a, oy, e - a, h);
        }
        int b = w - 1; while (b >= 0 && !ink[b]) b--;
        if (b >= 0 && w - 1 - b <= edge)
        {
            int e = b; while (e >= 0 && ink[e]) e--;
            if (b - e <= maxW && e >= 0) Blank(o, ox + e + 1, oy, b - e, h);
        }
    }

    static void Blank(Pixels o, int x0, int y0, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y0 + y) * o.Stride + (x0 + x) * 4;
                o.Bgra[i] = 255; o.Bgra[i + 1] = 255; o.Bgra[i + 2] = 255;
            }
    }

    public static Pixels PrepForOcr(Pixels src, Rect r, int scale)
    {
        const int pad = 24;
        int ow = r.W * scale + pad * 2, oh = r.H * scale + pad * 2;
        var o = Pixels.White(ow, oh);
        for (int y = 0; y < r.H * scale; y++)
        {
            double sy = (y + 0.5) / scale - 0.5;
            int y0 = Math.Clamp((int)Math.Floor(sy), 0, r.H - 1), y1 = Math.Min(y0 + 1, r.H - 1);
            double fy = Math.Clamp(sy - y0, 0, 1);
            for (int x = 0; x < r.W * scale; x++)
            {
                double sx = (x + 0.5) / scale - 0.5;
                int xa = Math.Clamp((int)Math.Floor(sx), 0, r.W - 1), xb = Math.Min(xa + 1, r.W - 1);
                double fx = Math.Clamp(sx - xa, 0, 1);
                double mn = 255;
                for (int c = 0; c < 3; c++)
                {
                    double p00 = At(src, r.X + xa, r.Y + y0, c), p10 = At(src, r.X + xb, r.Y + y0, c);
                    double p01 = At(src, r.X + xa, r.Y + y1, c), p11 = At(src, r.X + xb, r.Y + y1, c);
                    var v = (p00 * (1 - fx) + p10 * fx) * (1 - fy) + (p01 * (1 - fx) + p11 * fx) * fy;
                    if (v < mn) mn = v;
                }
                byte val = (byte)(mn > 150 ? 0 : 255);
                int i = (pad + y) * o.Stride + (pad + x) * 4;
                o.Bgra[i] = val; o.Bgra[i + 1] = val; o.Bgra[i + 2] = val; o.Bgra[i + 3] = 255;
            }
        }
        TrimEdgeSlivers(o, pad, pad, r.W * scale, r.H * scale);
        return o;
    }

    static byte At(Pixels p, int x, int y, int c) => p.Bgra[y * p.Stride + x * 4 + c];

    public static ReadGuard Guard { get; set; } = new(null);

    public static async Task<AmountRead?> ReadAmount(Pixels shot, AmountHit hit, Func<Pixels, Task<string>> ocr)
    {
        var seen = new HashSet<double>();
        foreach (var sc in new[] { 2, 3, 1 })
        {
            var v = Num.ParseGameNumber(await ocr(PrepForOcr(shot, hit.Rect, sc)));
            if (v is { } x && x < 1e9)
            {
                if (!seen.Add(x)) return new AmountRead(x, true, hit, shot.W, shot.H);
            }
        }
        return seen.Count == 1 ? new AmountRead(seen.First(), false, hit, shot.W, shot.H) : null;
    }

    public static async Task<Dictionary<string, AmountRead>> Read(Pixels shot, Func<Pixels, Task<string>> ocr)
    {
        var res = new Dictionary<string, AmountRead>();
        var g = Guard;
        foreach (var c in Currencies)
        {
            var hit = FindAmount(shot, c.HueMin, c.HueMax);
            if (hit is null) { g.Forget(c.Key); continue; }
            if (!g.Accept(c.Key, hit, shot.W, shot.H)) continue;
            if (g.Cached(c.Key, hit) is { } prev) { res[c.Key] = prev with { Hit = hit, W = shot.W, H = shot.H }; continue; }
            g.Fast = 6;
            var r = await ReadAmount(shot, hit, ocr);
            if (r is null) { g.Forget(c.Key); continue; }
            g.Remember(c.Key, r);
            res[c.Key] = r;
        }
        return res;
    }
}

public sealed record AmountHit(Rect Rect, double IconX, double IconY, double IconAspect, double Fill, double HueMean, long Sig);

public sealed record AmountRead(double V, bool Strong, AmountHit Hit, int W, int H);

public sealed class ReadGuard
{
    public sealed class Anchor { public double X { get; set; } public double Y { get; set; } public double A { get; set; } public double F { get; set; } public double H { get; set; } public int N { get; set; } }

    readonly string? _file;
    readonly Dictionary<string, List<Anchor>> _anchors = new();
    readonly Dictionary<string, AmountRead?> _last = new();
    readonly object _lock = new();
    public int Fast { get; set; }

    public ReadGuard(string? file)
    {
        _file = file;
        try
        {
            if (file is not null && File.Exists(file) && System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file)) is System.Text.Json.Nodes.JsonObject o)
                foreach (var (k, v) in o)
                    if (v is System.Text.Json.Nodes.JsonArray arr)
                        _anchors[k] = arr.Select(x => new Anchor
                        {
                            X = D(x?["x"]), Y = D(x?["y"]), A = D(x?["a"]), F = D(x?["f"]), H = D(x?["h"]), N = (int)D(x?["n"]),
                        }).ToList();
        }
        catch { }
    }

    static double D(System.Text.Json.Nodes.JsonNode? n) => n is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<double>(out var d) ? d : 0;

    static string Key(string cur, int w, int h) => $"{cur}|{w}x{h}";

    static bool Match(Anchor a, AmountHit h) =>
        Math.Abs(a.X - h.IconX) <= 0.012 && Math.Abs(a.Y - h.IconY) <= 0.015 && Math.Abs(a.H - h.HueMean) <= 10 &&
        Math.Abs(a.F - h.Fill) <= 0.15 && Math.Abs(a.A - h.IconAspect) <= Math.Max(0.25, a.A * 0.25);

    public bool Accept(string cur, AmountHit hit, int w, int h)
    {
        lock (_lock)
        {
            if (!_anchors.TryGetValue(Key(cur, w, h), out var list)) return true;
            var ok = list.Where(a => a.N >= 3).ToList();
            return ok.Count == 0 || ok.Any(a => Match(a, hit));
        }
    }

    public void Learn(string cur, AmountHit hit, int w, int h)
    {
        lock (_lock)
        {
            var k = Key(cur, w, h);
            if (!_anchors.TryGetValue(k, out var list)) _anchors[k] = list = new();
            var m = list.FirstOrDefault(a => Match(a, hit));
            if (m is not null)
            {
                m.N = Math.Min(1000, m.N + 1);
                var q = 1.0 / Math.Min(20, m.N);
                m.X += (hit.IconX - m.X) * q; m.Y += (hit.IconY - m.Y) * q; m.A += (hit.IconAspect - m.A) * q; m.F += (hit.Fill - m.F) * q; m.H += (hit.HueMean - m.H) * q;
                if (m.N == 3 || m.N % 50 == 0) Save();
            }
            else
            {
                list.Add(new Anchor { X = hit.IconX, Y = hit.IconY, A = hit.IconAspect, F = hit.Fill, H = hit.HueMean, N = 1 });
                _anchors[k] = list.OrderByDescending(a => a.N).Take(3).ToList();
            }
        }
    }

    public int Anchors(string cur) { lock (_lock) return _anchors.Where(kv => kv.Key.StartsWith(cur + "|")).Sum(kv => kv.Value.Count(a => a.N >= 3)); }

    public AmountRead? Cached(string cur, AmountHit hit) { lock (_lock) return _last.TryGetValue(cur, out var p) && p is not null && p.Hit.Sig == hit.Sig ? p : null; }

    public void Remember(string cur, AmountRead r) { lock (_lock) _last[cur] = r; }

    public void Forget(string cur) { lock (_lock) _last[cur] = null; }

    void Save()
    {
        if (_file is null) return;
        try
        {
            var o = new System.Text.Json.Nodes.JsonObject();
            foreach (var (k, list) in _anchors)
                o[k] = new System.Text.Json.Nodes.JsonArray(list.Select(a => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                {
                    ["x"] = Math.Round(a.X, 4), ["y"] = Math.Round(a.Y, 4), ["a"] = Math.Round(a.A, 3), ["f"] = Math.Round(a.F, 3), ["h"] = Math.Round(a.H, 1), ["n"] = a.N,
                }).ToArray());
            File.WriteAllText(_file, o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

public static class Png
{
    static readonly uint[] Crc = MakeCrc();

    static uint[] MakeCrc()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new[] { (byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length };
        s.Write(len);
        var td = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        s.Write(td);
        var c = 0xFFFFFFFFu;
        foreach (var b in td) c = Crc[(c ^ b) & 0xFF] ^ (c >> 8);
        c ^= 0xFFFFFFFFu;
        s.Write(new[] { (byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c });
    }

    public static byte[] Encode(Pixels p)
    {
        using var ms = new MemoryStream();
        ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        ihdr[0] = (byte)(p.W >> 24); ihdr[1] = (byte)(p.W >> 16); ihdr[2] = (byte)(p.W >> 8); ihdr[3] = (byte)p.W;
        ihdr[4] = (byte)(p.H >> 24); ihdr[5] = (byte)(p.H >> 16); ihdr[6] = (byte)(p.H >> 8); ihdr[7] = (byte)p.H;
        ihdr[8] = 8; ihdr[9] = 6;
        Chunk(ms, "IHDR", ihdr);
        using (var raw = new MemoryStream())
        {
            using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true))
            {
                var row = new byte[1 + p.W * 4];
                for (var y = 0; y < p.H; y++)
                {
                    row[0] = 0;
                    for (var x = 0; x < p.W; x++)
                    {
                        var i = y * p.Stride + x * 4;
                        row[1 + x * 4] = p.Bgra[i + 2]; row[2 + x * 4] = p.Bgra[i + 1]; row[3 + x * 4] = p.Bgra[i]; row[4 + x * 4] = p.Bgra[i + 3];
                    }
                    z.Write(row);
                }
            }
            Chunk(ms, "IDAT", raw.ToArray());
        }
        Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }
}
