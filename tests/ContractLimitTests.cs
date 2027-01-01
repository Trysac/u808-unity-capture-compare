using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace Trysac.UnityCaptureCompare.Tests;

public class ContractLimitTests
{
    [Theory]
    [InlineData("c4-capture.v1", "4fa5f454b7b32e9f02d1581c01241b1b8435d3e9632bb4f5b515bd185c7de94d")]
    [InlineData("c4-capture-diff.v1", "a292dc610bcfce3a9afbd44ac595b838fad72adb1785b44d687a7aaa09f7163b")]
    [InlineData("c5-tool-report.v1", "f02112787ac614e62a795cd60e159a6399c6a4866e74eb1d4458455fc00cd3a2")]
    public void SchemaCopiesAreExactAndEmbeddedUnchanged(string name, string sha)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "schemas", name + ".schema.json")).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(sha, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
        var embedded = name switch
        {
            "c4-capture.v1" => Schemas.Capture,
            "c4-capture-diff.v1" => Schemas.CaptureDiff,
            _ => Schemas.ToolReport,
        };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(text), JsonNode.Parse(embedded)));
    }

    [Fact]
    public void TheEvaluationNotesNameTheOfficialFramework() =>
        Assert.Contains("com.unity.testframework.graphics", File.ReadAllText(Path.Combine(RepoRoot(), "docs", "capture-evaluation.md")), StringComparison.Ordinal);

    [Fact]
    public void AFractionalRegionLimitIsRejected() =>
        Assert.Equal("config", Assert.Throws<CaptureException>(() => LimitsFile.Parse("""{"largest_region_px":1.5}""", [])).Code);

    [Theory]
    [InlineData("2025-01-02T03:04:05Z", true)]
    [InlineData("2025-01-02T03:04:05Z\n", false)]
    [InlineData("2025-01-02T03:04:05", false)]
    [InlineData("2025-13-02T03:04:05Z", false)]
    public void DatesNeedATimeZoneAndNoTrailingNewline(string value, bool ok) =>
        Assert.Equal(ok, SchemaValidator.Validate("""{"type":"string","format":"date-time"}""", JsonValue.Create(value)).Count == 0);

    [Fact]
    public void PatternsRejectATrailingNewline() =>
        Assert.NotEmpty(SchemaValidator.Validate("""{"type":"string","pattern":"^[a-f0-9]+$"}""", JsonValue.Create("ab\n")));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void DamagedImageDataIsRejected(int kind)
    {
        var png = PngCodec.EncodeRgb(Images.Reference(8, 8));
        Assert.Equal(8, PngCodec.Decode(png).Width);
        if (kind == 0)
        {
            // Wrong checksum at the end of the zlib stream.
            var (start, length) = Idat(png);
            png[start + 4 + length - 1] ^= 0xFF;
            Seal(png, start, length);
        }
        else
        {
            // The header promises one row more, or one row less, than the data holds.
            BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), kind == 1 ? 9u : 7u);
            Seal(png, 12, 13);
        }
        Assert.Throws<CaptureException>(() => PngCodec.Decode(png));
    }

    [Fact]
    public void AFivePercentDimmerLightFails()
    {
        var reference = Images.Solid(64, 64, 120);
        var r = ImageComparer.Compare(reference, Images.Solid(64, 64, 114), CompareOptions.Defaults);
        Assert.Equal("fail", r.Verdict);
        Assert.Equal(0m, r.Percent.Value);
        Assert.Equal(6m, r.Mean.Value);
    }

    private static (int Start, int Length) Idat(byte[] png)
    {
        var start = png.AsSpan().IndexOf("IDAT"u8);
        return (start, (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(start - 4)));
    }

    private static void Seal(byte[] png, int start, int length) =>
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(start + 4 + length), PngCodec.Crc32(png.AsSpan(start, 4 + length)));

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Library.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }
        return dir ?? throw new InvalidOperationException("repository root not found");
    }
}
