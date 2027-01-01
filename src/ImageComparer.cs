namespace Trysac.UnityCaptureCompare;

/// <summary>A rectangle whose pixels do not count, with the reason why.</summary>
/// <param name="X">Left column.</param>
/// <param name="Y">Top row.</param>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
/// <param name="Reason">Non-empty reason.</param>
public sealed record Zone(int X, int Y, int Width, int Height, string Reason);

/// <summary>Tolerance and limits of a comparison; a null limit means the limit is missing.</summary>
/// <param name="Tolerance">Channel difference (0-255) above which a pixel counts.</param>
/// <param name="PercentLimit">Limit of percent of pixels over tolerance.</param>
/// <param name="RegionLimit">Limit of the largest 8-connected region in pixels.</param>
/// <param name="MeanLimit">Limit of the mean difference over the whole image.</param>
/// <param name="Zones">Excluded zones.</param>
public sealed record CompareOptions(int Tolerance, decimal? PercentLimit, decimal? RegionLimit, decimal? MeanLimit, IReadOnlyList<Zone> Zones)
{
    /// <summary>Gets the starting values: tolerance 8, 0.1 %, 64 px, 0.5. They are examples, not validated.</summary>
    public static CompareOptions Defaults { get; } = new(8, 0.1m, 64m, 0.5m, []);
}

/// <summary>One measure with its limit; the value is null when it was not measured.</summary>
/// <param name="Value">The value rounded to 4 decimals.</param>
/// <param name="Limit">The limit, or null when missing.</param>
/// <param name="Passed">True when the value is within the limit.</param>
public sealed record Measure(decimal? Value, decimal? Limit, bool Passed);

/// <summary>The outcome of a comparison.</summary>
/// <param name="SizeMismatch">The images differ in size.</param>
/// <param name="SizeMessage">Message about the sizes when they differ.</param>
/// <param name="Measured">True when the measures exist.</param>
/// <param name="Percent">Percent of pixels over tolerance.</param>
/// <param name="Region">Largest region over tolerance.</param>
/// <param name="Mean">Mean difference.</param>
/// <param name="AlphaIgnored">An image was not opaque and alpha was ignored.</param>
/// <param name="Diff">The difference image, or null when sizes differ.</param>
public sealed record CompareResult(bool SizeMismatch, string SizeMessage, bool Measured, Measure Percent, Measure Region, Measure Mean, bool AlphaIgnored, PngImage? Diff)
{
    /// <summary>Gets pass, fail or not_measured.</summary>
    public string Verdict => !Measured ? (SizeMismatch ? "fail" : "not_measured") : (Percent.Passed && Region.Passed && Mean.Passed ? "pass" : "fail");
}

/// <summary>Compares two images with three measures.</summary>
public static class ImageComparer
{
    /// <summary>Compares a reference with a candidate; the pixel difference is the largest channel difference.</summary>
    /// <param name="reference">The reference image.</param>
    /// <param name="candidate">The candidate image.</param>
    /// <param name="options">Tolerance, limits and excluded zones.</param>
    /// <returns>The result.</returns>
    /// <exception cref="CaptureException">A zone or the tolerance is invalid.</exception>
    public static CompareResult Compare(PngImage reference, PngImage candidate, CompareOptions options)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Tolerance is < 0 or > 255)
        {
            throw new CaptureException("config", "tolerance must be between 0 and 255");
        }
        foreach (var z in options.Zones)
        {
            if (string.IsNullOrWhiteSpace(z.Reason) || z.Width < 1 || z.Height < 1 || z.X < 0 || z.Y < 0)
            {
                throw new CaptureException("usage", "an excluded zone needs a reason, a positive size and a position inside the image");
            }
        }
        var none = new Measure(null, null, false);
        if (reference.Width != candidate.Width || reference.Height != candidate.Height)
        {
            var message = $"image sizes differ: {reference.Width}x{reference.Height} vs {candidate.Width}x{candidate.Height}";
            return new CompareResult(true, message, false, none, none, none, false, null);
        }
        var w = reference.Width;
        var h = reference.Height;
        var n = w * h;
        var excluded = new bool[n];
        foreach (var z in options.Zones)
        {
            if (z.X >= w || z.Y >= h)
            {
                throw new CaptureException("usage", "an excluded zone lies outside the image");
            }
            var x1 = (int)Math.Min((long)z.X + z.Width, w);
            var y1 = (int)Math.Min((long)z.Y + z.Height, h);
            for (var y = z.Y; y < y1; y++)
            {
                for (var x = z.X; x < x1; x++)
                {
                    excluded[(y * w) + x] = true;
                }
            }
        }
        var rp = reference.Pixels;
        var cp = candidate.Pixels;
        var over = new bool[n];
        var dpx = new byte[n * 4];
        long counted = 0;
        long overCount = 0;
        long sum = 0;
        var alpha = false;
        for (var i = 0; i < n; i++)
        {
            var s = i * 4;
            dpx[s + 3] = 255;
            if (rp[s + 3] != 255 || cp[s + 3] != 255)
            {
                alpha = true;
            }
            if (excluded[i])
            {
                dpx[s + 2] = 128;
                continue;
            }
            counted++;
            var d = Math.Max(Math.Abs(rp[s] - cp[s]), Math.Max(Math.Abs(rp[s + 1] - cp[s + 1]), Math.Abs(rp[s + 2] - cp[s + 2])));
            sum += d;
            if (d > options.Tolerance)
            {
                over[i] = true;
                overCount++;
                dpx[s] = 255;
            }
            else
            {
                dpx[s] = (byte)d;
                dpx[s + 1] = (byte)d;
                dpx[s + 2] = (byte)d;
            }
        }
        var diff = new PngImage(w, h, dpx);
        if (counted == 0)
        {
            return new CompareResult(false, string.Empty, false, none, none, none, alpha, diff);
        }
        var largest = LargestRegion(over, w, h);
        var percent = new Measure(Round4(overCount * 100, counted), options.PercentLimit, options.PercentLimit is { } pl && overCount * 100 <= pl * counted);
        var region = new Measure(largest, options.RegionLimit, options.RegionLimit is { } rl && largest <= rl);
        var mean = new Measure(Round4(sum, counted), options.MeanLimit, options.MeanLimit is { } ml && sum <= ml * counted);
        return new CompareResult(false, string.Empty, true, percent, region, mean, alpha, diff);
    }

    private static decimal Round4(long numerator, long denominator) =>
        (decimal)(((2 * numerator * 10000) + denominator) / (2 * denominator)) / 10000m;

    private static int LargestRegion(bool[] over, int w, int h)
    {
        var seen = new bool[over.Length];
        var stack = new Stack<int>();
        var best = 0;
        for (var start = 0; start < over.Length; start++)
        {
            if (!over[start] || seen[start])
            {
                continue;
            }
            seen[start] = true;
            stack.Push(start);
            var size = 0;
            while (stack.Count > 0)
            {
                var p = stack.Pop();
                size++;
                var px = p % w;
                var py = p / w;
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var nx = px + dx;
                        var ny = py + dy;
                        if ((dx == 0 && dy == 0) || nx < 0 || ny < 0 || nx >= w || ny >= h)
                        {
                            continue;
                        }
                        var q = (ny * w) + nx;
                        if (over[q] && !seen[q])
                        {
                            seen[q] = true;
                            stack.Push(q);
                        }
                    }
                }
            }
            best = Math.Max(best, size);
        }
        return best;
    }
}
