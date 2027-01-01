using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Trysac.UnityCaptureCompare;

/// <summary>Builds the C4 diff record and the C5 tool report.</summary>
public static class Reports
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Serializes a JSON node with indentation.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The text.</returns>
    public static string Serialize(JsonNode node)
    {
        Guard.NotNull(node, nameof(node));
        return node.ToJsonString(Indented);
    }

    /// <summary>Computes the lower-case hexadecimal SHA-256.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>64 hexadecimal characters.</returns>
    public static string Sha256Hex(byte[] data)
    {
        Guard.NotNull(data, nameof(data));
#if NET
        return Convert.ToHexStringLower(SHA256.HashData(data));
#else
        using var sha = SHA256.Create();
        return string.Concat(sha.ComputeHash(data).Select(x => x.ToString("x2", CultureInfo.InvariantCulture)));
#endif
    }

    /// <summary>Formats a UTC date-time as yyyy-MM-ddTHH:mm:ssZ.</summary>
    /// <param name="time">The time.</param>
    /// <returns>The text.</returns>
    public static string Stamp(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Formats a measure value for messages; null prints as null.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public static string Fmt(decimal? value) => value is null ? "null" : Trim(value.Value).ToString(CultureInfo.InvariantCulture);

    /// <summary>Builds and validates a capture-diff.v1 record.</summary>
    /// <param name="referenceSha">SHA-256 of the reference.</param>
    /// <param name="candidateSha">SHA-256 of the candidate.</param>
    /// <param name="tolerance">The tolerance used.</param>
    /// <param name="result">A measured result.</param>
    /// <param name="zones">The excluded zones.</param>
    /// <returns>The record.</returns>
    public static JsonObject DiffRecord(string referenceSha, string candidateSha, int tolerance, CompareResult result, IReadOnlyList<Zone> zones)
    {
        Guard.NotNull(result, nameof(result));
        Guard.NotNull(zones, nameof(zones));
        var zoneArray = new JsonArray();
        foreach (var z in zones)
        {
            zoneArray.Add(new JsonObject { ["x"] = z.X, ["y"] = z.Y, ["width"] = z.Width, ["height"] = z.Height, ["reason"] = z.Reason });
        }
        var record = new JsonObject
        {
            ["reference"] = referenceSha,
            ["candidate"] = candidateSha,
            ["tolerance"] = tolerance,
            ["measures"] = new JsonObject
            {
                ["percent_over_tolerance"] = new JsonObject { ["value"] = Num(result.Percent.Value), ["limit"] = Num(result.Percent.Limit) },
                ["largest_region_px"] = new JsonObject { ["value"] = Num(result.Region.Value), ["limit"] = Num(result.Region.Limit), ["neighbours"] = 8 },
                ["mean_difference"] = new JsonObject { ["value"] = Num(result.Mean.Value), ["limit"] = Num(result.Mean.Limit) },
            },
            ["excluded_zones"] = zoneArray,
            ["verdict"] = result.Verdict,
        };
        if (result.AlphaIgnored)
        {
            record["alpha_ignored"] = true;
            record["alpha_opaque"] = false;
        }
        SchemaValidator.Require(Schemas.CaptureDiff, record);
        return record;
    }

    /// <summary>Creates one finding of the tool report.</summary>
    /// <param name="rule">Rule name.</param>
    /// <param name="severity">info, warning or error.</param>
    /// <param name="subject">Relative path the finding is about.</param>
    /// <param name="value">Measured value or null.</param>
    /// <param name="limit">Limit or null.</param>
    /// <param name="message">Human message.</param>
    /// <returns>The finding.</returns>
    public static JsonObject Finding(string rule, string severity, string subject, JsonNode? value, JsonNode? limit, string message) =>
        new()
        {
            ["rule"] = rule,
            ["severity"] = severity,
            ["subject"] = subject,
            ["value"] = value,
            ["limit"] = limit,
            ["message"] = message.Length <= 200 ? message : message[..200],
        };

    /// <summary>Lists the findings of one comparison.</summary>
    /// <param name="result">The result.</param>
    /// <param name="subject">Relative path of the capture.</param>
    /// <returns>The findings.</returns>
    public static IReadOnlyList<JsonObject> Findings(CompareResult result, string subject)
    {
        Guard.NotNull(result, nameof(result));
        var list = new List<JsonObject>();
        if (result.SizeMismatch)
        {
            list.Add(Finding("size-mismatch", "error", subject, null, null, result.SizeMessage));
            return list;
        }
        if (!result.Measured)
        {
            list.Add(Finding("nothing-measured", "warning", subject, null, null, "every pixel is excluded"));
            return list;
        }
        list.Add(MeasureFinding("percent_over_tolerance", subject, result.Percent));
        list.Add(MeasureFinding("largest_region_px", subject, result.Region));
        list.Add(MeasureFinding("mean_difference", subject, result.Mean));
        if (result.AlphaIgnored)
        {
            list.Add(Finding("alpha-ignored", "warning", subject, true, null, "alpha is not opaque and was ignored"));
        }
        return list;
    }

    /// <summary>Builds and validates a tool-report.v1 report.</summary>
    /// <param name="now">The report time.</param>
    /// <param name="inputs">Inputs with relative path and SHA-256.</param>
    /// <param name="configSha">SHA-256 of the limits.</param>
    /// <param name="verdict">The verdict.</param>
    /// <param name="findings">The findings.</param>
    /// <param name="summary">One line, at most 200 characters.</param>
    /// <returns>The report.</returns>
    public static JsonObject ToolReport(DateTimeOffset now, JsonArray inputs, string configSha, string verdict, JsonArray findings, string summary)
    {
        var report = new JsonObject
        {
            ["tool"] = Cli.ToolName,
            ["tool_version"] = Cli.ToolVersion,
            ["date"] = Stamp(now),
            ["inputs"] = inputs,
            ["config_sha256"] = configSha,
            ["verdict"] = verdict,
            ["findings"] = findings,
            ["summary"] = summary,
        };
        SchemaValidator.Require(Schemas.ToolReport, report);
        return report;
    }

    internal static JsonNode? Num(decimal? value) => value is null ? null : JsonValue.Create(Trim(value.Value));

    private static decimal Trim(decimal value) => value / 1.0000000000000000000000000000m;

    private static JsonObject MeasureFinding(string rule, string subject, Measure m)
    {
        if (m.Limit is null)
        {
            return Finding("no-limit", "error", subject, Num(m.Value), null, "no limit configured for " + rule);
        }
        var text = rule + " " + Fmt(m.Value) + (m.Passed ? " within limit " : " exceeds limit ") + Fmt(m.Limit);
        return Finding(rule, m.Passed ? "info" : "error", subject, Num(m.Value), Num(m.Limit), text);
    }
}
