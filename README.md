# Screenbox Lyrics — source preview

**非官方歌词增强版 · 源码预览**，基于
[huynhsontung/Screenbox](https://github.com/huynhsontung/Screenbox)。
本分支由社区修改，不是原作者的产品。

- 本地 LRC 与 FLAC 内嵌时间轴歌词；同名、可访问的外置 LRC 优先。
- 静态封面与模糊背景、封面取色、双语歌词。
- 可选 Mirror 镜像音乐界面：自适应封面与歌词、简洁播放控件；底部播放栏同步封面强调色。Classic 仍为默认。
- 当前句平滑居中、明暗过渡、手动浏览后恢复跟随。
- 可保存的居左／居中／居右设置。
- 独立应用标识 `Screenbox.LocalLyrics`，不替换微软商店版。

**当前选择不签名，以可修改、可自行构建的源码预览形式分享。**
当前源码版本为 **1.0.0.14**：先显示文件和媒体库缓存，再补充详情与可用性校验；修复通过文件关联或选择器打开媒体时的授权访问检查。合入后核心与测试项目的 Debug/x64 构建通过，91 项针对性测试连续两轮通过；不代表完整测试套件或本次合并源码的安装包验证。详见 [1.0.0.14 修改记录](docs/RELEASE_NOTES_1.0.0.14.md)。未签名 MSIX 不是面向普通用户的双击安装包。
不要求申请证书或导入根证书。歌曲、歌词和个人专辑封面不随源码提供；
测试目录仅包含自制的色块视频与封面样例。

阅读：[歌词用法](docs/LOCAL_LYRICS.md) ·
[构建与发布状态](docs/LYRICS_PREVIEW.md) · [源码分享指南](docs/SOURCE_SHARING.md) ·
[修改记录](docs/LYRICS_CHANGES.md)。
源码沿用 [GPL v3](LICENSE)，保留[第三方声明](NOTICE.md)。

**Unofficial lyrics-enhanced edition · Source preview**, based on
[huynhsontung/Screenbox](https://github.com/huynhsontung/Screenbox).
This is a community-modified fork, not an official product from the original author.

- Local LRC files and timestamped lyrics embedded in FLAC files; an accessible external LRC file with the same base filename takes priority.
- Static cover art and blurred backgrounds, cover-based color extraction, and bilingual lyrics.
- Optional Mirror music presentation with responsive artwork/lyrics, minimal playback controls and artwork accents in the library playback bar. Classic remains the default.
- Smooth centering of the current lyric line, brightness transitions, and automatic follow resuming after manual browsing.
- Persistent left, center, and right alignment settings.
- A separate application identity, `Screenbox.LocalLyrics`, which does not replace the Microsoft Store version.

**This preview is distributed unsigned, as source code that you can modify and build yourself.** Version **1.0.0.14** displays files and cached library entries before metadata and availability checks finish, and fixes brokered-file playback validation. The merged core and test projects passed a Debug/x64 build and 91 targeted tests in two consecutive runs; this is not a full-suite or merged-app installation certification. See the [1.0.0.14 notes](docs/RELEASE_NOTES_1.0.0.14.md). An unsigned MSIX is not a double-click installer intended for general users. There is no requirement to obtain a signing certificate or import a root certificate. Songs, lyrics, and personal album artwork are not included in the source distribution; the test directory contains only self-created solid-color video and cover-image samples.

Read: [Lyrics usage](docs/LOCAL_LYRICS.md) · [Build and release status](docs/RELEASE.md) · [Source sharing guide](docs/SOURCE_SHARING.md) · [Modification history](docs/LYRICS_CHANGES.md).

The source remains licensed under GPL v3, with third-party notices preserved.

---

## Upstream Screenbox

The following overview, screenshots, Store links and sponsorship information describe
the **original upstream application**, not this Lyrics preview. Installing from the
Store or winget does not install these lyric enhancements.

<p align="center">
  <img width="128" align="center" src="Screenbox/Assets/StoreLogo.scale-400.png">
</p>
<h1 align="center">
  Screenbox
</h1>
<p align="center">
  The modern media player for Windows
</p>
<p align="center">
  <a href='https://apps.microsoft.com/detail/9NTSNMSVCB5L?cid=storebadge&mode=mini'>
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset="https://get.microsoft.com/images/en-us%20light.svg">
      <source media="(prefers-color-scheme: light)" srcset="https://get.microsoft.com/images/en-us%20dark.svg">
      <img alt="Store link" src="https://get.microsoft.com/images/en-us%20dark.svg" height="50px">
    </picture>
  </a>
</p>

Screenbox is a modern video player that cares about performance and ease of use on a wide range of device types. It features a beautiful, friendly user interface that is fast and lightweight. Screenbox is available on Windows 10 version 1903 and up, Windows 11, and Xbox consoles.

Screenbox is built on top of [LibVLCSharp](https://github.com/videolan/libvlcsharp) and the Universal Windows Platform (UWP).

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="/assets/images/docs/PC-HeroHomePage-Dark.png?raw=true">
  <source media="(prefers-color-scheme: light)" srcset="/assets/images/docs/PC-HeroHomePage-Light.png?raw=true">
  <img alt="Screenshot of the Screenbox home page." src="/assets/images/docs/PC-HeroHomePage-Dark.png?raw=true" width="1248">
</picture>

![Screenshot of the Screenbox video player](/assets/images/docs/PC-HeroPlayerPageVideo_Dark.png)

Some notable features:

- Fluent design user interface
- Gesture support for seeking and changing volume
- Window resize hotkeys (number row `1`-`4`)
- YouTube-inspired hotkey layout
- Picture-in-picture mode
- Save the video frame as an image
- Chromecast support
- Browse and play media over the network

And many more on the way!

## Install

The recommended way to install Screenbox is through the [Microsoft Store](https://www.microsoft.com/store/apps/9NTSNMSVCB5L). Installing through the store ensures the app stays up to date automatically. You don't need a Microsoft account to download apps from the store. The app can also be installed through winget using the following command.

```shell
winget install screenbox -s winget
```

## Contribute

Feel free to open an issue if you want to report a bug, give feedback, or ask a question. PRs are very welcome!

### For Contributors

- 📖 **[Contributing Guide](CONTRIBUTING.md)** - Complete guide for new contributors
- 🏗️ **[Project Structure](docs/PROJECT_STRUCTURE.md)** - Detailed codebase architecture overview

### Quick Start for Developers

1. **Prerequisites**: Visual Studio 2026 with UWP development workload
2. **Clone**: `git clone https://github.com/huynhsontung/Screenbox.git`
3. **Build**: Open `Screenbox.slnx` and build the solution (Ctrl+Shift+B)
4. **Run**: Set platform to x64 and start debugging (F5)

See the [Contributing Guide](CONTRIBUTING.md) for detailed setup instructions.

## Translation

[![Crowdin](https://badges.crowdin.net/screenbox/localized.svg)](https://crowdin.com/project/screenbox)

Help translate the app to your language on [Crowdin](https://crowdin.com/project/screenbox)! Crowdin offers an intuitive UX for you to get started and is the recommended tool for localization. Translations are automatically synced to GitHub and published in the next minor update.

You can also translate the app locally without Crowdin. The project source language is English, United States. All localizable source files are in the `Screenbox\Strings\en-US` directory. Localizable file types are `.resw` and `.md`.

Make sure you have your translations in the appropriate folder under the `Screenbox\Strings` directory. We use a [IETF language tag](https://www.venea.net/web/culture_code) to name the folder that contains resources for that language (e.g. `fr-FR` for French (France), `es-ES` for Spanish (Spain)). Files in these folders are translated copies of the original resource files in `Screenbox\Strings\en-US`.

A typical workflow for translating resources:

1. Fork and clone this repo.
1. Create a folder for your language under `Screenbox\Strings` if there isn't one already.
1. Copy over any missing files from the `en-US` folder. 
1. Translate the `.resw` and `.md` files in the directory.
1. Once you're done, commit your changes, push to GitHub, and make a pull request.
