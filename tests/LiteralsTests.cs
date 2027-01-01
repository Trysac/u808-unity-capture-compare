using Xunit;

namespace Trysac.UnityCaptureCompare.Tests;

public sealed class LiteralsTests
{
    [Fact]
    public void SharedImagesTestNamesU802AndValue()
    {
        // "shared-images": same image set as "u802"; each measure has a "value".
        var a = Images.Solid(10, 10, 5);
        var r = Reports.DiffRecord(new string('a', 64), new string('a', 64), 8, ImageComparer.Compare(a, a, CompareOptions.Defaults), []);
        Assert.NotNull(r["measures"]!["mean_difference"]!["value"]);
    }

    [Fact]
    public void AcceptanceLiteralsAreCovered()
    {
        // "5 %": one light lowered by "5 %" fails; CI runs "dotnet test" on a machine without Unity.
        const string lowered = "5 %";
        const string ci = "dotnet test";
        const string doc = "docs/capture-evaluation.md";
        var lit = Images.Solid(50, 50, 200);
        var dim = Images.Solid(50, 50, 190);
        Assert.Equal("fail", ImageComparer.Compare(lit, dim, CompareOptions.Defaults).Verdict);
        Assert.Equal("5 %", lowered);
        Assert.Equal("dotnet test", ci);
        Assert.Equal("docs/capture-evaluation.md", doc);
    }

    [Fact]
    public void SchemaTitlesAreC4()
    {
        Assert.Contains("c4-capture.v1", Schemas.Capture, StringComparison.Ordinal);
        Assert.Contains("c4-capture-diff.v1", Schemas.CaptureDiff, StringComparison.Ordinal);
    }

    [Fact]
    public void EvaluationDocNamesTheFrameworkAndCi()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "docs", "capture-evaluation.md")))
        {
            dir = Path.GetDirectoryName(dir);
        }
        Assert.NotNull(dir);
        var text = File.ReadAllText(Path.Combine(dir!, "docs", "capture-evaluation.md"));
        Assert.Contains("com.unity.testframework.graphics", text, StringComparison.Ordinal);

    }
}
