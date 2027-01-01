using System.Globalization;
using System.Text.Json.Nodes;
using Xunit;

namespace Trysac.UnityCaptureCompare.Tests;

public sealed class CliTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string R => _dir.Root;

    private void Put(string rel, PngImage img, bool alpha = false)
    {
        var full = Path.Combine(R, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, alpha ? PngCodec.EncodeRgba(img) : PngCodec.EncodeRgb(img));
    }

    private static (int Code, string Out, string Err) Exec(params string[] args)
    {
        using var o = new StringWriter(CultureInfo.InvariantCulture);
        using var e = new StringWriter(CultureInfo.InvariantCulture);
        var code = Cli.Run(args, o, e, Clock.Fixed);
        return (code, o.ToString(), e.ToString());
    }

    private (int Code, string Out, string Err) Compare(string capture, string machine, params string[] extra)
    {
        var all = new List<string> { "compare", "--root", R, "--machine", machine, "--capture", capture };
        all.AddRange(extra);
        return Exec(all.ToArray());
    }

    private (int Code, string Out, string Err) Approve(string capture, bool apply)
    {
        var all = new List<string> { "approve", "--root", R, "--machine", "m1", "--capture", capture, "--by", "alice" };
        if (apply)
        {
            all.Add("--apply");
        }
        return Exec(all.ToArray());
    }

    private JsonNode Json(string rel) => JsonNode.Parse(File.ReadAllText(Path.Combine(R, rel)))!;

    private void Reference(string name, PngImage img)
    {
        Put("captures/" + name, img);
        Assert.Equal(0, Approve("captures/" + name, true).Code);
    }

    [Fact]
    public void ApproveDryRunChangesNothingAndApplyWritesReferenceAndSideFile()
    {
        Put("captures/a.png", Images.Solid(20, 20, 100));
        var dry = Approve("captures/a.png", false);
        Assert.Equal(0, dry.Code);
        Assert.Contains("dry run", dry.Out, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(R, "refs")));
        Assert.Equal(0, Approve("captures/a.png", true).Code);
        Assert.Equal(File.ReadAllBytes(Path.Combine(R, "captures/a.png")), File.ReadAllBytes(Path.Combine(R, "refs/m1/a.png")));
        var side = Json("refs/m1/a.approval.json");
        Assert.Equal("alice", side["approved_by"]!.GetValue<string>());
        Assert.Equal("2025-01-02T03:04:05Z", side["approved_at"]!.GetValue<string>());
    }

    [Fact]
    public void CompareAfterApprovalPassesAndWritesValidRecords()
    {
        Reference("a.png", Images.Solid(20, 20, 100));
        var r = Compare("captures/a.png", "m1");
        Assert.Equal(0, r.Code);
        Assert.DoesNotContain(R, r.Out, StringComparison.Ordinal);
        Assert.Empty(SchemaValidator.Validate(Schemas.CaptureDiff, Json("out/a/capture-diff.json")));
        Assert.Equal("pass", Json("out/a/capture-diff.json")["verdict"]!.GetValue<string>());
        var report = Json("out/tool-report.json");
        Assert.Empty(SchemaValidator.Validate(Schemas.ToolReport, report));
        Assert.DoesNotContain(R, File.ReadAllText(Path.Combine(R, "out/tool-report.json")), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(R, "out/a/diff.png")));
    }

    [Fact]
    public void NoReferenceIsNotMeasuredWithExit3AndCreatesNoReference()
    {
        Put("captures/a.png", Images.Solid(20, 20, 100));
        var r = Compare("captures/a.png", "m2");
        Assert.Equal(3, r.Code);
        Assert.Equal("not_measured", Json("out/tool-report.json")["verdict"]!.GetValue<string>());
        Assert.False(Directory.Exists(Path.Combine(R, "refs")));
    }

    [Fact]
    public void ALightLoweredByFivePercentExitsWith1()
    {
        Reference("a.png", Images.Solid(100, 100, 200));
        Put("captures/a.png", Images.Solid(100, 100, 190));
        Assert.Equal(1, Compare("captures/a.png", "m1").Code);
        var report = Json("out/tool-report.json");
        Assert.Equal("fail", report["verdict"]!.GetValue<string>());
        Assert.Contains(report["findings"]!.AsArray(), f => f!["severity"]!.GetValue<string>() == "error");
    }

    [Fact]
    public void ARemovedSmallObjectFails()
    {
        var scene = Images.Solid(100, 100, 200);
        Reference("a.png", scene);
        Put("captures/a.png", Images.Shift(scene, -100, (x, y) => x < 10 && y < 10));
        Assert.Equal(1, Compare("captures/a.png", "m1").Code);
    }

    [Fact]
    public void SizeMismatchFailsAndDeletesOldOutputsButNeverInputs()
    {
        Reference("a.png", Images.Solid(20, 20, 100));
        Assert.Equal(0, Compare("captures/a.png", "m1").Code);
        Assert.True(File.Exists(Path.Combine(R, "out/a/diff.png")));
        Put("refs/m1/a.png", Images.Solid(30, 20, 100));
        var r = Compare("captures/a.png", "m1");
        Assert.Equal(1, r.Code);
        Assert.False(File.Exists(Path.Combine(R, "out/a/diff.png")));
        Assert.False(File.Exists(Path.Combine(R, "out/a/capture-diff.json")));
        Assert.True(File.Exists(Path.Combine(R, "captures/a.png")));
        Assert.True(File.Exists(Path.Combine(R, "refs/m1/a.png")));
        Assert.Contains(Json("out/tool-report.json")["findings"]!.AsArray(), f => f!["rule"]!.GetValue<string>() == "size-mismatch");
    }

    [Fact]
    public void NonOpaqueAlphaSetsAlphaIgnoredAndWarns()
    {
        var img = Images.Solid(20, 20, 100);
        Put("refs/m1/a.png", img);
        Put("captures/a.png", Images.WithAlpha(img, 128), true);
        Assert.Equal(0, Compare("captures/a.png", "m1").Code);
        Assert.True(Json("out/a/capture-diff.json")["alpha_ignored"]!.GetValue<bool>());
        Assert.Contains(Json("out/tool-report.json")["findings"]!.AsArray(), f => f!["severity"]!.GetValue<string>() == "warning");
    }

    [Fact]
    public void ExcludedZonesAreListedWithTheirReason()
    {
        var scene = Images.Solid(100, 100, 100);
        Put("refs/m1/a.png", scene);
        Put("captures/a.png", Images.Shift(scene, 100, (x, y) => x < 10 && y < 10));
        Assert.Equal(1, Compare("captures/a.png", "m1").Code);
        Assert.Equal(0, Compare("captures/a.png", "m1", "--zone", "0,0,10,10,logo, animated").Code);
        var zone = Json("out/a/capture-diff.json")["excluded_zones"]![0]!;
        Assert.Equal("logo, animated", zone["reason"]!.GetValue<string>());
        Assert.Equal(0, zone["x"]!.GetValue<int>());
    }

    [Fact]
    public void AFailureIsNeverHiddenByAMissingReference()
    {
        var scene = Images.Solid(50, 50, 100);
        Reference("a.png", scene);
        Reference("b.png", scene);
        Put("captures/b.png", Images.Solid(50, 50, 10));
        var r = Compare("captures", "m1");
        Assert.Equal(1, r.Code);
        Assert.Contains("captures/b.png: fail", r.Out, StringComparison.Ordinal);
        Put("captures/c.png", scene);
        Assert.Equal(1, Compare("captures", "m1").Code);
        Assert.Equal("fail", Json("out/tool-report.json")["verdict"]!.GetValue<string>());
        Put("captures/b.png", scene);
        Assert.Equal(3, Compare("captures", "m1").Code);
    }

    [Fact]
    public void EmptyInputIsNotMeasured()
    {
        Directory.CreateDirectory(Path.Combine(R, "empty"));
        Assert.Equal(3, Compare("empty", "m1").Code);
        Assert.Equal(3, Exec("sheet", "--root", R, "--machine", "m1", "--capture", "empty").Code);
    }

    [Fact]
    public void LimitsFilesControlTheVerdict()
    {
        Put("refs/m1/a.png", Images.Solid(20, 20, 100));
        Put("captures/a.png", Images.Solid(20, 20, 101));
        Assert.Equal(1, Compare("captures/a.png", "m1").Code);
        File.WriteAllText(Path.Combine(R, "limits.json"), """{"tolerance":8,"percent_over_tolerance":0.1,"largest_region_px":64,"mean_difference":2}""");
        Assert.Equal(0, Compare("captures/a.png", "m1", "--limits", "limits.json").Code);
        File.WriteAllText(Path.Combine(R, "partial.json"), """{"tolerance":8,"percent_over_tolerance":0.1,"largest_region_px":64}""");
        Assert.Equal(1, Compare("captures/a.png", "m1", "--limits", "partial.json").Code);
        Assert.Contains(Json("out/tool-report.json")["findings"]!.AsArray(), f => f!["rule"]!.GetValue<string>() == "no-limit");
        File.WriteAllText(Path.Combine(R, "bad.json"), "[");
        Assert.Equal(2, Compare("captures/a.png", "m1", "--limits", "bad.json").Code);
        Assert.Equal(2, Compare("captures/a.png", "m1", "--limits", "missing.json").Code);
    }

    [Fact]
    public void UsageAndConfigurationErrorsExitWith2()
    {
        Assert.Equal(2, Exec().Code);
        Assert.Equal(2, Exec("bogus").Code);
        Assert.Equal(2, Exec("compare", "--root", R, "--capture", "x.png").Code);
        Assert.Equal(2, Compare("/abs/x.png", "m1").Code);
        Assert.Equal(2, Compare("../x.png", "m1").Code);
        Assert.Equal(2, Compare("x.png", "..").Code);
        Assert.Equal(2, Compare("x.png", "m1").Code);
        Assert.Equal(2, Compare("x.png", "m1", "--zone", "1,2").Code);
        Assert.Equal(2, Compare("x.png", "m1", "--nope", "1").Code);
        Assert.Equal(2, Exec("compare", "--root").Code);
        Assert.Equal(2, Exec("compare", "stray").Code);
        Assert.Equal(2, Approve("missing.png", true).Code);
        var blank = Exec("approve", "--root", R, "--machine", "m1", "--capture", "x.png", "--by", " ");
        Assert.Equal(2, blank.Code);
        Assert.Contains("usage", blank.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidPngsExitWith2AndApproveRefusesThem()
    {
        Put("refs/m1/a.png", Images.Solid(4, 4, 1));
        Directory.CreateDirectory(Path.Combine(R, "captures"));
        File.WriteAllText(Path.Combine(R, "captures/a.png"), "not a png");
        Assert.Equal(2, Compare("captures/a.png", "m1").Code);
        Assert.Equal(2, Approve("captures/a.png", true).Code);
        Assert.Equal(2, Compare("captures/a.png", "m1", "--out", "..").Code);
    }

    [Fact]
    public void SheetWritesOneLocalHtmlWithoutHttpOrApproval()
    {
        var scene = Images.Solid(40, 40, 100);
        Put("refs/m1/a.png", scene);
        Put("captures/a.png", Images.Shift(scene, 100, (x, y) => x < 10 && y < 10));
        Put("refs/m1/b.png", scene);
        Put("captures/b.png", Images.Solid(41, 40, 100));
        Put("captures/c.png", scene);
        var before = File.ReadAllBytes(Path.Combine(R, "refs/m1/a.png"));
        var r = Exec("sheet", "--root", R, "--machine", "m1", "--capture", "captures", "--out", "sheet");
        Assert.Equal(0, r.Code);
        var html = File.ReadAllText(Path.Combine(R, "sheet/sheet.html"));
        Assert.DoesNotContain("http", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("before", html, StringComparison.Ordinal);
        Assert.Contains("after", html, StringComparison.Ordinal);
        Assert.Contains("difference", html, StringComparison.Ordinal);
        Assert.Contains("no reference for this machine", html, StringComparison.Ordinal);
        Assert.Contains("image sizes differ", html, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(R, "sheet/a/before.png")));
        Assert.True(File.Exists(Path.Combine(R, "sheet/a/after.png")));
        Assert.True(File.Exists(Path.Combine(R, "sheet/a/diff.png")));
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(R, "refs/m1/a.png")));
        Assert.False(File.Exists(Path.Combine(R, "refs/m1/c.png")));
    }

    [Fact]
    public void PathsAreNormalizedAndStayInsideTheRoot()
    {
        Assert.Equal(".", Cli.Rel("./"));
        Assert.Equal("a/b", Cli.Rel("a\\b/./"));
        Assert.Throws<CaptureException>(() => Cli.Rel("a/../b"));
        Assert.Throws<CaptureException>(() => Cli.Rel(""));
        Assert.Throws<CaptureException>(() => Cli.Rel("C:x"));
    }

    [Fact]
    public void RunChecksItsArguments()
    {
        Assert.Throws<ArgumentNullException>(() => Cli.Run(null!, TextWriter.Null, TextWriter.Null, Clock.Fixed));
        Assert.Throws<ArgumentNullException>(() => Cli.Run([], null!, TextWriter.Null, Clock.Fixed));
    }
}
