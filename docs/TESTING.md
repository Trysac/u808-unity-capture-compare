# Testing

## Running

```sh
dotnet test Library.sln
```

## Test files

Tests live in `tests/`, namespace `Trysac.UnityCaptureCompare.Tests`:

- `ImageComparerTests.cs`: comparison measures and verdicts on generated image pairs.
- `PngCodecTests.cs`: PNG decoding and encoding, including limits.
- `CliTests.cs`: `Cli.Run` commands, usage errors and exit codes.
- `CaptureSessionTests.cs`: capture session behaviour through the backend interfaces.
- `ContractTests.cs`: C4 and C5 record shapes and validation.
- `LiteralsTests.cs`: fixed literal values used by the library.
- `TestSupport.cs`: shared helpers for generating fixtures.

## Coverage and policy

- Coverage is measured with coverlet; the target in the specification is 85 % line coverage. The gate script `scripts/Check` is not present in this repository snapshot, so the threshold is not enforced here.
- Tests exercise the public API and assert returned values and thrown exceptions.
- Tests are deterministic: no network, no wall clock.

## Not covered

- CI does not run Unity. The EditMode tests in `unity/Tests/Editor` are run by hand, with a graphics
  device and with `com.unity.ugui` installed for the text test.
- URP, HDRP, play mode and built players were not tried.
- No test launches a separate host process.

## Result in Unity (2027-01-01)

Unity 6000.3.27f1, Windows, built-in render pipeline, 10 of 10 EditMode tests passed with the default
limits:

| Case | Percent | Region (px) | Mean | Verdict |
|---|---|---|---|---|
| Ten captures of the same scene | 0 | 0 | 0 | pass |
| Light lowered 5 % | within limit | within limit | 2.5001 | fail |
| Small object removed | 0.0959 | 221 | 0.0761 | fail |
| Text changed | 0.1159 | 267 | 0.1879 | fail |

`CaptureCommand.Run` was also run twice in batch mode on another scene: the default captures were
byte-identical, the command line tool passed them and failed a cube scaled by 5 %, and `-nographics`
ended with exit code 3.
