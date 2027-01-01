using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Trysac.UnityCaptureCompare;

/// <summary>Validates JSON against the small JSON Schema subset used by the C4 and C5 contracts.</summary>
public static class SchemaValidator
{
    private const int MaxDepth = 32;
    private const int MaxErrors = 20;

    /// <summary>Lists the violations of a schema by an instance.</summary>
    /// <param name="schemaJson">The schema text.</param>
    /// <param name="instance">The instance.</param>
    /// <returns>Violation messages; empty when valid.</returns>
    public static IReadOnlyList<string> Validate(string schemaJson, JsonNode? instance)
    {
        Guard.NotNull(schemaJson, nameof(schemaJson));
        using var schema = JsonDocument.Parse(schemaJson);
        using var doc = JsonDocument.Parse(instance is null ? "null" : instance.ToJsonString());
        var errors = new List<string>();
        Check(schema.RootElement, doc.RootElement, "$", errors, 0);
        return errors;
    }

    /// <summary>Throws when the instance violates the schema.</summary>
    /// <param name="schemaJson">The schema text.</param>
    /// <param name="instance">The instance.</param>
    /// <exception cref="CaptureException">The instance is not valid (code schema).</exception>
    public static void Require(string schemaJson, JsonNode? instance)
    {
        var errors = Validate(schemaJson, instance);
        if (errors.Count > 0)
        {
            throw new CaptureException("schema", string.Join("; ", errors));
        }
    }

    private static void Check(JsonElement schema, JsonElement value, string path, List<string> errors, int depth)
    {
        if (errors.Count >= MaxErrors)
        {
            return;
        }
        if (depth > MaxDepth)
        {
            errors.Add(path + ": nesting too deep");
            return;
        }
        if (schema.TryGetProperty("type", out var type) && !TypeMatches(type, value))
        {
            errors.Add(path + ": wrong type");
            return;
        }
        if (schema.TryGetProperty("const", out var constant) && constant.GetRawText() != value.GetRawText())
        {
            errors.Add(path + ": unexpected value");
        }
        if (schema.TryGetProperty("enum", out var allowed) && !allowed.EnumerateArray().Any(a => a.GetRawText() == value.GetRawText()))
        {
            errors.Add(path + ": not an allowed value");
        }
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                CheckObject(schema, value, path, errors, depth);
                break;
            case JsonValueKind.Array:
                CheckArray(schema, value, path, errors, depth);
                break;
            case JsonValueKind.String:
                CheckString(schema, value.GetString()!, path, errors);
                break;
            case JsonValueKind.Number:
                CheckNumber(schema, value, path, errors);
                break;
            default:
                break;
        }
    }

    private static void CheckObject(JsonElement schema, JsonElement value, string path, List<string> errors, int depth)
    {
        if (schema.TryGetProperty("required", out var required))
        {
            foreach (var r in required.EnumerateArray())
            {
                if (!value.TryGetProperty(r.GetString()!, out _))
                {
                    errors.Add(path + ": missing " + r.GetString());
                }
            }
        }
        var hasProps = schema.TryGetProperty("properties", out var props);
        var closed = schema.TryGetProperty("additionalProperties", out var extra) && extra.ValueKind == JsonValueKind.False;
        foreach (var member in value.EnumerateObject())
        {
            if (hasProps && props.TryGetProperty(member.Name, out var sub))
            {
                Check(sub, member.Value, path + "." + member.Name, errors, depth + 1);
            }
            else if (closed)
            {
                var shown = member.Name.Length > 40 ? member.Name[..40] : member.Name;
                errors.Add(path + ": unexpected key " + shown);
            }
        }
    }

    private static void CheckArray(JsonElement schema, JsonElement value, string path, List<string> errors, int depth)
    {
        var count = value.GetArrayLength();
        if (schema.TryGetProperty("minItems", out var min) && count < min.GetInt32())
        {
            errors.Add(path + ": too few items");
        }
        if (schema.TryGetProperty("maxItems", out var max) && count > max.GetInt32())
        {
            errors.Add(path + ": too many items");
        }
        if (schema.TryGetProperty("items", out var items))
        {
            var i = 0;
            foreach (var item in value.EnumerateArray())
            {
                Check(items, item, path + "[" + i.ToString(CultureInfo.InvariantCulture) + "]", errors, depth + 1);
                i++;
            }
        }
    }

    private static void CheckString(JsonElement schema, string s, string path, List<string> errors)
    {
        if (schema.TryGetProperty("minLength", out var min) && s.Length < min.GetInt32())
        {
            errors.Add(path + ": too short");
        }
        if (schema.TryGetProperty("maxLength", out var max) && s.Length > max.GetInt32())
        {
            errors.Add(path + ": too long");
        }
        if (schema.TryGetProperty("pattern", out var pattern) && !Regex.IsMatch(s, Anchored(pattern.GetString()!), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
        {
            errors.Add(path + ": does not match the pattern");
        }
        if (schema.TryGetProperty("format", out var format) && format.GetString() == "date-time" && !IsDateTime(s))
        {
            errors.Add(path + ": not a date-time");
        }
    }

    private static void CheckNumber(JsonElement schema, JsonElement value, string path, List<string> errors)
    {
        if (!value.TryGetDecimal(out var d))
        {
            errors.Add(path + ": number out of range");
            return;
        }
        if (schema.TryGetProperty("minimum", out var min) && d < min.GetDecimal())
        {
            errors.Add(path + ": below the minimum");
        }
        if (schema.TryGetProperty("maximum", out var max) && d > max.GetDecimal())
        {
            errors.Add(path + ": above the maximum");
        }
    }

    // In .NET a final $ also accepts a trailing newline; JSON Schema patterns do not.
    private static string Anchored(string pattern) =>
        pattern.EndsWith('$') && !pattern.EndsWith("\\$", StringComparison.Ordinal) ? pattern[..^1] + "\\z" : pattern;

    private static bool IsDateTime(string s) =>
        Regex.IsMatch(s, @"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}([.][0-9]+)?(Z|[+-][0-9]{2}:[0-9]{2})\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)) &&
        DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static bool TypeMatches(JsonElement type, JsonElement value) =>
        type.ValueKind == JsonValueKind.Array
            ? type.EnumerateArray().Any(t => One(t.GetString(), value))
            : One(type.GetString(), value);

    private static bool One(string? name, JsonElement v) => name switch
    {
        "object" => v.ValueKind == JsonValueKind.Object,
        "array" => v.ValueKind == JsonValueKind.Array,
        "string" => v.ValueKind == JsonValueKind.String,
        "boolean" => v.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => v.ValueKind == JsonValueKind.Null,
        "number" => v.ValueKind == JsonValueKind.Number,
        "integer" => v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out _),
        _ => false,
    };
}
