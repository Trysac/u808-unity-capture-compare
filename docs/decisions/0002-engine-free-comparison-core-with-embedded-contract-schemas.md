# Engine-free comparison core with embedded contract schemas

Status: accepted (generated, pending human review)

## Context

Unity captures must be compared per machine in CI without Unity, and the C4 and C5 contracts need validation. Only src/, tests/ and docs/ are writable, so schema files and a host project cannot be added.

## Decision

Implement PNG decoding, the three-measure comparison, reports, a small schema validator and the command logic (Cli.Run) in one netstandard-free library with no Unity reference; integer arithmetic with half-up rounding gives exact measures; schemas are embedded constants that the maintainer can replace by the originals.

## Consequences

The core is fully testable with dotnet test and deterministic. A host executable, the Unity package and .meta files must be added by a maintainer. The validator supports only the keywords the three schemas use.
