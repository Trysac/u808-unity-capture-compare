using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Trysac.UnityCaptureCompare;

/// <summary>An image of 8-bit RGBA pixels, row 0 on top.</summary>
public sealed class PngImage
{
    private readonly byte[] _rgba;

    /// <summary>Creates an image.</summary>
    /// <param name="width">Width in pixels, at least 1.</param>
    /// <param name="height">Height in pixels, at least 1.</param>
    /// <param name="rgba">Pixels, four bytes each, row by row.</param>
    /// <exception cref="CaptureException">The buffer does not match the size.</exception>
    public PngImage(int width, int height, byte[] rgba)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (width < 1 || height < 1 || (long)width * height * 4 != rgba.Length)
        {
            throw new CaptureException("invalid_image", "pixel buffer does not match the size");
        }
        Width = width;
        Height = height;
        _rgba = rgba;
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the RGBA pixels.</summary>
    public ReadOnlySpan<byte> Pixels => _rgba;
}

/// <summary>Reads and writes 8-bit non-interlaced PNG files.</summary>
public static class PngCodec
{
    /// <summary>Largest accepted file in bytes.</summary>
    public const int MaxFileBytes = 64 * 1024 * 1024;

    /// <summary>Largest accepted image in pixels.</summary>
    public const long MaxPixels = 40_000_000;

    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly uint[] CrcTable = BuildTable();

