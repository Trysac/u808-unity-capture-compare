using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Trysac.UnityCaptureCompare;

/// <summary>The command line: compare, sheet and approve. Exit codes: 0 pass, 1 error findings, 2 usage or configuration, 3 not measured.</summary>
public static class Cli
{
    /// <summary>The tool name written in reports.</summary>
    public const string ToolName = "unity-capture-compare";

    /// <summary>The tool version written in reports.</summary>
    public const string ToolVersion = "0.1.0";

    private const string UsageText = "usage: unity-capture-compare <compare|sheet|approve> --root DIR --machine NAME --capture PATH [options]";
    private static readonly string[] CompareKeys = ["root", "machine", "capture", "out", "limits", "zone"];
    private static readonly string[] ApproveKeys = ["root", "machine", "capture", "by"];
    private static readonly string[] ApproveFlags = ["apply"];
    private static readonly string[] NoFlags = [];
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Runs a command.</summary>
    /// <param name="args">Command and options.</param>
    /// <param name="stdout">Readable summary output.</param>
    /// <param name="stderr">Error output.</param>
    /// <param name="clock">The clock.</param>
    /// <returns>The exit code.</returns>
    public static int Run(string[] args, TextWriter stdout, TextWriter stderr, Func<DateTimeOffset> clock)
    {
        Guard.NotNull(args, nameof(args));
        Guard.NotNull(stdout, nameof(stdout));
        Guard.NotNull(stderr, nameof(stderr));
        Guard.NotNull(clock, nameof(clock));
        try
        {
            if (args.Length == 0)
            {
                throw Usage(UsageText);
            }
            return args[0] switch
            {
                "compare" => RunCompare(args, stdout, clock),
                "sheet" => RunSheet(args, stdout),
                "approve" => RunApprove(args, stdout, clock),
                _ => throw Usage(UsageText),
            };
        }
        catch (CaptureException ex)
        {
            stderr.WriteLine($"error [{ex.Code}]: {ex.Message}");
            return 2;
        }
        catch (IOException)
        {
            stderr.WriteLine("error [io]: file system failure");
            return 2;
        }
        catch (UnauthorizedAccessException)
        {
            stderr.WriteLine("error [io]: file system access denied");
            return 2;
        }
    }

    /// <summary>Normalizes a path that must stay relative and inside the root.</summary>
    /// <param name="value">The path.</param>
    /// <returns>The path with forward slashes, or a dot for the root.</returns>
    public static string Rel(string value)
    {
        var v = value.Replace('\\', '/');
        if (v.Length == 0 || Path.IsPathRooted(v) || v.Contains(':'))
        {
            throw Usage("paths must be relative to --root");
        }
        var parts = new List<string>();
        foreach (var s in v.Split('/'))
        {
            if (s == "..")
            {
                throw Usage("paths must stay inside --root");
            }
            if (s.Length > 0 && s != ".")
            {
                parts.Add(s);
            }
        }
        return parts.Count == 0 ? "." : string.Join('/', parts);
    }

    private static CaptureException Usage(string message) => new("usage", message);

