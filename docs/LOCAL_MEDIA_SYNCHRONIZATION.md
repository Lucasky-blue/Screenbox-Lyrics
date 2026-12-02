# Local media synchronization

## Scope and ownership

- `ILocalMediaSyncService` probes explicit local locations and supplies disposable OS
  change subscriptions. It does not enumerate or import sibling files.
- Recent media owns its subscriptions while Home is displayed. Home reconciles on
  load and window activation. Deleted entries are removed from recent persistence;
  unavailable entries are hidden but their records remain available for recovery.
- Folder pages observe the active storage query and local directory, debounce changes
  for 500 ms, and re-enumerate on navigation/window activation. Navigation versions
  prevent an old enumeration from adding items to a different folder.
- Music/video libraries retain their existing change tracker and debounce pipeline.
  Changed files now invalidate derived metadata before loading it again; cache rows
  are saved even when the canonical media object references did not change.
  Each completed fetch also probes candidates independently of the search index.
  Missing files are removed from the cache; unavailable files (including a deleted
  parent directory) are hidden from the library but retained in the cache for recovery.
  Albums, artists and genres are rebuilt from visible songs. Local file/directory
  subscriptions and failed-playback messages request a debounced recheck. Music
  additionally rechecks on page load and window activation. Queues and saved playlists
  remain untouched. Probes run with concurrency four and a three-second caller timeout;
  this timeout does not cancel underlying OS I/O.
- The lyrics control observes the current media, same-name LRC, and manually selected
  LRC while loaded. Manual selection is retained for that ViewModel's lifetime, not
  persisted across process restarts.

## Safety and cache rules

- Absence is confirmed only when the immediate parent remains accessible. Missing
  ancestors, permission failures and device failures are treated conservatively as
  unavailable. Brokered WinRT access is tried when direct path access is unavailable.
- Change detection compares last-write time and length, not content hashes. A rewrite
  that preserves both is not guaranteed to be detected by reconciliation.
- Metadata invalidation preserves canonical object identity and playback flags,
  clears old tags/artwork, and rejects obsolete asynchronous metadata/thumbnail results.
- No disk media are deleted, no durable playlists are edited, and no active play queue
  is rebuilt or interrupted. A folder-origin playback queue remains a playback snapshot;
  reopening the folder/playing its shortcut resolves the current contents.
- Notifications are best-effort. Network shares, broker-only access and unavailable
  devices may not support watchers; navigation/window activation is the fallback.
  There is no periodic disk scanning. Recursive observation is limited to explicitly
  configured music/video library roots; recent files and folder pages retain shallow watches.

## Library discovery correction (1.0.0.11)

- Music startup, page load and activation enumerate without the Windows index or
  cached change-journal shortcut, recovering additions made while the app was closed.
- Both query and local notifications request the same debounced non-indexed scan;
  a later query notification can no longer downgrade a local change to a cache read.
- Library watches start before enumeration and remain alive across refreshes. They
  include previously empty nested folders. Library definition/settings changes
  rebuild subscriptions and trigger discovery. Queries are evaluated to arm notifications.
- No playlist schema or data changes. Large libraries incur a fresh enumeration on
  returning to Music; this intentionally favors correctness over the journal shortcut.
- Validation on 2026-12-02: Release/x64 unsigned package built successfully; all 13
  targeted LocalMediaSyncService, MusicPageViewModel and FolderViewPageViewModel tests
  passed. The deployed app discovered two previously uncached songs on startup without
  manual refresh. A generated WAV in a new three-level library subfolder automatically
  appeared in the SQLite cache and disappeared after deletion (6 -> 7 -> 6).
  Original media hashes were unchanged. This is not a full-suite or visual UI sign-off.

## Validation

The automated suite includes real file replacement/deletion, OS notifications for
addition/modification/rename/deletion, subscription disposal, sibling isolation,
recent-entry deletion after restart, changed-file metadata reload, simulated
unavailable/recovered storage, and obsolete asynchronous metadata rejection.

Packaged UI verification, real removable-device/permission transitions, and live
lyrics/artwork rendering still require manual validation. Automated service tests
are not evidence that those UI scenarios have passed.

## Playback of stale entries

Queue selection checks local availability before assigning a playback item to the
engine, including queue snapshots and next/previous navigation. The probe has a
five-second caller timeout; an underlying OS request may finish later but cannot
start playback. A selection version also rejects probes completed after a newer
selection or queue clear. Missing/unavailable entries produce the existing media
load error notification and remain in the queue/durable playlist. Selecting a bad
entry does not interrupt a different active track. Failed native-item construction
must not call Play. Queue clear detaches the player before releasing cached media
and brokered access tokens.

Regression tests cover deleted parent folders, preservation of other playback and
queue entries, stale probe completions, timeout on a pumped dispatcher, queue-snapshot
selection, failed playback-item creation, and detach-before-buffer-release ordering.
These guards cannot eliminate the race where a file disappears after a successful
probe, and do not establish the root cause of a native libvlccore access violation.