# Security notes

## Threat model

`Trysac.UnityCaptureCompare` is a library with file reads and writes but no network access. The main risks are:

- **Supply chain**: a compromised NuGet package, SDK or CI action. Defended: base class library only, no third-party dependency in the library; packages pinned with lock files restored in locked mode; vulnerability scanning of the lock files; actions pinned by commit SHA; the SDK pinned in `global.json`. Not defended here: the lock files and CI wiring are not verified in this repository snapshot.
- **Leaked secrets**: tokens committed by mistake. Defended by `gitleaks` in the gates and in CI, and by git-ignoring `.env` files. No secret is needed or stored by the tool.
- **Unsafe output**: absolute local paths or personal data in reports. Defended: paths are relative to `--root`; reports contain no absolute paths.
- **Untrusted input**: hostile PNG files or limits files. Defended: 8-bit non-interlaced PNG only, size and pixel limits in the codec, JSON checked against the embedded schemas, explicit exceptions (`CaptureException`, `InvalidDataException`). Not defended: memory use within the configured limits is not separately bounded.
- **Unintended writes**: references or sources overwritten. Defended: nothing is modified without `--apply`; only `approve --apply` writes under `refs/<machine>/`; no command deletes assets, scenes or save files (the only delete is of a stale `diff.png` and `capture-diff.json` in an output folder when the sizes differ).

## Not defended

- Trust in the Unity side: the capture backend decides what is rendered and is not verified.
- Reference integrity: a reference is trusted once approved; the side file records the approver but is not signed.

## Publishing

Releases are git tags; publishing to nuget.org needs an account and an API key, which are never stored in the repository.

To report a vulnerability, see [SECURITY.md](../SECURITY.md).
