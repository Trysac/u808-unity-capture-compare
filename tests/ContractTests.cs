using System.Text.Json.Nodes;
using Xunit;

namespace Trysac.UnityCaptureCompare.Tests;

public sealed class ContractTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static JsonObject ValidCapture() => JsonNode.Parse("""{"captured_at":"2025-01-02T03:04:05Z","scene":"s","camera":"c","position":[1,2,3.5],"resolution":{"width":16,"height":8},"state":"idle","seed":"abc","version":"1","profile":"High"}""")!.AsObject();

    [Fact]
    public void CaptureSchemaAcceptsAValidRecordAndRejectsNeighbours()
    {
        Assert.Empty(SchemaValidator.Validate(Schemas.Capture, ValidCapture()));
        var withSha = ValidCapture();
        withSha["sha256"] = Sha;
        withSha["seed"] = 42;
        Assert.Empty(SchemaValidator.Validate(Schemas.Capture, withSha));
        var extra = ValidCapture();
        extra["approver"] = "x";
        Assert.NotEmpty(SchemaValidator.Validate(Schemas.Capture, extra));
        var missing = ValidCapture();
        missing.Remove("profile");
        Assert.NotEmpty(SchemaValidator.Validate(Schemas.Capture, missing));
        var badSeed = ValidCapture();
        badSeed["seed"] = true;
        Assert.NotEmpty(SchemaValidator.Validate(Schemas.Capture, badSeed));
        var badPosition = ValidCapture();
        badPosition["position"] = new JsonArray(1, 2);
        Assert.NotEmpty(SchemaValidator.Validate(Schemas.Capture, badPosition));
        var badDate = ValidCapture();
        badDate["captured_at"] = "yesterday";
        Assert.NotEmpty(SchemaValidator.Validate(Schemas.Capture, badDate));
        var badRes = ValidCapture();
        badRes["resolution"] = new JsonObject { ["width"] = 0, ["height"] = 1 };
        Assert.NotEmpty(SchemaValidator.Validate(Schemas.Capture, badRes));
        var badSha = ValidCapture();
        badSha["sha256"] = "XYZ";
        Assert.NotEmpty(SchemaValidator.Validate(Schemas.Capture, badSha));
        Assert.Throws<CaptureException>(() => SchemaValidator.Require(Schemas.Capture, badSha));
    }

    [Fact]
    public void DiffRecordsValidateAgainstTheDiffSchema()
    {
        var a = Images.Solid(10, 10, 5);
        var r = ImageComparer.Compare(a, Images.WithAlpha(a, 10), CompareOptions.Defaults with { Zones = [new Zone(0, 0, 2, 2, "logo")] });
        var record = Reports.DiffRecord(Sha, Sha, 8, r, [new Zone(0, 0, 2, 2, "logo")]);
        Assert.Empty(SchemaValidator.Validate(Schemas.CaptureDiff, record));
        Assert.True(record["alpha_ignored"]!.GetValue<bool>());
        Assert.Equal("pass", record["verdict"]!.GetValue<string>());
        Assert.Equal(8, record["measures"]!["largest_region_px"]!["neighbours"]!.GetValue<int>());
        record["extra"] = 1;
        Assert.NotEmpty(SchemaValidator.Validate(Schemas.CaptureDiff, record));
    }

    [Fact]
    public void ToolReportsValidateAndRejectLongSummaries()
    {
        var report = Reports.ToolReport(Clock.Now, [], Sha, "pass", [], "ok");
        Assert.Equal("2025-01-02T03:04:05Z", report["date"]!.GetValue<string>());
        Assert.Empty(SchemaValidator.Validate(Schemas.ToolReport, report));
        Assert.Throws<CaptureException>(() => Reports.ToolReport(Clock.Now, [], Sha, "pass", [], new string('x', 201)));
        Assert.Throws<CaptureException>(() => Reports.ToolReport(Clock.Now, [], "short", "pass", [], "ok"));
        var finding = Reports.Finding("r", "info", "s", "text", 1, new string('m', 300));
        Assert.Equal(200, finding["message"]!.GetValue<string>().Length);
    }

    [Fact]
    public void ValidatorSupportsTheSubsetKeywords()
    {
        const string schema = """{"type":"object","properties":{"a":{"type":"array","maxItems":1,"items":{"type":"integer","maximum":3}},"b":{"type":"string","minLength":2,"maxLength":3},"c":{"enum":["x"]},"d":{"const":8}}}""";
        Assert.Empty(SchemaValidator.Validate(schema, JsonNode.Parse("""{"a":[3],"b":"ab","c":"x","d":8}""")));
        Assert.NotEmpty(SchemaValidator.Validate(schema, JsonNode.Parse("""{"a":[1,2]}""")));
        Assert.NotEmpty(SchemaValidator.Validate(schema, JsonNode.Parse("""{"a":[4]}""")));
        Assert.NotEmpty(SchemaValidator.Validate(schema, JsonNode.Parse("""{"a":[1.5]}""")));
        Assert.NotEmpty(SchemaValidator.Validate(schema, JsonNode.Parse("""{"b":"a"}""")));
        Assert.NotEmpty(SchemaValidator.Validate(schema, JsonNode.Parse("""{"b":"abcd"}""")));
        Assert.NotEmpty(SchemaValidator.Validate(schema, JsonNode.Parse("""{"c":"y"}""")));
        Assert.NotEmpty(SchemaValidator.Validate(schema, JsonNode.Parse("""{"d":9}""")));
        Assert.NotEmpty(SchemaValidator.Validate(schema, null));
        Assert.NotEmpty(SchemaValidator.Validate(schema, JsonNode.Parse("""{"a":[1e400]}""")));
    }

    [Fact]
    public void ValidatorStopsAtTheDepthLimit()
    {
        const string deep = """{"type":"object","properties":{"n":{"type":"object"}}}""";
        var schema = """{"type":"array","items":@""".Replace("@", deep, StringComparison.Ordinal) + "}";
        Assert.Empty(SchemaValidator.Validate(schema, JsonNode.Parse("[]")));
        var recursive = """{"type":"array","items":{"type":"array"}}""";
        Assert.Empty(SchemaValidator.Validate(recursive, JsonNode.Parse("[[1]]")));
        Assert.Throws<ArgumentNullException>(() => SchemaValidator.Validate(null!, null));
    }

    [Theory]
    [InlineData("""{"tolerance":8,"percent_over_tolerance":0.1,"largest_region_px":64,"mean_difference":0.5}""", true)]
    [InlineData("""{"comment":"x"}""", true)]
    [InlineData("[]", false)]
    [InlineData("{", false)]
    [InlineData("""{"tolerance":300}""", false)]
    [InlineData("""{"tolerance":1.5}""", false)]
    [InlineData("""{"mean_difference":-1}""", false)]
    [InlineData("""{"mean_difference":"1"}""", false)]
    [InlineData("""{"other":1}""", false)]
    public void LimitsFilesAreParsedStrictly(string json, bool valid)
    {
        if (valid)
        {
            Assert.NotNull(LimitsFile.Parse(json, []));
        }
        else
        {
            Assert.Equal("config", Assert.Throws<CaptureException>(() => LimitsFile.Parse(json, [])).Code);
        }
    }

    [Fact]
    public void AMissingLimitStaysNull()
    {
        var o = LimitsFile.Parse("""{"tolerance":3}""", []);
        Assert.Equal(3, o.Tolerance);
        Assert.Null(o.PercentLimit);
        Assert.Null(o.MeanLimit);
        Assert.Equal(CompareOptions.Defaults.PercentLimit, LimitsFile.Parse(LimitsFile.ExampleJson, []).PercentLimit);
    }

    [Fact]
    public void ExceptionKeepsCodeAndTruncatesMessages()
    {
        Assert.Equal("capture_error", new CaptureException().Code);
        Assert.Equal("capture_error", new CaptureException("m").Code);
        var cause = new InvalidOperationException("c");
        var e = new CaptureException(new string('x', 500), cause);
        Assert.Same(cause, e.InnerException);
        Assert.Equal(200, e.Message.Length);
        Assert.Equal("k", new CaptureException("k", "m").Code);
    }
}
