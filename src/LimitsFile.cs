using System.Text.Json;

namespace Trysac.UnityCaptureCompare;

/// <summary>Reads the limits file: tolerance and the three measure limits.</summary>
public static class LimitsFile
{
    /// <summary>The example limits used when no file is given; starting values, not validated.</summary>
    public const string ExampleJson = """{"comment":"example limits, starting values","tolerance":8,"percent_over_tolerance":0.1,"largest_region_px":64,"mean_difference":0.5}""";

    /// <summary>Parses a limits file. A missing limit stays null and is reported as no-limit.</summary>
    /// <param name="json">The file text.</param>
    /// <param name="zones">Excluded zones to attach.</param>
    /// <returns>The options.</returns>
    /// <exception cref="CaptureException">The file is not valid.</exception>
    public static CompareOptions Parse(string json, IReadOnlyList<Zone> zones)
    {
        Guard.NotNull(json, nameof(json));
        Guard.NotNull(zones, nameof(zones));
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        }
        catch (JsonException)
        {
            throw new CaptureException("config", "limits file is not valid JSON");
        }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new CaptureException("config", "limits file must be a JSON object");
            }
            var tolerance = 8m;
            decimal? percent = null;
            decimal? region = null;
            decimal? mean = null;
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                switch (p.Name)
                {
                    case "comment":
                        break;
                    case "tolerance":
                        tolerance = Number(p.Value, 255);
                        if (tolerance != decimal.Truncate(tolerance))
                        {
                            throw new CaptureException("config", "tolerance must be an integer");
                        }
                        break;
                    case "percent_over_tolerance":
                        percent = Number(p.Value, 100);
                        break;
                    case "largest_region_px":
                        region = Number(p.Value, int.MaxValue);
                        if (region != decimal.Truncate(region.Value))
                        {
                            throw new CaptureException("config", "largest_region_px must be an integer");
                        }
                        break;
                    case "mean_difference":
                        mean = Number(p.Value, 255);
                        break;
                    default:
                        throw new CaptureException("config", "unknown key in limits file");
                }
            }
            return new CompareOptions((int)tolerance, percent, region, mean, zones);
        }
    }

    private static decimal Number(JsonElement e, decimal max)
    {
        if (e.ValueKind != JsonValueKind.Number || !e.TryGetDecimal(out var d) || d < 0 || d > max)
        {
            throw new CaptureException("config", "a limit must be a number inside its range");
        }
        return d;
    }
}
