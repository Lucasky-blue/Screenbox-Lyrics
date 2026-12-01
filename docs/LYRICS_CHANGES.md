# Lyrics preview modification notice

Modified on **2026-12-01–2026-12-02**. This is an unofficial modified version of Screenbox.
Original copyright and license notices remain in force; modifications are distributed
under the project's GPL v3 license. Third-party terms remain in `NOTICE.md`.

## Provenance

Upstream: https://github.com/huynhsontung/Screenbox

The original downloaded source ZIP identifies commit
`9b1cb24fb87414984224faee140dbcc4c0926c87` in its archive comment.
The working directory was extracted from that archive, not originally cloned.
Restore history from that exact upstream commit before the first public push;
do not represent a newly imported snapshot as the original Git history.

## Functional changes

- Added local LRC parsing, timed-line models, lyric services and view models;
  registered the service in `Screenbox.Core/Common/ServiceHelpers.cs`.
- Added metadata-only FLAC embedded lyric reading and same-name external LRC priority.
- Added `LyricsControl` and `MusicPresentation` controls, and changed the expanded
  audio layout in `Screenbox/Pages/PlayerPage.xaml` and its code-behind.
- Added static blurred artwork, palette extraction and smooth centered following.
- Added persisted alignment via `LyricsAlignmentOption`, `PlayerSettingsContext`,
  `SettingsPageViewModel`, `SettingsPage.xaml` and en-US resource strings.
- Added parser, FLAC, palette and motion tests; extended settings and service tests.
- Changed `Screenbox/Package.appxmanifest` to an independent, unofficial identity.

## Publication preparation

- Added preview documentation, build/test script and private-file ignore rules.
- Marked the upstream README section and retained upstream attribution.
- Guarded upstream binary publication and translation workflows against fork execution.
- No music, album artwork, personal validation screenshots or local deployment
  artifacts are included in the intended source publication.

## Cover, refresh and packaging follow-up

- Added isolated LibVLC first-frame fallback when Windows cannot decode HEVC covers.
- Changed folder refresh to preserve item identities and coalesce requests while
  ignoring stale navigation results.
- Fixed application packaging-property propagation to project references; Release
  packaging no longer skips reference builds. Added PRI/XBF payload validation.
- Prepared unsigned Release/x64 candidate 1.0.0.10; it is not install/upgrade certified.
- Chose source-first sharing without signing, certificate enrollment or trust changes.
  Source archives exclude local caches, private media and validation evidence.

See `LYRICS_PREVIEW.md`, `RELEASE.md` and `SOURCE_SHARING.md` for validation limits.