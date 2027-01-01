using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Trysac.UnityCaptureCompare.Tests;

internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Root = Directory.CreateTempSubdirectory("ucc").FullName;
    }

    public string Root { get; }

    public void Dispose()
    {
        Directory.Delete(Root, true);
    }
}

internal static class Clock
{
    public static readonly DateTimeOffset Now = new(2025, 1, 2, 3, 4, 5, TimeSpan.Zero);

    public static DateTimeOffset Fixed() => Now;
}

internal static class Images
{
    public static PngImage Reference(int w, int h)
    {
        var p = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = ((y * w) + x) * 4;
                p[i] = (byte)(x % 100);
                p[i + 1] = (byte)(y % 100);
                p[i + 2] = (byte)((x + y) % 100);
                p[i + 3] = 255;
            }
        }
        return new PngImage(w, h, p);
    }

    public static PngImage Shift(PngImage r, int delta, Func<int, int, bool> pick)
    {
        var p = r.Pixels.ToArray();
        for (var y = 0; y < r.Height; y++)
        {
            for (var x = 0; x < r.Width; x++)
            {
                if (pick(x, y))
                {
                    var i = ((y * r.Width) + x) * 4;
                    p[i] = (byte)(p[i] + delta);
                    p[i + 1] = (byte)(p[i + 1] + delta);
                    p[i + 2] = (byte)(p[i + 2] + delta);
                }
            }
        }
        return new PngImage(r.Width, r.Height, p);
    }

    public static PngImage Solid(int w, int h, int v)
    {
        var p = new byte[w * h * 4];
        for (var i = 0; i < p.Length; i += 4)
        {
            p[i] = (byte)v;
            p[i + 1] = (byte)v;
            p[i + 2] = (byte)v;
            p[i + 3] = 255;
        }
        return new PngImage(w, h, p);
    }

    public static PngImage WithAlpha(PngImage img, int alpha)
    {
        var p = img.Pixels.ToArray();
        for (var i = 3; i < p.Length; i += 4)
        {
            p[i] = (byte)alpha;
        }
        return new PngImage(img.Width, img.Height, p);
    }

}

internal static class RawPng
{
    public static byte[] Z(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Fastest, true))
        {
            z.Write(raw);
        }
        return ms.ToArray();
    }

    public static byte[] Png(int w, int h, int depth, int colorType, int interlace, byte[] idat)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)w);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)h);
        ihdr[8] = (byte)depth;
        ihdr[9] = (byte)colorType;
        ihdr[12] = (byte)interlace;
        Chunk(ms, "IHDR", ihdr);
        Chunk(ms, "IDAT", idat);
        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    public static void Chunk(MemoryStream ms, string type, byte[] payload)
    {
        var len = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(len, (uint)payload.Length);
        ms.Write(len);
        var body = new byte[payload.Length + 4];
        Encoding.ASCII.GetBytes(type, body);
        payload.CopyTo(body, 4);
        ms.Write(body);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, PngCodec.Crc32(body));
        ms.Write(crc);
    }

    public static byte[] Build(int w, int h, int colorType, int channels, byte[] samples, Func<int, int> filterForRow)
    {
        var stride = w * channels;
        var raw = new byte[h * (stride + 1)];
        for (var y = 0; y < h; y++)
        {
            var f = filterForRow(y);
            raw[y * (stride + 1)] = (byte)f;
            for (var x = 0; x < stride; x++)
            {
                int a = x >= channels ? samples[(y * stride) + x - channels] : 0;
                int b = y > 0 ? samples[((y - 1) * stride) + x] : 0;
                int c = x >= channels && y > 0 ? samples[((y - 1) * stride) + x - channels] : 0;
                int s = samples[(y * stride) + x];
                var p = f switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    _ => Paeth(a, b, c),
                };
                raw[(y * (stride + 1)) + 1 + x] = (byte)((s - p) & 0xFF);
            }
        }
        return Png(w, h, 8, colorType, 0, Z(raw));
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc)
        {
            return a;
        }
        return pb <= pc ? b : c;
    }
}
