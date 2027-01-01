using System.Buffers.Binary;
using System.IO.Compression;

namespace Trysac.UnityCaptureCompare;

/// <summary>The zlib container (RFC 1950) around deflate. ZLibStream does not exist in netstandard2.1, which Unity uses, so both builds share this code.</summary>
internal static class Zlib
{
    private const uint Modulus = 65521;

    /// <summary>Compresses data into a zlib stream.</summary>
    public static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        output.WriteByte(0x78);
        output.WriteByte(0x01);
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, true))
        {
            deflate.Write(data, 0, data.Length);
        }
        var sum = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(sum, Adler32(data));
        output.Write(sum, 0, sum.Length);
        return output.ToArray();
    }

    /// <summary>Fills the target exactly and checks header and checksum.</summary>
    /// <exception cref="InvalidDataException">The stream is truncated, too long or corrupt.</exception>
    public static void Decompress(byte[] stream, byte[] target)
    {
        if (stream.Length < 6 || (stream[0] & 0x0F) != 8 || ((stream[0] << 8) | stream[1]) % 31 != 0 || (stream[1] & 0x20) != 0)
        {
            throw new InvalidDataException("not a zlib stream");
        }
        using var input = new MemoryStream(stream, 2, stream.Length - 6);
        using var inflate = new DeflateStream(input, CompressionMode.Decompress);
        var read = 0;
        while (read < target.Length)
        {
            var n = inflate.Read(target, read, target.Length - read);
            if (n == 0)
            {
                throw new InvalidDataException("the image data is too short");
            }
            read += n;
        }
        if (inflate.ReadByte() >= 0)
        {
            throw new InvalidDataException("the image data is too long");
        }
        if (BinaryPrimitives.ReadUInt32BigEndian(stream.AsSpan(stream.Length - 4)) != Adler32(target))
        {
            throw new InvalidDataException("the image data checksum is wrong");
        }
    }

    private static uint Adler32(byte[] data)
    {
        uint a = 1;
        uint b = 0;
        foreach (var x in data)
        {
            a = (a + x) % Modulus;
            b = (b + a) % Modulus;
        }
        return (b << 16) | a;
    }
}
