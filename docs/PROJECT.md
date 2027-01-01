# Project record

## Objective

Provide a Unity editor package that captures fixed Unity scenes, cameras and states, and an engine-free .NET command and library that compares them with per-machine references, builds a local review sheet and leaves approval to a person.

## Scope

- In scope: capture records validated against C4 `capture.v1`; pixel comparison with three measures and configurable limits; comparison records validated against C4 `capture-diff.v1`; a local HTML review sheet; approval that writes a reference only with `--apply`; the public API documented in [README.md](../README.md).
- Out of scope: approving a visual change automatically; video; pixel masks; running Unity in CI; any dependency beyond the base class library.

## Timeline

| Date | Event                                                 |
| ---- | ----------------------------------------------------- |
| 2027 | Repository created from the factory utility template. |

## Effort metrics

Measured values only; a value that has not been measured stays "pending measurement".

| Metric                  | Value               |
| ----------------------- | ------------------- |
| Tokens (input / output) | 1142427 / 116956    |
| Hours (human)           | pending measurement |
| Cost (USD)              | 1.2645              |