    private static string Machine(string value)
    {
        if (value.Length is < 1 or > 64 || value is "." or ".." || !value.All(c => Guard.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
        {
            throw Usage("machine must be 1-64 characters of letters, digits, dot, underscore or dash");
        }
        return value;
    }

    private static string Full(string root, string rel) => rel == "." ? root : Path.Combine(root, rel);

    private static byte[] ReadBytes(string path)
    {
        if (new FileInfo(path).Length > PngCodec.MaxFileBytes)
        {
            throw new CaptureException("limit_exceeded", "file too large");
        }
        return File.ReadAllBytes(path);
    }

    private static List<string> Gather(string root, string capRel)
    {
        var full = Full(root, capRel);
        if (Directory.Exists(full))
        {
            var prefix = capRel == "." ? string.Empty : capRel + "/";
            return Directory.EnumerateFiles(full, "*.png").Select(f => prefix + Path.GetFileName(f)).OrderBy(n => n, StringComparer.Ordinal).ToList();
        }
        if (File.Exists(full))
        {
            return [capRel];
        }
        throw new CaptureException("usage", "capture path not found");
    }

    private static List<Zone> ParseZones(IReadOnlyList<string> raw)
    {
        var zones = new List<Zone>();
        foreach (var r in raw)
        {
            var p = r.Split(',', 5);
            if (p.Length != 5
                || !int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out var x)
                || !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out var y)
                || !int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out var w)
                || !int.TryParse(p[3], NumberStyles.None, CultureInfo.InvariantCulture, out var h))
            {
                throw Usage("--zone expects x,y,width,height,reason");
            }
            if (string.IsNullOrWhiteSpace(p[4]) || p[4].Length > 200)
            {
                throw Usage("the reason of --zone must have 1 to 200 characters");
            }
            zones.Add(new Zone(x, y, w, h, p[4]));
        }
        return zones;
    }

    private static (CompareOptions Options, string Sha) LoadConfig(string root, string? limits, List<Zone> zones)
    {
        byte[] bytes;
        if (limits is null)
        {
            bytes = Utf8.GetBytes(LimitsFile.ExampleJson);
        }
        else
        {
            var path = Full(root, Rel(limits));
            if (!File.Exists(path))
            {
                throw new CaptureException("config", "limits file not found");
            }
            bytes = ReadBytes(path);
        }
        if (bytes.Length > 1_000_000)
        {
            throw new CaptureException("limit_exceeded", "limits file too large");
        }
        return (LimitsFile.Parse(Utf8.GetString(bytes), zones), Reports.Sha256Hex(bytes));
    }

    private static JsonObject Input(string rel, byte[] bytes) => new() { ["path"] = rel, ["sha256"] = Reports.Sha256Hex(bytes) };

    private static void Clean(string folder)
    {
        foreach (var name in new[] { "diff.png", "capture-diff.json" })
        {
            var p = Path.Combine(folder, name);
            if (File.Exists(p))
            {
                File.Delete(p);
            }
        }
    }

    private static string Describe(string capRel, CompareResult r) =>
        r.Measured
            ? capRel + ": " + r.Verdict + " percent=" + Reports.Fmt(r.Percent.Value) + " region=" + Reports.Fmt(r.Region.Value) + " mean=" + Reports.Fmt(r.Mean.Value)
            : capRel + ": " + r.Verdict + " " + (r.SizeMismatch ? r.SizeMessage : "nothing measured");

    private static int RunCompare(string[] args, TextWriter stdout, Func<DateTimeOffset> clock)
    {
        var o = Options.Parse(args, CompareKeys, NoFlags);
        var root = o.Get("root") ?? ".";
        var machine = Machine(o.Required("machine"));
        var caps = Gather(root, Rel(o.Required("capture")));
        var outRel = Rel(o.Get("out") ?? "out");
        var (options, configSha) = LoadConfig(root, o.Get("limits"), ParseZones(o.All("zone")));
        var inputs = new JsonArray();
        var findings = new JsonArray();
        var anyFail = false;
        var anyNot = false;
        foreach (var capRel in caps)
        {
            var name = Path.GetFileName(capRel);
            var folder = Path.Combine(Full(root, outRel), Path.GetFileNameWithoutExtension(name));
            var capBytes = ReadBytes(Full(root, capRel));
            inputs.Add(Input(capRel, capBytes));
            var refRel = "refs/" + machine + "/" + name;
            var refFull = Full(root, refRel);
            if (!File.Exists(refFull))
            {
                Clean(folder);
                findings.Add(Reports.Finding("no-reference", "warning", capRel, null, null, "there is no reference for this machine"));
                anyNot = true;
                stdout.WriteLine(capRel + ": not_measured no reference for this machine");
                continue;
            }
            var refBytes = ReadBytes(refFull);
            inputs.Add(Input(refRel, refBytes));
            var result = ImageComparer.Compare(PngCodec.Decode(refBytes), PngCodec.Decode(capBytes), options);
            foreach (var f in Reports.Findings(result, capRel))
            {
                findings.Add(f);
            }
            if (!result.Measured || result.Diff is null)
            {
                Clean(folder);
            }
            else
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "diff.png"), PngCodec.EncodeRgb(result.Diff));
                var recordPath = Path.Combine(folder, "capture-diff.json");
                if (result.Percent.Limit is null || result.Region.Limit is null || result.Mean.Limit is null)
                {
                    // The contract has no form for a missing limit: the no-limit finding says it, and no record is left.
                    File.Delete(recordPath);
                }
                else
                {
                    var record = Reports.DiffRecord(Reports.Sha256Hex(refBytes), Reports.Sha256Hex(capBytes), options.Tolerance, result, options.Zones);
                    File.WriteAllText(recordPath, Reports.Serialize(record), Utf8);
                }
            }
            if (result.Verdict == "fail")
            {
                anyFail = true;
            }
            else if (result.Verdict == "not_measured")
            {
                anyNot = true;
            }
            stdout.WriteLine(Describe(capRel, result));
        }
        if (caps.Count == 0)
        {
            findings.Add(Reports.Finding("no-input", "warning", ".", null, null, "no capture was found"));
            anyNot = true;
        }
        var verdict = anyFail ? "fail" : anyNot ? "not_measured" : "pass";
        var summary = "compare: " + caps.Count.ToString(CultureInfo.InvariantCulture) + " capture(s), verdict " + verdict;
        var report = Reports.ToolReport(clock(), inputs, configSha, verdict, findings, summary);
        var reportPath = Path.Combine(Full(root, outRel), "tool-report.json");
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
        File.WriteAllText(reportPath, Reports.Serialize(report), Utf8);
        stdout.WriteLine(summary);
        return anyFail ? 1 : anyNot ? 3 : 0;
    }

    private static int RunSheet(string[] args, TextWriter stdout)
    {
        var o = Options.Parse(args, CompareKeys, NoFlags);
        var root = o.Get("root") ?? ".";
        var machine = Machine(o.Required("machine"));
        var caps = Gather(root, Rel(o.Required("capture")));
        var outRel = Rel(o.Get("out") ?? "out");
        var (options, _) = LoadConfig(root, o.Get("limits"), ParseZones(o.All("zone")));
        var outDir = Full(root, outRel);
        Directory.CreateDirectory(outDir);
        var sb = new StringBuilder();
        sb.AppendLine("<!doctype html>");
        sb.AppendLine("<html lang='en'><head><meta charset='utf-8'><title>Capture review sheet</title></head><body>");
        sb.AppendLine("<h1>Capture review sheet</h1>");
        sb.AppendLine("<p>Review only. Approval is decided by a person with the approve command and --apply.</p>");
        foreach (var capRel in caps)
        {
            var name = Path.GetFileName(capRel);
            var stem = Path.GetFileNameWithoutExtension(name);
            var folder = Path.Combine(outDir, stem);
            Directory.CreateDirectory(folder);
            var capBytes = ReadBytes(Full(root, capRel));
            File.WriteAllBytes(Path.Combine(folder, "after.png"), capBytes);
            var prefix = Uri.EscapeDataString(stem) + "/";
            var cells = new StringBuilder();
            var note = string.Empty;
            var refFull = Full(root, "refs/" + machine + "/" + name);
            if (File.Exists(refFull))
            {
                var refBytes = ReadBytes(refFull);
                File.WriteAllBytes(Path.Combine(folder, "before.png"), refBytes);
                cells.Append(Fig("before", prefix + "before.png"));
                cells.Append(Fig("after", prefix + "after.png"));
                var result = ImageComparer.Compare(PngCodec.Decode(refBytes), PngCodec.Decode(capBytes), options);
                if (result.Diff is null)
                {
                    var stale = Path.Combine(folder, "diff.png");
                    if (File.Exists(stale))
                    {
                        File.Delete(stale);
                    }
                    note = "<p>" + WebUtility.HtmlEncode(result.SizeMessage) + "</p>";
                }
                else
                {
                    File.WriteAllBytes(Path.Combine(folder, "diff.png"), PngCodec.EncodeRgb(result.Diff));
                    cells.Append(Fig("difference", prefix + "diff.png"));
                    note = "<p>measured verdict: " + result.Verdict + "</p>";
                }
            }
            else
            {
                cells.Append(Fig("after", prefix + "after.png"));
                note = "<p>no reference for this machine</p>";
            }
            sb.AppendLine("<section><h2>" + WebUtility.HtmlEncode(capRel) + "</h2>" + note + cells + "</section>");
        }
        sb.AppendLine("</body></html>");
        File.WriteAllText(Path.Combine(outDir, "sheet.html"), sb.ToString(), Utf8);
        stdout.WriteLine("sheet: " + caps.Count.ToString(CultureInfo.InvariantCulture) + " capture(s) written to " + outRel + "/sheet.html");
        return caps.Count == 0 ? 3 : 0;
    }

    private static string Fig(string label, string src) =>
        "<figure><figcaption>" + label + "</figcaption><img src='" + src + "' alt='" + label + "'></figure>";

    private static int RunApprove(string[] args, TextWriter stdout, Func<DateTimeOffset> clock)
    {
        var o = Options.Parse(args, ApproveKeys, ApproveFlags);
        var root = o.Get("root") ?? ".";
        var machine = Machine(o.Required("machine"));
        var capRel = Rel(o.Required("capture"));
        var by = o.Required("by").Trim();
        if (by.Length is < 1 or > 100 || by.Any(char.IsControl))
        {
            throw Usage("--by needs a name of 1-100 characters");
        }
        var capFull = Full(root, capRel);
        if (!File.Exists(capFull))
        {
            throw new CaptureException("usage", "capture path not found");
        }
        var bytes = ReadBytes(capFull);
        _ = PngCodec.Decode(bytes);
        var name = Path.GetFileName(capRel);
        var refRel = "refs/" + machine + "/" + name;
        if (!o.Flag("apply"))
        {
            stdout.WriteLine("dry run: would approve " + capRel + " as " + refRel + " by " + by + "; pass --apply to write");
            return 0;
        }
        var refFull = Full(root, refRel);
        Directory.CreateDirectory(Path.GetDirectoryName(refFull)!);
        File.Copy(capFull, refFull, true);
        var approval = new JsonObject
        {
            ["approved_by"] = by,
            ["approved_at"] = Reports.Stamp(clock()),
            ["capture"] = capRel,
            ["sha256"] = Reports.Sha256Hex(bytes),
        };
        var sidePath = Path.Combine(Path.GetDirectoryName(refFull)!, Path.GetFileNameWithoutExtension(name) + ".approval.json");
        File.WriteAllText(sidePath, Reports.Serialize(approval), Utf8);
        stdout.WriteLine("approved " + capRel + " as " + refRel + " by " + by);
        return 0;
    }

    private sealed class Options
    {
        private readonly Dictionary<string, List<string>> _values = new(StringComparer.Ordinal);
        private readonly HashSet<string> _flags = new(StringComparer.Ordinal);

        public static Options Parse(string[] args, string[] valueKeys, string[] flagKeys)
        {
            var o = new Options();
            var i = 1;
            while (i < args.Length)
            {
                var token = args[i];
                if (!token.StartsWith("--", StringComparison.Ordinal))
                {
                    throw Usage("unexpected argument");
                }
                var name = token[2..];
                if (Array.IndexOf(flagKeys, name) >= 0)
                {
                    o._flags.Add(name);
                    i++;
                    continue;
                }
                if (Array.IndexOf(valueKeys, name) < 0)
                {
                    throw Usage("unknown option");
                }
                if (i + 1 >= args.Length)
                {
                    throw Usage("an option is missing its value");
                }
                if (!o._values.TryGetValue(name, out var list))
                {
                    list = [];
                    o._values[name] = list;
                }
                list.Add(args[i + 1]);
                i += 2;
            }
            return o;
        }

        public string? Get(string name) => _values.TryGetValue(name, out var l) ? l[^1] : null;

        public List<string> All(string name) => _values.TryGetValue(name, out var l) ? l : [];

        public string Required(string name) => Get(name) ?? throw Usage("--" + name + " is required");

        public bool Flag(string name) => _flags.Contains(name);
    }
}
