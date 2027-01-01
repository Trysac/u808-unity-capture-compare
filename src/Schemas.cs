namespace Trysac.UnityCaptureCompare;

/// <summary>The C4 and C5 contract schemas. The maintainer replaces them with the originals and records their SHA-256.</summary>
public static class Schemas
{
    private const string Sha = """{"type":"string","pattern":"^[0-9a-f]{64}$"}""";
    private const string Pair = """{"type":"object","additionalProperties":false,"required":["value","limit"],"properties":{"value":{"type":["number","null"]},"limit":{"type":["number","null"]}}}""";
    private const string Region = """{"type":"object","additionalProperties":false,"required":["value","limit","neighbours"],"properties":{"value":{"type":["number","null"]},"limit":{"type":["number","null"]},"neighbours":{"const":8}}}""";
    private const string Any = """{"type":["number","string","boolean","null"]}""";

    /// <summary>Gets the schema c4-capture.v1.</summary>
    public static string Capture { get; } = """{"title":"c4-capture.v1","type":"object","additionalProperties":false,"required":["captured_at","scene","camera","position","resolution","state","seed","version","profile"],"properties":{"captured_at":{"type":"string","format":"date-time"},"scene":{"type":"string","minLength":1},"camera":{"type":"string","minLength":1},"position":{"type":"array","minItems":3,"maxItems":3,"items":{"type":"number"}},"resolution":{"type":"object","additionalProperties":false,"required":["width","height"],"properties":{"width":{"type":"integer","minimum":1},"height":{"type":"integer","minimum":1}}},"state":{"type":"string"},"seed":{"type":["integer","string"]},"version":{"type":"string"},"profile":{"type":"string"},"sha256":@S}}""".Replace("@S", Sha, StringComparison.Ordinal);

    /// <summary>Gets the schema c4-capture-diff.v1.</summary>
    public static string CaptureDiff { get; } = """{"title":"c4-capture-diff.v1","type":"object","additionalProperties":false,"required":["reference","candidate","tolerance","measures","excluded_zones","verdict"],"properties":{"reference":@S,"candidate":@S,"tolerance":{"type":"integer","minimum":0,"maximum":255},"measures":{"type":"object","additionalProperties":false,"required":["percent_over_tolerance","largest_region_px","mean_difference"],"properties":{"percent_over_tolerance":@P,"largest_region_px":@R,"mean_difference":@P}},"excluded_zones":{"type":"array","items":{"type":"object","additionalProperties":false,"required":["x","y","width","height","reason"],"properties":{"x":{"type":"integer","minimum":0},"y":{"type":"integer","minimum":0},"width":{"type":"integer","minimum":1},"height":{"type":"integer","minimum":1},"reason":{"type":"string","minLength":1}}}},"verdict":{"enum":["pass","fail","advisory","not_measured"]},"alpha_ignored":{"type":"boolean"},"alpha_opaque":{"type":"boolean"}}}"""
        .Replace("@S", Sha, StringComparison.Ordinal)
        .Replace("@P", Pair, StringComparison.Ordinal)
        .Replace("@R", Region, StringComparison.Ordinal);

    /// <summary>Gets the schema c5-tool-report.v1.</summary>
    public static string ToolReport { get; } = """{"title":"c5-tool-report.v1","type":"object","additionalProperties":false,"required":["tool","tool_version","date","inputs","config_sha256","verdict","findings","summary"],"properties":{"tool":{"type":"string","minLength":1},"tool_version":{"type":"string","minLength":1},"date":{"type":"string","format":"date-time"},"inputs":{"type":"array","items":{"type":"object","additionalProperties":false,"required":["path","sha256"],"properties":{"path":{"type":"string","minLength":1},"sha256":@S}}},"config_sha256":@S,"verdict":{"enum":["pass","fail","advisory","not_measured"]},"findings":{"type":"array","items":{"type":"object","additionalProperties":false,"required":["rule","severity","subject","value","limit","message"],"properties":{"rule":{"type":"string","minLength":1},"severity":{"enum":["info","warning","error"]},"subject":{"type":"string"},"value":@V,"limit":@V,"message":{"type":"string"}}}},"summary":{"type":"string","maxLength":200}}}"""
        .Replace("@S", Sha, StringComparison.Ordinal)
        .Replace("@V", Any, StringComparison.Ordinal);
}
