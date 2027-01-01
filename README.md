# unity-capture-compare

> **Status: L1.** The core and the command line tool are tested with `dotnet test`. The Unity package was compiled and its EditMode tests were run locally in Unity 6000.3.27f1 on Windows with the built-in render pipeline; CI does not run Unity. URP and HDRP were not tried.

Captures fixed Unity scenes, cameras and states, compares them with per-machine references, builds a local review sheet and leaves approval to a person.

## Problem

A visual change in one screen can break another screen without anyone noticing. Comparing captured images needs per-machine references, a record that validates against a fixed schema, and a local review sheet, none of which the Graphics Test Framework provides outside the editor.

## Install

The packages are not published yet. Clone the repository and run the tool with the .NET 10 SDK:

```bash
dotnet run --project cli -- compare --root DIR --machine NAME --capture PATH --out DIR
```

## Usage

Paths are relative to `--root`. `PATH` is a PNG with its `.capture.json` and `.meta.json` next to it.

```bash
# Promote a capture to reference. Without --apply it only prints the plan.
dotnet run --project cli -- approve --root . --machine pc1 --capture captures/ref/a.png --by NAME --apply
# Compare a new capture with the reference of the same file name.
dotnet run --project cli -- compare --root . --machine pc1 --capture captures/new/a.png --out out
# Write before, after and difference to one local HTML page.
dotnet run --project cli -- sheet --root . --machine pc1 --capture captures/new/a.png --out out
```

`compare` and `sheet` also take `--limits FILE` and `--zone x,y,w,h,reason` to exclude a rectangle. Exit codes: 0 pass or advisory, 1 error findings, 2 usage or configuration, 3 not measured.

### Capture from Unity

1. Build the core into the package: `dotnet publish src/Library.csproj -c Release -f netstandard2.1 -o unity/Editor/Plugins`.
2. Add the package to `Packages/manifest.json` of your project: `"com.trysac.unity-capture-compare": "file:path/to/unity-capture-compare/unity"`.
3. Write a list file:

```json
{
  "out": "captures/new", "machine": "pc1", "width": 1280, "height": 720, "seed": 7,
  "version": "1.0.0", "profile": "Ultra", "fixed_time_seconds": 1,
  "items": [{ "scene": "Demo", "camera": "Main Camera", "state": "default" }]
}
```

4. Run it, without `-nographics`:

```bash
Unity -batchmode -projectPath DIR -executeMethod Trysac.UnityCaptureCompare.Editor.CaptureCommand.Run -captureList list.json -captureState My.Game.CaptureState
```

`-captureState` names a class that implements `ICaptureState`; without it only the state `default` is accepted. `profile` is the name of a quality level. Exit codes: 0 captured, 2 usage, configuration or project error, 3 no graphics device. Captures in `out` are overwritten on each run.

What the capture does and does not do:

- It works in edit mode: the game loop does not run, so animators, physics and scripts stay as saved in the scene. Scenes are never saved.
- Particles are simulated with a fixed seed up to `fixed_time_seconds`. Temporal anti-aliasing is turned off where the package can reach it. What cannot be held still (auto exposure, shaders that read time) is listed in `declared_dynamic`.
- Overlay canvases are attached to the camera for the frame, so camera post-processing also affects them. UI Toolkit documents are not captured; `ui_layer` is then false.
- Keep the scene still and avoid clipped highlights: a small light change is invisible in areas that are already white.

### Use the library

```csharp
using Trysac.UnityCaptureCompare;

var reference = PngCodec.Decode(File.ReadAllBytes("refs/m1/a.png"));
var capture = PngCodec.Decode(File.ReadAllBytes("captures/a.png"));
var result = ImageComparer.Compare(reference, capture, CompareOptions.Defaults);
Console.WriteLine(result.Verdict);
```

`Cli.Run(args, stdout, stderr, clock)` runs the same commands from code.

## Public API

- `PngCodec.Decode` and `PngCodec.Encode`: 8-bit non-interlaced PNG, with size and pixel limits.
- `ImageComparer.Compare(reference, capture, CompareOptions)`: images of different sizes fail. The pixel difference is the largest channel difference; alpha is ignored, with a warning when it is not opaque.
- `CompareOptions.Defaults`: tolerance 8, percent over tolerance 0.1 %, largest 8-connected region 64 px, mean difference 0.5.
- `LimitsFile`: a missing limit stays null and is reported as the error `no-limit`; the verdict is never a pass, and a limit that is exceeded still gives a fail.
- `CaptureSession`: drives an `ICaptureBackend` and `ICaptureState` supplied by the Unity package in `unity/`, then writes the PNG and the C4 record.
- `Cli.Run`: `compare`, `sheet`, `approve` (writes under `refs/<machine>/` only with `--apply`).

Errors: invalid input throws `CaptureException` or a documented argument exception; a batch with no inputs returns exit code 3, never pass.

## Limits

The default limits are starting values, not validated: tolerance 8, 0.1 % of pixels over tolerance, largest region 64 px, mean difference 0.5. Percent and mean are rounded to 4 decimals, half up. Pixel masks are not supported; excluded zones are.

## Why not Graphics Test Framework

`com.unity.testframework.graphics` captures and compares inside the editor. It does not store per-machine references with a C4 record, build a local review sheet, or compare outside Unity. Use it for editor-only image tests; see `docs/capture-evaluation.md` for the per-requirement assessment.

## Security

See [docs/SECURITY.md](docs/SECURITY.md).
