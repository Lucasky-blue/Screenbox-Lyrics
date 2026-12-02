# 1.0.0.12 — Mirror 音乐界面源码预览

本版本为非官方修改版的 **GitHub Pre-release，仅分发源码，不含安装包**。

## 更新内容

- 新增可保存的 Mirror 音乐展示选项，Classic 保持默认；音乐和视频共享播放状态，分别呈现。
- 镜像封面背景、中心清晰的渐隐封面，以及随窗口宽高变化的封面、歌词字号与间距。
- 移除镜像界面的歌词区域遮罩、上下阴影和重复标题／歌手文字，保留标题栏信息。
- 镜像播放界面将进度条放在按钮下方，隐藏常驻时间；进度和音量 handle 在悬停、拖动或键盘聚焦时显示。
- 功能区增加自适应留白，窄窗口按实际可用宽度收起按钮。
- 进度与音量控件随封面取色，包括悬停／按下状态和音量弹出框。
- 音乐库底部播放栏共享封面强调色，但保留原布局、时间和常显 handle；音乐列表与侧栏配色不变。
- 缺失封面、高对比度、Classic、视频及独立紧凑浮窗保留系统配色回退。

## 验证与限制

- Visual Studio 2026 MSBuild：Release/x64 构建通过，仍有既有翻译等警告。
- 64 项针对性测试通过：布局 18、镜像图像 6、设置 15、取色 13、歌词运动 12。
- 已在独立本地预览中迭代；不宣称完整套件、全部 UI 交互、干净系统安装或升级验收通过。
- 最新底部栏取色、快速切歌、主题切换、混合明暗封面对比度及性能仍需进一步实机验收。
- 本次不修改数据库结构，不签名、不发布安装包、不更新商店版本。

## 下载与构建

- `Screenbox-Lyrics-source-1.0.0.12-no-signing.zip`：源码快照。
- `.zip.sha256`：源码 ZIP 校验值。
- `.zip.files.json`：逐文件大小及 SHA-256 清单。

解压到短路径，按 `docs/SOURCE_SHARING.md` 构建。需要 Visual Studio 2026、.NET SDK 11、
Windows SDK 10.0.26100.0 及 UWP/C++ 工具链。源码包不是安装程序；不含个人媒体、
应用数据库、凭据或依赖二进制。保留 GPL v3、上游版权与第三方声明。

## English summary

Optional responsive Mirror music presentation with feathered artwork, uncluttered lyrics,
minimal playback controls and artwork-derived progress/volume accents. The library playback
bar shares cached artwork colors without changing its layout. Classic remains the default.
Release/x64 built successfully and 64 targeted tests passed. This is a source-only pre-release,
not a signed installer or full-suite/UI/performance certification. See the validation limits above.