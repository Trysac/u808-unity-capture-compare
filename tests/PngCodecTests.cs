using Xunit;

namespace Trysac.UnityCaptureCompare.Tests;

public sealed class PngCodecTests
{
    private static void AssertCode(string code, Action act)
    {
        var ex = Assert.Throws<CaptureException>(act);
        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public void RoundTripsRgb()
    {
        var img = Images.Reference(7, 5);
        var back = PngCodec.Decode(PngCodec.EncodeRgb(img));
        Assert.Equal(7, back.Width);
        Assert.Equal(5, back.Height);
        Assert.True(img.Pixels.SequenceEqual(back.Pixels));
    }

    [Fact]
    public void RoundTripsRgbaWithAlpha()
    {
        var img = Images.WithAlpha(Images.Reference(4, 4), 128);
        var back = PngCodec.Decode(PngCodec.EncodeRgba(img));
        Assert.True(img.Pixels.SequenceEqual(back.Pixels));
        Assert.Equal(128, back.Pixels[3]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void DecodesEveryFilterType(int filter)
    {
        var img = Images.Reference(9, 6);
        var samples = new byte[9 * 6 * 3];
        for (var i = 0; i < 9 * 6; i++)
        {
            for (var c = 0; c < 3; c++)
            {
                samples[(i * 3) + c] = img.Pixels[(i * 4) + c];
            }
        }
        var png = RawPng.Build(9, 6, 2, 3, samples, _ => filter);
        Assert.True(img.Pixels.SequenceEqual(PngCodec.Decode(png).Pixels));
    }

    [Fact]
    public void DecodesGrayGrayAlphaAndRgba()
    {
        var gray = PngCodec.Decode(RawPng.Build(2, 1, 0, 1, [10, 20], _ => 0));
        Assert.Equal(20, gray.Pixels[4]);
        Assert.Equal(255, gray.Pixels[7]);
        var ga = PngCodec.Decode(RawPng.Build(1, 1, 4, 2, [7, 99], _ => 0));
        Assert.Equal(7, ga.Pixels[2]);
        Assert.Equal(99, ga.Pixels[3]);
        var rgba = PngCodec.Decode(RawPng.Build(1, 1, 6, 4, [1, 2, 3, 4], _ => 0));
        Assert.Equal(4, rgba.Pixels[3]);
    }

    [Fact]
    public void RejectsInvalidFiles()
    {
        AssertCode("invalid_png", () => PngCodec.Decode([1, 2, 3]));
        var good = PngCodec.EncodeRgb(Images.Reference(4, 4));
        AssertCode("invalid_png", () => PngCodec.Decode(good[..30]));
        var bad = (byte[])good.Clone();
        bad[20] ^= 0xFF;
        AssertCode("invalid_png", () => PngCodec.Decode(bad));
        AssertCode("invalid_png", () => PngCodec.Decode(RawPng.Png(2, 2, 16, 2, 0, RawPng.Z(new byte[30]))));
        AssertCode("invalid_png", () => PngCodec.Decode(RawPng.Png(2, 2, 8, 2, 1, RawPng.Z(new byte[30]))));
        AssertCode("invalid_png", () => PngCodec.Decode(RawPng.Png(2, 2, 8, 3, 0, RawPng.Z(new byte[30]))));
        AssertCode("invalid_png", () => PngCodec.Decode(RawPng.Png(2, 2, 8, 2, 0, [1, 2, 3, 4, 5])));
        AssertCode("invalid_png", () => PngCodec.Decode(RawPng.Png(2, 2, 8, 2, 0, RawPng.Z(new byte[3]))));
        var filter9 = new byte[2 * ((2 * 3) + 1)];
        filter9[0] = 9;
        AssertCode("invalid_png", () => PngCodec.Decode(RawPng.Png(2, 2, 8, 2, 0, RawPng.Z(filter9))));
    }

    [Fact]
    public void RejectsImagesOverTheLimitsAndMissingChunks()
    {
        AssertCode("limit_exceeded", () => PngCodec.Decode(RawPng.Png(10000, 10000, 8, 2, 0, RawPng.Z(new byte[3]))));
        AssertCode("limit_exceeded", () => PngCodec.Decode(RawPng.Png(0, 2, 8, 2, 0, RawPng.Z(new byte[3]))));
        AssertCode("limit_exceeded", () => PngCodec.Decode(new byte[PngCodec.MaxFileBytes + 1]));
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        RawPng.Chunk(ms, "IEND", []);
        AssertCode("invalid_png", () => PngCodec.Decode(ms.ToArray()));
        using var bad = new MemoryStream();
        bad.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        RawPng.Chunk(bad, "IHDR", [1, 2]);
        AssertCode("invalid_png", () => PngCodec.Decode(bad.ToArray()));
    }

    [Fact]
    public void ChecksArguments()
    {
        Assert.Throws<ArgumentNullException>(() => PngCodec.Decode(null!));
        Assert.Throws<ArgumentNullException>(() => PngCodec.EncodeRgb(null!));
        AssertCode("invalid_image", () => _ = new PngImage(2, 2, new byte[3]));
        AssertCode("invalid_image", () => _ = new PngImage(0, 2, []));
    }

    [Fact]
    public void Crc32MatchesTheKnownCheckValue()
    {
        Assert.Equal(0xCBF43926u, PngCodec.Crc32("123456789"u8));
    }
}
