# Engine evidence, 2027-01-01

- Level: **L2**
- Engine: Unity 6000.3.27f1, built-in render pipeline
- System: Windows 11
- Tool commit: `1baed680`, or the last commit before it for the cases run earlier that day

The level holds only for this engine and version.

| Case | Expected | Observed |
|---|---|---|
| Ten consecutive captures of the same scene, each from a new Unity process | every comparison passes | 10 of 10 pass with difference 0; the ten files are byte-identical |
| Light 5 % weaker | fail | reported |
| Small object removed | fail | reported |
| Text changed | fail | reported |
| EditMode tests of the package | pass | 10 of 10 |

## Reports

Reports written by the tool in these runs:

- [ten-captures-01.report.json](ten-captures-01.report.json)
- [ten-captures-10.report.json](ten-captures-10.report.json)

## Limits

- The scene is still and generated. Scenes with moving clouds, auto exposure or noise were not tried here.
- All captures come from one computer. References are per machine.
- The core library must be published into `unity/Editor/Plugins` first, as the README says. Without it the package does not compile.
