using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Trysac.UnityCaptureCompare;

/// <summary>The game interface that puts the game into a named state before a capture.</summary>
public interface ICaptureState
{
    /// <summary>Sets the game state.</summary>
    /// <param name="state">The state name.</param>
    void Apply(string state);
}

/// <summary>The engine side of a capture; the Unity package implements it.</summary>
public interface ICaptureBackend
{
    /// <summary>Gets a value indicating whether the overlay UI is part of the image.</summary>
    bool IncludesOverlayUi { get; }

    /// <summary>Fixes seed, time, resolution and quality profile.</summary>
    /// <param name="settings">The settings.</param>
    void Prepare(CaptureSettings settings);

    /// <summary>Opens the scene and selects the camera. Runs before the game sets its state, so that the state lands in the right scene.</summary>
    /// <param name="scene">Scene name.</param>
    /// <param name="camera">Camera name.</param>
    void Load(string scene, string camera);

    /// <summary>Waits for assets and shaders to be ready.</summary>
    void WaitForReady();

    /// <summary>Freezes animations, particles, temporal anti-aliasing and auto exposure.</summary>
    /// <returns>Names of the dynamic effects that could not be frozen.</returns>
    IReadOnlyList<string> Freeze();

    /// <summary>Renders one frame.</summary>
    /// <param name="scene">Scene name.</param>
    /// <param name="camera">Camera name.</param>
    /// <returns>The image.</returns>
    PngImage Render(string scene, string camera);

    /// <summary>Gets the real world position of the camera of the last rendered frame.</summary>
    CameraPosition Position { get; }
}

/// <summary>A world position.</summary>
/// <param name="X">The x coordinate.</param>
/// <param name="Y">The y coordinate.</param>
/// <param name="Z">The z coordinate.</param>
public sealed record CameraPosition(double X, double Y, double Z);

/// <summary>Fixed conditions of a capture run.</summary>
/// <param name="Width">Image width.</param>
/// <param name="Height">Image height.</param>
/// <param name="Seed">Random seed, an integer or a string.</param>
/// <param name="Version">Game version.</param>
/// <param name="Profile">Quality profile.</param>
/// <param name="FixedTimeSeconds">Fixed time in seconds.</param>
public sealed record CaptureSettings(int Width, int Height, string Seed, string Version, string Profile, double FixedTimeSeconds);

/// <summary>One scene, camera and state to capture.</summary>
/// <param name="Scene">Scene name.</param>
/// <param name="Camera">Camera name.</param>
/// <param name="State">State name.</param>
public sealed record CaptureItem(string Scene, string Camera, string State);

/// <summary>Runs a list of captures through a backend and writes PNG, C4 record and side file.</summary>
public sealed class CaptureSession
{
    private readonly ICaptureBackend _backend;
    private readonly ICaptureState _state;
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Creates a session.</summary>
    /// <param name="backend">The engine backend.</param>
    /// <param name="state">The game state interface.</param>
    /// <param name="clock">The clock.</param>
    public CaptureSession(ICaptureBackend backend, ICaptureState state, Func<DateTimeOffset> clock)
    {
        Guard.NotNull(backend, nameof(backend));
        Guard.NotNull(state, nameof(state));
        Guard.NotNull(clock, nameof(clock));
        _backend = backend;
        _state = state;
        _clock = clock;
    }

    /// <summary>Captures every item. Writes name.png, name.capture.json (c4-capture.v1) and name.meta.json (ui_layer, declared_dynamic, machine).</summary>
    /// <param name="root">The root folder.</param>
    /// <param name="folder">Relative output folder under the root.</param>
    /// <param name="items">What to capture.</param>
    /// <param name="settings">Fixed conditions.</param>
    /// <param name="machine">Machine name for the side file.</param>
    /// <returns>Relative paths of the PNG files.</returns>
    /// <exception cref="CaptureException">The input is invalid.</exception>
    public IReadOnlyList<string> Run(string root, string folder, IReadOnlyList<CaptureItem> items, CaptureSettings settings, string machine)
    {
        Guard.NotNull(root, nameof(root));
        Guard.NotNull(folder, nameof(folder));
        Guard.NotNull(items, nameof(items));
        Guard.NotNull(settings, nameof(settings));
        Guard.NotNull(machine, nameof(machine));
        var rel = Cli.Rel(folder);
        if (items.Count == 0 || settings.Width < 1 || settings.Height < 1)
        {
            throw new CaptureException("usage", "nothing to capture or invalid resolution");
        }
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (!names.Add(NameOf(item)))
            {
                throw new CaptureException("usage", "two items share one file name");
            }
            // Checks names, version and profile against the contract before anything is rendered.
            _ = Record(item, new CameraPosition(0, 0, 0), settings, new string('0', 64));
        }
        var dir = rel == "." ? root : Path.Combine(root, rel);
        Directory.CreateDirectory(dir);
        _backend.Prepare(settings);
        var written = new List<string>();
        foreach (var item in items)
        {
            _backend.Load(item.Scene, item.Camera);
            _state.Apply(item.State);
            _backend.WaitForReady();
            var dynamicEffects = _backend.Freeze();
            var image = _backend.Render(item.Scene, item.Camera);
            if (image.Width != settings.Width || image.Height != settings.Height)
            {
                throw new CaptureException("usage", "the backend rendered another resolution");
            }
            var position = _backend.Position;
            if (!double.IsFinite(position.X) || !double.IsFinite(position.Y) || !double.IsFinite(position.Z))
            {
                throw new CaptureException("usage", "position must be finite");
            }
            var png = PngCodec.EncodeRgb(image);
            var name = NameOf(item);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), png);
            var record = Record(item, position, settings, Reports.Sha256Hex(png));
            File.WriteAllText(Path.Combine(dir, name + ".capture.json"), Reports.Serialize(record), new UTF8Encoding(false));
            var declared = new JsonArray();
            foreach (var d in dynamicEffects)
            {
                declared.Add(d);
            }
            var meta = new JsonObject { ["ui_layer"] = _backend.IncludesOverlayUi, ["declared_dynamic"] = declared, ["machine"] = machine };
            File.WriteAllText(Path.Combine(dir, name + ".meta.json"), Reports.Serialize(meta), new UTF8Encoding(false));
            written.Add(rel == "." ? name + ".png" : rel + "/" + name + ".png");
        }
        return written;
    }

    private static string NameOf(CaptureItem i) => Clean(i.Scene) + "__" + Clean(i.Camera) + "__" + Clean(i.State);

    private static string Clean(string s) =>
        new(s.Select(c => Guard.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_').ToArray());

    private JsonObject Record(CaptureItem item, CameraPosition at, CaptureSettings s, string sha)
    {
        JsonNode seed = long.TryParse(s.Seed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? JsonValue.Create(n) : JsonValue.Create(s.Seed);
        var record = new JsonObject
        {
            ["captured_at"] = Reports.Stamp(_clock()),
            ["scene"] = item.Scene,
            ["camera"] = item.Camera,
            ["position"] = new JsonArray(JsonValue.Create(at.X), JsonValue.Create(at.Y), JsonValue.Create(at.Z)),
            ["resolution"] = new JsonObject { ["width"] = s.Width, ["height"] = s.Height },
            ["state"] = item.State,
            ["seed"] = seed,
            ["version"] = s.Version,
            ["profile"] = s.Profile,
            ["sha256"] = sha,
        };
        SchemaValidator.Require(Schemas.Capture, record);
        return record;
    }
}
