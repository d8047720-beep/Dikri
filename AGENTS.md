# Dikri project instructions

## GitHub synchronization

The user explicitly authorizes ongoing publication of Dikri source changes to
the private repository `d8047720-beep/Dikri`.

- After each completed change, run the relevant checks, review the exact diff,
  commit the source changes, and immediately push the current working branch.
- Ordinary commits and pushes do not require another confirmation.
- Check the remote branch before pushing and preserve other contributors' work.
  Do not force-push or merge into another branch without an explicit request.
- Verify that the remote branch points to the published commit. If publication
  fails, keep the local commit and clearly report that it has not been uploaded.
- Keep API keys, access tokens, credentials, personal conversations, usage
  exports, WebView profiles, local configuration, builds, backups, and device
  paths out of commits. Never stage ignored runtime data or the whole parent
  application directory.

## Validation

The application source is in `src/Dikri`. Use the checks relevant to the change:
`tools/PortableChecks/PortableChecks.csproj` for filesystem and bounded-output
logic, and `tests/Checks.csproj` for Windows integration scenarios. Live API
checks are separate; report skipped checks accurately.