    /// <summary>Computes the CRC-32 used by PNG chunks.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The checksum.</returns>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        }
        return c ^ 0xFFFFFFFFu;
    }

    /// <summary>Decodes a PNG (gray, gray+alpha, RGB or RGBA, 8 bits, not interlaced).</summary>
    /// <param name="data">The file bytes.</param>
    /// <returns>The image.</returns>
    /// <exception cref="CaptureException">The file is invalid, unsupported or over a limit.</exception>
    public static PngImage Decode(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length > MaxFileBytes)
        {
            throw new CaptureException("limit_exceeded", "file too large");
        }
        if (data.Length < 8 || !data.AsSpan(0, 8).SequenceEqual(Signature))
        {
            throw new CaptureException("invalid_png", "not a PNG file");
        }
        var pos = 8;
        int width = 0;
        int height = 0;
        var colorType = -1;
        var ended = false;
        using var idat = new MemoryStream();
        while (pos + 12 <= data.Length && !ended)
        {
            var len = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos));
            if (len > (uint)(data.Length - pos - 12))
            {
                throw new CaptureException("invalid_png", "truncated chunk");
            }
            var body = data.AsSpan(pos + 4, (int)len + 4);
            var crc = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 8 + (int)len));
            if (Crc32(body) != crc)
            {
                throw new CaptureException("invalid_png", "chunk checksum mismatch");
            }
            var type = Encoding.ASCII.GetString(body[..4]);
            var payload = body[4..];
            if (type == "IHDR")
            {
                (width, height, colorType) = ReadHeader(payload);
            }
            else if (type == "IDAT")
            {
                idat.Write(payload);
            }
            else if (type == "IEND")
            {
                ended = true;
            }
            pos += 12 + (int)len;
        }
        if (colorType < 0 || !ended)
        {
            throw new CaptureException("invalid_png", "missing header or end chunk");
        }
        var channels = colorType switch
        {
            0 => 1,
            2 => 3,
            4 => 2,
            _ => 4,
        };
        var stride = width * channels;
        var raw = new byte[height * (stride + 1)];
        try
        {
            idat.Position = 0;
            using var z = new ZLibStream(idat, CompressionMode.Decompress, true);
            z.ReadExactly(raw);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            throw new CaptureException("invalid_png", "corrupt image data");
        }
        var pix = Unfilter(raw, width, height, channels);
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            var s = i * channels;
            var d = i * 4;
            switch (channels)
            {
                case 1:
                    rgba[d] = pix[s];
                    rgba[d + 1] = pix[s];
                    rgba[d + 2] = pix[s];
                    rgba[d + 3] = 255;
                    break;
                case 2:
                    rgba[d] = pix[s];
                    rgba[d + 1] = pix[s];
                    rgba[d + 2] = pix[s];
                    rgba[d + 3] = pix[s + 1];
                    break;
                case 3:
                    rgba[d] = pix[s];
                    rgba[d + 1] = pix[s + 1];
                    rgba[d + 2] = pix[s + 2];
                    rgba[d + 3] = 255;
                    break;
                default:
                    pix.AsSpan(s, 4).CopyTo(rgba.AsSpan(d, 4));
                    break;
            }
        }
        return new PngImage(width, height, rgba);
    }

    /// <summary>Encodes an image as an RGB PNG without alpha.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The file bytes.</returns>
    public static byte[] EncodeRgb(PngImage image) => Encode(image, 3);

    /// <summary>Encodes an image as an RGBA PNG.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The file bytes.</returns>
    public static byte[] EncodeRgba(PngImage image) => Encode(image, 4);

    private static (int Width, int Height, int ColorType) ReadHeader(ReadOnlySpan<byte> p)
    {
        if (p.Length != 13)
        {
            throw new CaptureException("invalid_png", "bad header size");
        }
        var w = BinaryPrimitives.ReadUInt32BigEndian(p);
        var h = BinaryPrimitives.ReadUInt32BigEndian(p[4..]);
        if (w == 0 || h == 0 || w > int.MaxValue || h > int.MaxValue || (long)w * h > MaxPixels)
        {
            throw new CaptureException("limit_exceeded", "image size is zero or over the pixel limit");
        }
        if (p[8] != 8 || p[9] is not (0 or 2 or 4 or 6) || p[10] != 0 || p[11] != 0 || p[12] != 0)
        {
            throw new CaptureException("invalid_png", "only 8-bit non-interlaced gray, RGB and RGBA are supported");
        }
        return ((int)w, (int)h, p[9]);
    }

    private static byte[] Unfilter(byte[] raw, int w, int h, int bpp)
    {
        var stride = w * bpp;
        var output = new byte[stride * h];
        for (var y = 0; y < h; y++)
        {
            var filter = raw[y * (stride + 1)];
            if (filter > 4)
            {
                throw new CaptureException("invalid_png", "unknown filter type");
            }
            var src = (y * (stride + 1)) + 1;
            var dst = y * stride;
            for (var x = 0; x < stride; x++)
            {
                var a = x >= bpp ? output[dst + x - bpp] : 0;
                var b = y > 0 ? output[dst - stride + x] : 0;
                var c = x >= bpp && y > 0 ? output[dst - stride + x - bpp] : 0;
                var predictor = filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    _ => Paeth(a, b, c),
                };
                output[dst + x] = (byte)((raw[src + x] + predictor) & 0xFF);
            }
        }
        return output;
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

    private static byte[] Encode(PngImage image, int channels)
    {
        ArgumentNullException.ThrowIfNull(image);
        var px = image.Pixels;
        var w = image.Width;
        var raw = new byte[image.Height * ((w * channels) + 1)];
        var o = 0;
        for (var y = 0; y < image.Height; y++)
        {
            raw[o++] = 0;
            for (var x = 0; x < w; x++)
            {
                var s = ((y * w) + x) * 4;
                raw[o++] = px[s];
                raw[o++] = px[s + 1];
                raw[o++] = px[s + 2];
                if (channels == 4)
                {
                    raw[o++] = px[s + 3];
                }
            }
        }
        using var ms = new MemoryStream();
        ms.Write(Signature);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)w);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)image.Height);
        ihdr[8] = 8;
        ihdr[9] = channels == 4 ? (byte)6 : (byte)2;
        WriteChunk(ms, "IHDR", ihdr);
        using (var z = new MemoryStream())
        {
            using (var zs = new ZLibStream(z, CompressionLevel.Fastest, true))
            {
                zs.Write(raw);
            }
            WriteChunk(ms, "IDAT", z.ToArray());
        }
        WriteChunk(ms, "IEND", []);
        return ms.ToArray();
    }

    private static void WriteChunk(MemoryStream ms, string type, byte[] payload)
    {
        var len = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(len, (uint)payload.Length);
        ms.Write(len);
        var body = new byte[payload.Length + 4];
        Encoding.ASCII.GetBytes(type, body);
        payload.CopyTo(body, 4);
        ms.Write(body);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(body));
        ms.Write(crc);
    }

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            table[n] = c;
        }
        return table;
    }
}
