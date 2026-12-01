# Local synchronized lyrics

The expanded audio player displays a virtualized lyric panel. The compact/minimized
player and video playback retain their original layouts.

## Usage

- Put `Song.lrc` next to `Song.mp3` (the same base filename).
- Expand the audio player to see the lyrics.
- In **Settings → Player → Lyrics alignment**, choose **Center**, **Left**, or
  **Right**. Center is the default. The choice is saved and applies to lyric text
  (including translations and recycled list items), not the album artwork layout.
- If Windows grants access only to the audio file, use **Open lyrics…** to select
  the LRC explicitly. Manual selection applies to the current track only.
- Lyrics follow the actual playback position, including seeking, replay and speed changes.
- Following centers the active row with a 560 ms cubic ease-out and a 320 ms
  opacity transition. Leading/trailing space allows the first/last rows to center.
  Wheel, pointer and navigation-key interaction suspends following for four seconds;
  touch manipulation waits until completion before starting that timeout.
  System-disabled animations and high contrast use immediate positioning.
  Large seeks may first realize a virtualized row; bounded follow-up corrections
  account for variable-height text without realizing the whole document.
- Native FLAC files can carry timed LRC text in `LYRICS` or `UNSYNCEDLYRICS`
  Vorbis comments. With no accessible same-name LRC, these tags are read automatically;
  `LYRICS` takes precedence. Embedded artwork is read through the existing thumbnail service.
- Online lookup, embedded lyrics in other containers and word-by-word karaoke are not implemented.

## Formats

Supports `[mm:ss]`, `[mm:ss.f]`, `[mm:ss.ff]`, `[mm:ss.fff]`, the common colon
fraction variant, multiple timestamps on one line, and global `[offset:milliseconds]`.
A positive offset advances lyrics relative to audio. Duplicate timestamps are combined
in source order so translations are displayed together. Blank timed lines clear the
lyric during instrumental breaks. Metadata and malformed lines are ignored.

UTF-8 and BOM-tagged Unicode are supported, with GB18030 fallback for legacy Chinese
files. Files are limited to 1 MiB and 20,000 timed entries. Plain untimed text is not
automatically assigned timestamps. Empty/invalid files and inaccessible paths never
interrupt audio playback.

## Implementation

- `LrcDocument`: pure parsing and binary-search timestamp lookup.
- `FlacLyricsReader`: bounded metadata-only reads with cancellation, UTF-8 decoding,
  and no audio decoding. Malformed embedded metadata never interrupts playback.
- `ILyricsService`: stateless discovery/decoding, using existing `IFilesService` access.
- `LyricsViewModel`: cancellation and latest-request guards, player event subscription,
  UI-thread position updates and explicit lifecycle cleanup.
- `LyricsControl`: virtualization, active-line styling and scroll-into-view.

The local build uses the independent package identity `Screenbox.LocalLyrics`, publisher
`CN=Screenbox Local Lyrics`, and display name **Screenbox Lyrics**. It does not replace
the Store package or migrate its settings. New resource strings are added to en-US
only, following the project's translation policy.