using Xunit;

namespace Trysac.UnityCaptureCompare.Tests;

public sealed class ImageComparerTests
{
    public static TheoryData<string, int, int, int, decimal, decimal, decimal, bool, bool, bool> Cases => new()
    {
        { "equal", 32, 32, 0, 0m, 0m, 0m, true, true, true },
        { "global_light", 32, 32, 13, 100m, 1024m, 13m, false, false, false },
        { "only_percent", 100, 100, 100, 0.11m, 1m, 0.11m, false, true, true },
        { "only_region", 400, 200, 100, 0.0813m, 65m, 0.0813m, true, false, true },
        { "only_mean", 100, 100, 1, 0m, 0m, 1m, true, true, false },
        { "eq_percent", 100, 100, 100, 0.1m, 1m, 0.1m, true, true, true },
        { "eq_region", 400, 200, 100, 0.08m, 64m, 0.08m, true, true, true },
        { "eq_mean", 100, 100, 1, 0m, 0m, 0.5m, true, true, true },
    };

    private static bool Pick(string name, int x, int y) => name switch
    {
        "equal" => false,
        "global_light" => true,
        "only_percent" => y == 0 && x % 3 == 0 && x <= 30,
        "only_region" => x < 13 && y < 5,
        "only_mean" => true,
        "eq_percent" => y == 0 && x % 3 == 0 && x <= 27,
        "eq_region" => x < 8 && y < 8,
        _ => x % 2 == 0,
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void SharedImagesMatchExpectedValues(string name, int w, int h, int delta, decimal pct, decimal region, decimal mean, bool okP, bool okR, bool okM)
    {
        var reference = Images.Reference(w, h);
        var capture = Images.Shift(reference, delta, (x, y) => Pick(name, x, y));
        var r = ImageComparer.Compare(PngCodec.Decode(PngCodec.EncodeRgb(reference)), PngCodec.Decode(PngCodec.EncodeRgb(capture)), CompareOptions.Defaults);
        Assert.Equal<decimal?>(pct, r.Percent.Value);
        Assert.Equal<decimal?>(region, r.Region.Value);
        Assert.Equal<decimal?>(mean, r.Mean.Value);
        Assert.Equal(okP, r.Percent.Passed);
        Assert.Equal(okR, r.Region.Passed);
        Assert.Equal(okM, r.Mean.Passed);
        Assert.Equal(okP && okR && okM ? "pass" : "fail", r.Verdict);
        Assert.False(r.AlphaIgnored);
    }

    [Fact]
    public void TenIdenticalCapturesPairwisePass()
    {
        var bytes = PngCodec.EncodeRgb(Images.Reference(24, 24));
        var shots = Enumerable.Range(0, 10).Select(_ => PngCodec.Decode(bytes)).ToList();
        for (var i = 0; i < 10; i++)
        {
            for (var j = i + 1; j < 10; j++)
            {
                Assert.Equal("pass", ImageComparer.Compare(shots[i], shots[j], CompareOptions.Defaults).Verdict);
            }
        }
    }

    [Fact]
    public void ALightLoweredByFivePercentFails()
    {
        var lit = Images.Solid(50, 50, 200);
        var dimmer = Images.Solid(50, 50, (int)(200 * 0.95));
        Assert.Equal("fail", ImageComparer.Compare(lit, dimmer, CompareOptions.Defaults).Verdict);
    }

    [Fact]
    public void DifferentSizesFailWithNullMeasures()
    {
        var r = ImageComparer.Compare(Images.Solid(4, 4, 0), Images.Solid(5, 4, 0), CompareOptions.Defaults);
        Assert.True(r.SizeMismatch);
        Assert.Equal("fail", r.Verdict);
        Assert.Null(r.Percent.Value);
        Assert.Null(r.Diff);
        Assert.Contains("4x4 vs 5x4", r.SizeMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void NonOpaqueAlphaIsIgnoredAndFlagged()
    {
        var a = Images.Solid(6, 6, 10);
        var r = ImageComparer.Compare(a, Images.WithAlpha(a, 128), CompareOptions.Defaults);
        Assert.True(r.AlphaIgnored);
        Assert.Equal("pass", r.Verdict);
        var warning = Reports.Findings(r, "c.png").Single(f => f["rule"]!.GetValue<string>() == "alpha-ignored");
        Assert.Equal("warning", warning["severity"]!.GetValue<string>());
    }

    [Fact]
    public void ExcludedZonesDoNotCount()
    {
        var reference = Images.Solid(100, 100, 100);
        var capture = Images.Shift(reference, 100, (x, y) => x < 10 && y < 10);
        Assert.Equal("fail", ImageComparer.Compare(reference, capture, CompareOptions.Defaults).Verdict);
        var zone = new Zone(0, 0, 10, 10, "logo");
        var r = ImageComparer.Compare(reference, capture, CompareOptions.Defaults with { Zones = [zone] });
        Assert.Equal("pass", r.Verdict);
        Assert.Equal<decimal?>(0m, r.Percent.Value);
        var clipped = ImageComparer.Compare(reference, capture, CompareOptions.Defaults with { Zones = [new Zone(5, 5, 500, 500, "all")] });
        Assert.True(clipped.Measured);
    }

    [Fact]
    public void InvalidZonesAndToleranceAreRejected()
    {
        var a = Images.Solid(4, 4, 1);
        Assert.Throws<CaptureException>(() => ImageComparer.Compare(a, a, CompareOptions.Defaults with { Zones = [new Zone(0, 0, 1, 1, " ")] }));
        Assert.Throws<CaptureException>(() => ImageComparer.Compare(a, a, CompareOptions.Defaults with { Zones = [new Zone(0, 0, 0, 1, "r")] }));
        Assert.Throws<CaptureException>(() => ImageComparer.Compare(a, a, CompareOptions.Defaults with { Tolerance = 256 }));
        Assert.Throws<ArgumentNullException>(() => ImageComparer.Compare(null!, a, CompareOptions.Defaults));
    }

    [Fact]
    public void EverythingExcludedIsNotMeasured()
    {
        var a = Images.Solid(4, 4, 1);
        var r = ImageComparer.Compare(a, a, CompareOptions.Defaults with { Zones = [new Zone(0, 0, 4, 4, "all")] });
        Assert.Equal("not_measured", r.Verdict);
        Assert.Equal("nothing-measured", Reports.Findings(r, "c.png")[0]["rule"]!.GetValue<string>());
    }

    [Fact]
    public void AMissingLimitIsNoLimitAndFails()
    {
        var a = Images.Solid(4, 4, 1);
        var r = ImageComparer.Compare(a, a, CompareOptions.Defaults with { MeanLimit = null });
        Assert.Equal("fail", r.Verdict);
        Assert.Contains(Reports.Findings(r, "c.png"), f => f["rule"]!.GetValue<string>() == "no-limit");
    }

    [Fact]
    public void DiffImageMarksPixelsOverToleranceInRed()
    {
        var reference = Images.Solid(3, 1, 100);
        var capture = Images.Shift(reference, 50, (x, _) => x == 0);
        var r = ImageComparer.Compare(reference, capture, CompareOptions.Defaults);
        Assert.Equal(255, r.Diff!.Pixels[0]);
        Assert.Equal(0, r.Diff.Pixels[1]);
    }

    [Fact]
    public void DiagonalNeighboursFormOneRegion()
    {
        var reference = Images.Solid(4, 4, 0);
        var capture = Images.Shift(reference, 100, (x, y) => x == y);
        var r = ImageComparer.Compare(reference, capture, CompareOptions.Defaults);
        Assert.Equal<decimal?>(4m, r.Region.Value);
    }
}
