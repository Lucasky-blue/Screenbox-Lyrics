# Synthetic video cover fixtures

Generated locally using FFmpeg; no third-party media. `first-red.mp4` contains one
second of red frames followed by one second of blue frames (320x240, 30fps, H.264 baseline).
`cover.png` is solid yellow (32x32). `embedded.mp4` embeds it as an attached picture
(`covr`); `embedded.mkv` attaches it with filename `cover.png`, MIME `image/png`.
Provider tests compare decoded pixels, not just stream existence, to distinguish
artwork from time-zero and later video frames. FFmpeg is not required to run tests.

`first-red-hevc.mp4` is the same red-then-blue sequence encoded with HEVC to cover
machines without the Windows HEVC extension. It was generated from `first-red.mp4`
using `-c:v libx265 -x265-params log-level=error:pools=1 -tag:v hvc1`.
Tests assert red first-frame pixels and 64x48 output dimensions, not codec-padded
dimensions. The LibVLC.UWP fallback integration tests require Windows package
identity; see the HEVC validation section in
[VIDEO_COVERS.md](../../../docs/VIDEO_COVERS.md).