# 0003. Own Unity capture next to the Graphics Test Framework

- Status: accepted
- Date: 2027-01-01

## Context

The official package was checked on 2026-12-31 before this tool was written.

### Already offered
- Graphics Test Framework captures camera, render texture, editor window or shader output, compares with a reference image, fails on difference, and reviews results in a window (version 9.0.0-pre.43, a pre-release).

### Left to build
- C4 capture and diff records, per-machine references, `not_measured` without reference, HTML sheet, comparison outside Unity shared with u802.
- Reduction: evaluate the Graphics Test Framework for the Unity capture before writing one.

### Not verified
- Reference storage per platform and the approval flow were not found in the pages opened; overlay UI capture is not confirmed.

### Sources
- https://docs.unity3d.com/Packages/com.unity.testframework.graphics@9.0/manual/index.html
- https://docs.unity3d.com/Packages/com.unity.testframework.graphics@9.0/manual/test-authoring/graphics-tests-introduction.html

## Decision

Keep the comparison outside Unity and write a small editor capture, because the capture record, the
references per machine and the declared moving parts are needed and were not found in the package. The
requirement table is in [capture-evaluation.md](../capture-evaluation.md).

## Consequences

The capture code depends on editor APIs and must be rerun by hand on each Unity version. Projects that
only need image tests inside the editor should use the official package.
