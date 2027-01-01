using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Trysac.UnityCaptureCompare.Editor
{
    /// <summary>A capture list read from a JSON file.</summary>
    public sealed class CaptureRequest
    {
        private static readonly HashSet<string> Known = new HashSet<string>
        {
            "comment", "out", "machine", "width", "height", "seed", "version", "profile", "fixed_time_seconds", "ui_layer", "items",
        };

        private CaptureRequest(string folder, string machine, bool overlayUi, CaptureSettings settings, IReadOnlyList<CaptureItem> items)
        {
            Folder = folder;
            Machine = machine;
            OverlayUi = overlayUi;
            Settings = settings;
            Items = items;
        }

        /// <summary>Gets the output folder, relative to the project.</summary>
        public string Folder { get; }

        /// <summary>Gets the machine name; references are kept per machine.</summary>
        public string Machine { get; }

        /// <summary>Gets a value indicating whether overlay canvases are captured.</summary>
        public bool OverlayUi { get; }

        /// <summary>Gets the fixed conditions.</summary>
        public CaptureSettings Settings { get; }

        /// <summary>Gets what to capture.</summary>
        public IReadOnlyList<CaptureItem> Items { get; }

        /// <summary>Reads a capture list.</summary>
        /// <param name="json">The JSON text.</param>
        /// <returns>The request.</returns>
        /// <exception cref="CaptureException">A field is missing, unknown or of the wrong type.</exception>
        public static CaptureRequest Parse(string json)
        {
            try
            {
                var root = JsonNode.Parse(json, null, new JsonDocumentOptions { MaxDepth = 8 }) as JsonObject ?? throw Bad("the file must hold an object");
                foreach (var pair in root)
                {
                    if (!Known.Contains(pair.Key))
                    {
                        throw Bad("unknown field " + pair.Key);
                    }
                }

                var list = Need(root, "items") as JsonArray ?? throw Bad("items must be a list");
                var items = new List<CaptureItem>();
                foreach (var node in list)
                {
                    var item = node as JsonObject ?? throw Bad("each item must be an object");
                    items.Add(new CaptureItem(
                        Need(item, "scene").GetValue<string>(),
                        Need(item, "camera").GetValue<string>(),
                        Need(item, "state").GetValue<string>()));
                }

                var time = Need(root, "fixed_time_seconds").GetValue<double>();
                if (time < 0 || time > 3600)
                {
                    throw Bad("fixed_time_seconds must be between 0 and 3600");
                }

                var settings = new CaptureSettings(
                    Need(root, "width").GetValue<int>(),
                    Need(root, "height").GetValue<int>(),
                    Need(root, "seed").ToString(),
                    Need(root, "version").GetValue<string>(),
                    Need(root, "profile").GetValue<string>(),
                    time);
                return new CaptureRequest(
                    Need(root, "out").GetValue<string>(),
                    Need(root, "machine").GetValue<string>(),
                    root["ui_layer"]?.GetValue<bool>() ?? true,
                    settings,
                    items);
            }
            catch (Exception ex) when (ex is JsonException || ex is InvalidOperationException || ex is FormatException || ex is ArgumentException)
            {
                throw Bad("the file is not valid JSON or a field has the wrong type");
            }
        }

        private static JsonNode Need(JsonObject o, string key) => o[key] ?? throw Bad("missing field " + key);

        private static CaptureException Bad(string message) => new CaptureException("bad-request", message);
    }
}
