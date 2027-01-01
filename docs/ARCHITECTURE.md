# Architecture

`Trysac.UnityCaptureCompare` is an engine-free .NET library with a command entry point (`Cli.Run`).
The core has no UnityEngine reference. `cli/` is the executable. The editor package in `unity/`
implements `ICaptureBackend` (`EditorCaptureBackend`), reads the capture list (`CaptureRequest`) and
runs in batch mode (`CaptureCommand`); the game supplies `ICaptureState`. The package uses the core as
a compiled plugin, built with `dotnet publish` and not committed.

## Parts

| File | Role |
|---|---|
| `PngCodec.cs` | Reads and writes 8-bit non-interlaced PNG with size and pixel limits. |
| `ImageComparer.cs` | Pixel difference (largest channel), percent over tolerance, largest 8-connected region, mean difference; integer math rounded half up to 4 decimals. |
| `LimitsFile.cs` | Limits file; a missing limit stays null and is reported as `no-limit`. |
| `Schemas.cs`, `SchemaValidator.cs` | The C4 `capture.v1`, `capture-diff.v1` and C5 `tool-report.v1` schemas and a small validator for the subset they use. |
| `Reports.cs` | Builds and validates the diff record and the tool report. |
| `Capture.cs` | `CaptureSession`: waits, freezes, records, writes PNG, C4 record and side file. |
| `Cli.cs` | `compare`, `sheet`, `approve`; exit codes 0, 1, 2, 3 (over a batch 2, then 3, then 1). |

## Rules

- Nothing is modified without `--apply`; only `approve --apply` writes under `refs/<machine>/`.
- Paths are relative to `--root`; outputs never contain absolute paths.
- Approver, `ui_layer`, `declared_dynamic` and machine live in side files, never in the C4 record.
- The schemas are embedded in `Schemas.cs`, not shipped as separate files.
