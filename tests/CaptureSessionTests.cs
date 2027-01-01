using System.Text.Json.Nodes;
using Xunit;

namespace Trysac.UnityCaptureCompare.Tests;

public sealed class CaptureSessionTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private sealed class FakeBackend : ICaptureBackend
    {
        public List<string> Log { get; } = [];

        public bool IncludesOverlayUi { get; init; } = true;

        public IReadOnlyList<string> Dynamic { get; init; } = [];

        public int Width { get; init; } = 16;

        public void Prepare(CaptureSettings settings) => Log.Add("prepare");

        public void Load(string scene, string camera) => Log.Add("load:" + scene + ":" + camera);

        public CameraPosition Position { get; init; } = new(1, 2, 3);

        public void WaitForReady() => Log.Add("wait");

        public IReadOnlyList<string> Freeze()
        {
            Log.Add("freeze");
            return Dynamic;
        }

        public PngImage Render(string scene, string camera)
        {
            Log.Add("render:" + scene + ":" + camera);
            return Images.Reference(Width, 8);
        }
    }

    private sealed class FakeState : ICaptureState
    {
        public List<string> Applied { get; init; } = [];

        public void Apply(string state) => Applied.Add("state:" + state);
    }

    private static readonly CaptureSettings Settings = new(16, 8, "42", "1.0", "Medium", 0.0);

    private static readonly CaptureItem[] Items = [new CaptureItem("Main Menu", "Cam1", "idle")];

    [Fact]
    public void CapturesInOrderAndWritesRecordAndSideFile()
    {
        var backend = new FakeBackend { IncludesOverlayUi = false, Dynamic = ["particles"] };
        var state = new FakeState { Applied = backend.Log };
        var written = new CaptureSession(backend, state, Clock.Fixed).Run(_dir.Root, "captures", Items, Settings, "m1");
        Assert.Equal("captures/Main_Menu__Cam1__idle.png", Assert.Single(written));
        var expected = new[] { "prepare", "load:Main Menu:Cam1", "state:idle", "wait", "freeze", "render:Main Menu:Cam1" };
        Assert.Equal(expected, backend.Log);
        var folder = Path.Combine(_dir.Root, "captures");
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "Main_Menu__Cam1__idle.capture.json")))!;
        Assert.Empty(SchemaValidator.Validate(Schemas.Capture, record));
        Assert.Equal(3, record["position"]![2]!.GetValue<double>());
        Assert.Equal(42, record["seed"]!.GetValue<long>());
        var meta = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "Main_Menu__Cam1__idle.meta.json")))!;
        Assert.False(meta["ui_layer"]!.GetValue<bool>());
        Assert.Equal("particles", meta["declared_dynamic"]![0]!.GetValue<string>());
        Assert.Equal("m1", meta["machine"]!.GetValue<string>());
        Assert.Null(record["ui_layer"]);
        var png = File.ReadAllBytes(Path.Combine(folder, "Main_Menu__Cam1__idle.png"));
        Assert.Equal(Reports.Sha256Hex(png), record["sha256"]!.GetValue<string>());
    }

    [Fact]
    public void DefaultModeIncludesOverlayAndStringSeedsAreKept()
    {
        var settings = Settings with { Seed = "abc" };
        new CaptureSession(new FakeBackend(), new FakeState(), Clock.Fixed).Run(_dir.Root, ".", Items, settings, "m1");
        var meta = JsonNode.Parse(File.ReadAllText(Path.Combine(_dir.Root, "Main_Menu__Cam1__idle.meta.json")))!;
        Assert.True(meta["ui_layer"]!.GetValue<bool>());
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(_dir.Root, "Main_Menu__Cam1__idle.capture.json")))!;
        Assert.Equal("abc", record["seed"]!.GetValue<string>());
    }

    [Fact]
    public void RejectsInvalidRequests()
    {
        var session = new CaptureSession(new FakeBackend(), new FakeState(), Clock.Fixed);
        Assert.Throws<CaptureException>(() => session.Run(_dir.Root, "c", [], Settings, "m"));
        Assert.Throws<CaptureException>(() => session.Run(_dir.Root, "c", Items, Settings with { Width = 0 }, "m"));
        Assert.Throws<CaptureException>(() => session.Run(_dir.Root, "c", [Items[0], Items[0]], Settings, "m"));
        Assert.Throws<CaptureException>(() => session.Run(_dir.Root, "../c", Items, Settings, "m"));
        Assert.Throws<CaptureException>(() => new CaptureSession(new FakeBackend { Position = new(double.NaN, 0, 0) }, new FakeState(), Clock.Fixed).Run(_dir.Root, "c", Items, Settings, "m"));
        var untouched = new FakeBackend();
        Assert.Throws<CaptureException>(() => new CaptureSession(untouched, new FakeState(), Clock.Fixed).Run(_dir.Root, "c", Items, Settings with { Version = new string('1', 61) }, "m"));
        Assert.Empty(untouched.Log);
        var wrong = new CaptureSession(new FakeBackend { Width = 17 }, new FakeState(), Clock.Fixed);
        Assert.Throws<CaptureException>(() => wrong.Run(_dir.Root, "c", Items, Settings, "m"));
        Assert.Throws<ArgumentNullException>(() => new CaptureSession(null!, new FakeState(), Clock.Fixed));
    }
}
