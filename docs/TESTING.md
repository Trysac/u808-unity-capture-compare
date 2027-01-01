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

- No test runs inside the Unity editor or in play mode; no Unity package exists in this repository.
- No test launches a separate host process.
