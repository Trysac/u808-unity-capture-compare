# unity-capture-compare

> **Status: L1. This tool was not tested inside Unity.** Only the engine-free .NET core is covered by `dotnet test`; editor and play tests are not part of this repository. For editor-only image tests use the Graphics Test Framework (`com.unity.testframework.graphics`).

Captures fixed Unity scenes, cameras and states, compares them with per-machine references, builds a local review sheet and leaves approval to a person.

## Problem

A visual change in one screen can break another screen without anyone noticing. Comparing captured images needs per-machine references, a record that validates against a fixed schema, and a local review sheet, none of which the Graphics Test Framework provides outside the editor.

## Install

The package is not published yet. Add a project reference to `src/Library.csproj`, or build it with `dotnet build`.

## Usage

```csharp
using Trysac.UnityCaptureCompare;

var reference = PngCodec.Decode(File.ReadAllBytes("refs/m1/a.png"));
var capture = PngCodec.Decode(File.ReadAllBytes("captures/a.png"));
var result = ImageComparer.Compare(reference, capture, CompareOptions.Defaults);
Console.WriteLine(result.Verdict);
```

Commands through `Cli.Run(args, stdout, stderr, clock)`: `compare`, `sheet`, `approve`, each with `--root`, `--machine`, `--capture`. Exit codes: 0 pass or advisory, 1 error findings, 2 usage or configuration, 3 not measured.

## Public API

- `PngCodec.Decode` and `PngCodec.Encode`: 8-bit non-interlaced PNG, with size and pixel limits.
- `ImageComparer.Compare(reference, capture, CompareOptions)`: images of different sizes fail. The pixel difference is the largest channel difference; alpha is ignored, with a warning when it is not opaque.
- `CompareOptions.Defaults`: tolerance 8, percent over tolerance 0.1 %, largest 8-connected region 64 px, mean difference 0.5.
- `LimitsFile`: a missing limit stays null and is reported as `no-limit`, which counts as a fail.
- `CaptureSession`: drives an `ICaptureBackend` and `ICaptureState` supplied by the Unity side, then writes the PNG and the C4 record.
- `Cli.Run`: `compare`, `sheet`, `approve` (writes under `refs/<machine>/` only with `--apply`).

Errors: invalid input throws `CaptureException` or a documented argument exception; a batch with no inputs returns exit code 3, never pass.

## Limits

The default limits are starting values, not validated: tolerance 8, 0.1 % of pixels over tolerance, largest region 64 px, mean difference 0.5. Percent and mean are rounded to 4 decimals, half up. Pixel masks are not supported; excluded zones are.

## Why not Graphics Test Framework

`com.unity.testframework.graphics` captures and compares inside the editor. It does not store per-machine references with a C4 record, build a local review sheet, or compare outside Unity. Use it for editor-only image tests; see `docs/capture-evaluation.md` for the per-requirement assessment.

## Security

See [docs/SECURITY.md](docs/SECURITY.md).
