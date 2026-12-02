# Mirror extension presentation (preview)

## Selection and scope

Settings > Player > Music presentation > Mirror extension (preview).
Classic remains the default, including for unknown persisted enum values.
The selection is persisted as `Player/MusicPresentationStyle` and applies immediately.
New resource strings are English source strings; translations follow the existing Crowdin workflow.

This changes artwork presentation only. It does not modify media, playlists,
lyric timestamps, discovery, or playback. High contrast and unavailable artwork
fall back to the existing presentation. Portrait/narrow windows retain a compact cover.

## Rendering and bounds

- Use a centered square crop, not AI/subject detection. Non-square artwork can be cropped.
- Decode the same crop for the clear and blurred layers; cap intermediate scaling at 2048 pixels per edge.
- Clear feathered bitmap: at most 768 x 768 BGRA (2.25 MiB of pixel data).
- Vertical feathering spans 32% at the top and 36% at the bottom, keeping the center
  opaque while softening the transition to the blurred background.
- Background sample: at most 64 x 64, reflected down and then right to at most 128 x 128.
- Blur the small reflected image once, then reuse the result. No continuous background animation.
- Feather and blur run off the UI thread; cancellation prevents obsolete work from being displayed.
- Only the current artwork is retained by the control. Unload clears the image references.
- Resizing changes layout rather than decoding/processing pixels again.
- Wide mirror layout derives type sizes and spacing from both available width and height.
  The square clear cover fits within the left half, centered between chrome-safe insets;
  duplicate title/artist text is hidden (including compact mirror layout), leaving
  identification in the existing title bar and the full right pane for lyrics. Compact
  breakpoints remain width < 720 DIPs or height > 1.25 times width.
- Light artwork uses dark text; dark artwork uses light text. The lyrics pane has no
  darkening or whitening wash: mirrored artwork retains its own brightness. The mirror
  layer's top/bottom player-chrome shade has also been removed. Title bar and playback
  controls follow the artwork light/dark classification instead; classic, unavailable
   artwork, high contrast and video retain their existing fallback behavior.
- Mirror playback reuses the existing seek control in the grid row below the buttons.
  Persistent elapsed/duration text is hidden. The seek thumb is transparent at rest,
  revealed on hover, pointer interaction or keyboard focus; its hit target and existing
  time tooltip are unchanged. Controls have responsive side gutters (normally 16–64 DIPs),
  and adaptive button collapse observes the inset layout width rather than the outer width.
  The inline volume slider and narrow-window volume flyout reuse the same thumb-reveal
  behavior, reverting to always-visible thumbs outside mirror styling. Volume values,
  tooltips, wheel handling and mute behavior remain unchanged.
  Progress and volume tracks/thumbs use a cover-derived accent, including hover/press
  and the narrow-window volume flyout. Local resource overrides are removed when leaving
  artwork-driven playback; no application-wide/system palette is modified. Light artwork
  uses a darkened cover hue, dark artwork a lightened hue. Disabled/error states retain
  semantic colors. Mixed artwork contrast still needs real-device visual acceptance.
- With Mirror selected, the library's bottom audio playback bar also uses artwork accents,
  while retaining its original layout, time labels and always-visible thumbs. Its accent
  variant follows the bar's actual application theme, not the cover brightness. Expanded
  mirror and the bar share an in-flight/weakly keyed palette cache and a 64px crop; changing
  the thumbnail invalidates the cache. Video, Classic, high contrast, missing artwork and
  the separate compact-overlay window use the system fallback. Navigation/list accents
  remain unchanged. Verify rapid track changes, theme switching and direct-to-bar playback.

The pixel sizes above are not total process/GPU memory measurements: original cover decoding,
temporary arrays, XAML surfaces and composition allocations also consume memory.

## Validation performed

- Visual Studio 2026 MSBuild: Release/x64 application build.
- Core tests: MirrorArtworkTests (6), SettingsContextTests (15), AlbumPaletteTests (13),
  LyricsMotionTests (12), MusicPresentationLayoutTests (18), all 64 passing after the
  minimal-controls correction. Pixel/geometry tests do not replace XAML visual acceptance.
- Static layout simulations with two local embedded covers, one light and one dark.
  These are not screenshots of the running UWP application and predate wash removal.

## Remaining acceptance checks

- Run the new build in an isolated test installation; do not overwrite an existing deployment automatically.
- Compare classic and mirror modes with missing/corrupt, transparent, non-square and EXIF-oriented covers.
- Rapid track/style changes, high contrast toggling, long titles, portrait layout and high DPI.
- Measure steady playback CPU/GPU and memory, plus artwork preparation latency.
- Confirm control/lyric contrast in the real UI, including light application theme,
  mixed-brightness artwork and theme reset when leaving the music presentation.
- Check seek drag/hover/focus, volume flyout and rapid artwork changes after the control
  relocation; verify system accent changes do not recolor active mirror sliders.
- Verify thumb reappearance and hiding after drag-outside/release, touch cancellation,
  keyboard focus, template reload and classic/video switching in the running app.
- Tune crop, feathering and blur against the user's reference. Text contrast over mixed
  artwork still requires visual checks; there is deliberately no lyrics-pane wash.

No deployment, release, version bump or performance guarantee is implied by the build/test results.