# Video covers

Local video artwork is selected in this order:

1. Valid embedded artwork (MP4/M4V/MOV `covr`, or named front-cover PNG/JPEG
   attachments in MKV/WebM).
2. A user-selected cover stored in the app's `LocalState/VideoCovers` directory.
3. A decoded frame at `TimeSpan.Zero`, using Windows MediaComposition with
   `VideoFramePrecision.NearestFrame`, with isolated LibVLC first-frame decoding
   as a fallback when Windows decoding fails. Shell thumbnails are deliberately not used:
   they may be taken from a different point in the video.

The media context menu exposes **Choose cover image…** and **Remove custom cover**.
Choosing an image for a video with valid embedded artwork shows an explanation
instead of silently saving an image that cannot be displayed. Canceling the picker
does nothing. Invalid images show an error and leave any previous cover intact.
Selecting a replacement or removing a cover invalidates the in-memory artwork and
rejects old in-flight thumbnail results without changing metadata/playback state.

## Storage and boundaries

`IVideoCoverProvider` owns container reads, image validation, normalization, and
Windows decoding and the LibVLC fallback. `VideoCoverService` owns precedence. Music
continues to use the existing thumbnail path. The fallback creates its own silent,
software-decoding engine; it never manipulates the application's playback session.
Fallback requests are serialized, return a copied first-frame pixel buffer, and stop
the dedicated player off the native callback thread before releasing its buffers.
Output dimensions use container metadata rather than codec-padded dimensions.
Media source identities and brokered file tokens are preserved.

Custom images are decoded and resized to at most 1280 pixels, then saved atomically
as PNGs. Names use SHA-256 of the case-insensitive canonical location. These are
durable user choices, **not rebuildable library/thumbnail caches**. Back them up with
application user data; library cache recovery must not remove them. The original
image may be moved/deleted after selection. Neither source images nor media files
are modified. Renaming/moving a video to another path requires choosing its cover
again. Removing a custom cover affects only the application-owned copy.

## Limits

Embedded artwork support is intentionally bounded: image payloads <=20 MiB,
decoded images <=64 million pixels, bounded container traversal. Other container
artwork conventions and unknown-size Matroska clusters are not fully supported.
If Windows decoding fails, the bundled LibVLC decoder is tried. If both fail, or
the fallback cannot obtain nonzero video dimensions, the placeholder remains and a
custom cover can still be chosen. Windows and LibVLC attempts each have a separate
10-second cancellation budget; the latter starts after admission to the serialized
decoder gate. This is not a guaranteed total wall-clock deadline: queueing, file
resolution/opening and native shutdown may take additional time. No arbitrary shell thumbnail,
network artwork, or later non-black frame is substituted. A black first frame
therefore produces a black cover, as requested.

Tests include synthetic red-then-blue videos with yellow embedded artwork, pixel
checks for both priorities, corrupt-cover fallback, original-image deletion,
reopening durable storage, atomic replacement cancellation, and container bounds.
Installed picker interaction and rendered thumbnails were also checked as described below.

## Latest HEVC validation (2026-12-01, preview 1.0.0.9)

- The two real user videos were HEVC Main, 2560x1600. Windows extraction failed
  with `0xC00D5212` (no suitable decoder). Earlier H.264-only samples did not cover
  this case. The synthetic HEVC regression failed before the fallback was added.
- VS 2026 MSBuild compiled the tests and local diagnostic package. The full suite
  ran with package identity: **357 passed, zero failed/skipped**, including eight
  provider cases covering HEVC first-frame pixels, concurrent requests/aspect ratio,
  pre-cancellation followed by a successful request, and existing cover precedence.
- LibVLC.UWP uses package-aware native loading. Running these HEVC integration
  tests as a plain unpackaged executable fails with loader error 15700; this is not
  a passing test configuration. The validated run used
  `Invoke-CommandInDesktopPackage` with the installed local preview's family name
  `Screenbox.LocalLyrics_j04zw1hcd1w62` and app ID `App`. Resolve the runner's absolute
  path from the source root and
  `Screenbox.Core.Tests/bin/x64/Debug/net11.0-windows10.0.26100.0/Screenbox.Core.Tests.exe`.
- Installed preview **1.0.0.9** displayed both real videos' game frames on Home and
  Videos. Screenshots were visually inspected. Videos retained all eight visible
  container runtime IDs during a 10-second check. This check does not cover every
  codec, rotated video, or a simultaneous active playback session.
- Both original video SHA-256 hashes remained unchanged. No custom covers were
  substituted to hide the decoding problem. The Store installation remains 0.24.0.0.
- Evidence is retained locally outside the source archive in `lyrics-validation`.
  Screenshots: `hevc-home.png`, `hevc-videos.png`. Full report:
  `hevc-full-fixed-tests\Screenbox.Core.Tests-windows-net11.0.tunit-report.json`.
  Pre-update backup: `pre-hevc-covers-20261201-233114` (LocalState recursively
  hash-checked before deployment). The package remains local diagnostic-only.
- This passing run does not establish that the previously intermittent playback
  regressions or the serial-run hang documented in `FOLDER_REFRESH.md` are fixed.

## Historical validation (2026-12-01, preview 1.0.0.7)

- `Build-LyricsPreview.ps1 -Test -Package`: 349 passed, zero failed/skipped.
- MP4 and MKV embedded-artwork fixtures, custom-cover persistence and removal,
  corrupt-image fallback, and exact time-zero frame pixel checks passed.
- Installed as independent `Screenbox.LocalLyrics` preview 1.0.0.7; UI Automation
  confirmed Home and Videos navigation after launch. No new UI error log was written.
- Follow-up installed UI checks passed: red first-frame thumbnail, yellow embedded
  thumbnail, selection through the real file picker, immediate yellow custom-cover
  refresh, persistence after deleting the selected image and restarting the process,
  removal restoring red, and picker cancellation leaving red unchanged. Choosing a
  cover on the embedded-artwork sample displayed the priority explanation.
- Screenshots are in the sibling `lyrics-validation` directory as `cover-ui-*.png`.
  Synthetic videos were placed in a dedicated Videos subfolder; their SHA-256 hashes
  remained identical to the repository fixtures. Temporary videos, selected-image
  copy, and saved custom test cover were removed after validation.
- Follow-up full-suite run after VS 2026 MSBuild: **348 passed, 1 failed**, also
  reproduced before rebuilding. `PlayAsync_DeletedFolder_DoesNotPlayOrRemoveQueueEntries`
  fails because `Media.IsAvailable` stays true (the preceding no-play and retained-queue
  assertions pass). The test also fails in isolation; its cause remains unresolved.
  The five `VideoCoverProviderTests` pass in isolation. The earlier 349-pass result
  is historical, not the current regression status.
- This does not close the earlier Music add/delete watcher verification. No new
  package was deployed during this follow-up; installed preview remains 1.0.0.7.
- LocalState (including SQLite database/WAL) was backed up before registration.
  Settings/settings.dat was locked and could not be copied; registration retains
  existing app data. The Store application was not targeted.