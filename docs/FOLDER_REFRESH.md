# Folder refresh behavior

Folder browsing keeps its Windows query subscription and filesystem watcher for
the navigation session. Ordinary notifications must not recreate either watcher.
The watched query is enumerated once to activate Windows notifications. Later
scans use fresh, unsubscribed queries because Windows can return cached results
from the watched query before its change notification arrives.

Refresh requests are debounced and share one running task with at most one pending
scan. Navigation invalidates old scan results and filesystem watcher callbacks.
Subscriptions are released when leaving the page.

Enumeration builds a snapshot before applying changes. Unchanged file snapshots
reuse their existing wrappers and media; unchanged folders reuse their wrappers.
`SyncItems` updates only additions, removals and ordering, without resetting the
collection. Background scans keep the existing list visible rather than showing
a loading indicator. Folder captions can update without replacing their cards.

This addresses observable refresh churn, not proof that any particular Windows
notification source caused the original repeated refresh. Library-wide scans in
`LibraryCoordinator` are unchanged by this fix.

## Validation — 2026-12-01

- Five dispatcher/storage regression tests passed: unchanged identity and watcher
  reuse, immediate add/delete, concurrent request coalescing, no repeating scans
  after notifications stop, and navigation rejecting stale callbacks/results.
- `Build-LyricsPreview.ps1 -Test -Package`: 354 passed, zero failed.
- Additional serial full-suite run stalled at the existing
  `PlayAsync_MissingSelection_PreservesCurrentlyPlayingItem` test (14 completed,
  zero failed at that point) and was terminated after 120 seconds. This is not a
  passing serial run and does not resolve previously observed playback-test issues.
- Installed independent preview 1.0.0.8. UI Automation sampled Videos every 250 ms
  for 10 seconds: all eight visible item containers retained their runtime IDs.
- Adding a synthetic video appeared automatically; deleting it disappeared
  automatically. Both operations retained all original item containers. The test
  video was removed afterward. No existing media was edited.
- Pre-update LocalState backup: sibling directory
  `lyrics-validation/pre-folder-refresh-20261201-224201`; top-level file hashes
  were checked against the backup. Store installation was not targeted.

Build/test logs are in the sibling `lyrics-validation` directory:
`folder-refresh-tests.log`, `folder-refresh-build.log`, `folder-refresh-serial.log`.
The generated MSIX remains a local diagnostic artifact, not a distributable release.