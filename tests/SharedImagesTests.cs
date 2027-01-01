using System.Globalization;
using System.Text.Json.Nodes;
using Xunit;

namespace Trysac.UnityCaptureCompare.Tests;

/// <summary>The image set and expected values are the ones of u802-ue-capture-toolset: both tools must give the same figures.</summary>
public sealed class SharedImagesTests : IDisposable
{
    private static readonly string[] Measures = ["percent_over_tolerance", "largest_region_px", "mean_difference"];

    private readonly TempDir _dir = new();

    private static string Folder => Path.Combine(AppContext.BaseDirectory, "fixtures", "compare");

    private static JsonObject Cases => JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, "expected.json")))!["cases"]!.AsObject();

    public static TheoryData<string> Names()
    {
        var data = new TheoryData<string>();
        foreach (var c in Cases)
        {
            data.Add(c.Key);
        }
        return data;
    }

    public void Dispose() => _dir.Dispose();

    [Fact(DisplayName = "shared-images: the set has the eight cases")]
    public void TheSetIsComplete() => Assert.Equal(8, Cases.Count);

    [Theory(DisplayName = "shared-images: the comparer gives the shared values")]
    [MemberData(nameof(Names))]
    public void TheComparerGivesTheSharedValues(string name)
    {
        var expected = Cases[name]!;
        var r = ImageComparer.Compare(Image(name, "ref.png"), Image(name, "cand.png"), CompareOptions.Defaults);
        Assert.Equal(expected["verdict"]!.GetValue<string>(), r.Verdict);
        var got = new[] { r.Percent, r.Region, r.Mean };
        for (var i = 0; i < Measures.Length; i++)
        {
            Assert.Equal(Number(expected[Measures[i]]!), got[i].Value);
        }
        Assert.Equal(Failing(expected), Measures.Where((_, i) => !got[i].Passed).Order(StringComparer.Ordinal));
    }

    [Theory(DisplayName = "shared-images: the command gives the shared values, verdict and exit code")]
    [MemberData(nameof(Names))]
    public void TheCommandGivesTheSharedValues(string name)
    {
        var expected = Cases[name]!;
        Copy(name, "ref.png", "refs/m1/a.png");
        Copy(name, "cand.png", "captures/a.png");
        using var o = new StringWriter(CultureInfo.InvariantCulture);
        using var e = new StringWriter(CultureInfo.InvariantCulture);
        var code = Cli.Run(["compare", "--root", _dir.Root, "--machine", "m1", "--capture", "captures/a.png"], o, e, Clock.Fixed);
        Assert.Equal(expected["exit_code"]!.GetValue<int>(), code);
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(_dir.Root, "out", "a", "capture-diff.json")))!;
        Assert.Empty(SchemaValidator.Validate(Schemas.CaptureDiff, record));
        Assert.Equal(expected["verdict"]!.GetValue<string>(), record["verdict"]!.GetValue<string>());
        foreach (var m in Measures)
        {
            Assert.Equal(Number(expected[m]!), Number(record["measures"]![m]!["value"]!));
        }
        Assert.DoesNotContain(".", record["measures"]!["largest_region_px"]!.ToJsonString(), StringComparison.Ordinal);
    }

    private static IEnumerable<string> Failing(JsonNode expected) => expected["failing"]!.AsArray().Select(x => x!.GetValue<string>());

    private static decimal Number(JsonNode node) => decimal.Parse(node.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);

    private static PngImage Image(string name, string file) => PngCodec.Decode(File.ReadAllBytes(Path.Combine(Folder, name, file)));

    private void Copy(string name, string file, string target)
    {
        var path = Path.Combine(_dir.Root, target);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(Path.Combine(Folder, name, file), path);
    }
}
