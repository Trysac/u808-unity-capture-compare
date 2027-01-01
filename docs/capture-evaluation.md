# Capture evaluation: com.unity.testframework.graphics

This note records, per capture requirement, whether the Unity Graphics Test Framework
(`com.unity.testframework.graphics`, pre-release) covers it and why own capture is written where it
does not. It is based on the package's public description (it captures and compares images inside the
editor); the package was **not** installed or run while writing this library, so re-check each row
against the version you use before relying on it.

| Requirement | Covered by `com.unity.testframework.graphics`? | Decision |
|---|---|---|
| Capture a camera or the game view inside the editor and compare it with a reference image | Yes, this is its purpose | Use the package for editor-only image tests. |
| Fixed scene, camera and state from a list, with the state set through a game interface (`ICaptureState`) | Partly: tests script their own setup | Own capture: `CaptureSession` takes a list and calls `ICaptureState.Apply`, so one list drives every run. |
| Wait for assets and shaders, fix seed, time, resolution and quality profile | Not documented as a single step | Own capture: `ICaptureBackend.Prepare` and `WaitForReady` make these explicit and recorded in the C4 record. |
| Freeze animations, particles, temporal anti-aliasing and auto exposure, or declare them | No | Own capture: `Freeze` returns what could not be frozen; it goes to `declared_dynamic` in the side file. |
| Include or exclude overlay UI and record which | Not recorded | Own capture: the side file records `ui_layer`; the default includes the overlay UI. |
| A machine-readable capture record (`c4-capture.v1`) with hash | No | Own capture writes it and validates it against the schema. |
| References per machine, because the same scene differs between graphics cards | No per-machine layout | Own layout: `refs/<machine>/`. |
| Compare outside Unity, in CI without a GPU | No, it runs inside the editor | Own `compare` command on PNG files, no UnityEngine reference. |
| Three measures (percent over tolerance, largest 8-connected region, mean difference) with limits and a `capture-diff.v1` record | Different metric model | Own comparison, identical to the sibling tool `u802`. |
| Local review sheet with before, after and difference | No | Own `sheet` command. |
| Approval by a person, recorded with `approved_by` and `approved_at` | No | Own `approve --apply`; nothing else creates or replaces a reference. |

Use the Graphics Test Framework for tests that only need to run in the editor. Use this tool when the
same captures must be compared per machine, reviewed from a file and checked in CI without Unity.
