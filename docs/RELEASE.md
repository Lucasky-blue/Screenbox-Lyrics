# Screenbox Lyrics：公开发布准备

## 当前源码预览：1.0.0.14（2026-12-12）

- 渐进显示文件和媒体库缓存，详情读取最多四项并发；保留最终可用性校验。
- 修复 brokered `StorageFile` 播放前检查，保留已有 Mirror 界面和递归监听功能。
- 合并后的核心与测试项目 Debug/x64 构建通过，91 项针对性测试连续两轮通过。
- 本次仅更新源码，不上传安装包、个人媒体或本机验证日志；不声称全套测试或合并后的安装验证通过。
- 变更与复现命令见 [RELEASE_NOTES_1.0.0.14.md](RELEASE_NOTES_1.0.0.14.md)。

## 历史源码预览：1.0.0.12（2026-12-03）

- 目标为 `Lucasky-blue/Screenbox-Lyrics` 的 `v1.0.0.12-lyrics-preview`，仅源码预览，不含安装包。
- 新增可选 Mirror 音乐界面；Classic 仍为默认。镜像封面、歌词和播放控件自适应，
  进度与音量使用封面强调色，音乐库底部播放栏共享取色结果。
- Release/x64 构建成功，64 项针对性测试通过；不代表完整测试套件、最终 AOT 安装包、
  干净系统安装或升级验证。界面验收、对比度与性能边界见 `MIRROR_PRESENTATION_PREVIEW.md`。
- 本轮不签名、不导入证书、不修改系统信任，不分发依赖二进制，不覆盖原版或商店安装。
- 发布资产为源码 ZIP、SHA-256 与逐文件哈希清单；构建方法见 `SOURCE_SHARING.md`。

## 历史打包准备记录（2026-12-02，以下不是 1.0.0.12 验证结果）

用户已决定**不签名**。当前目标改为分享可修改、可自行构建的源码，
不申请证书、不配置签名服务、不修改系统信任设置。参见 [SOURCE_SHARING.md](SOURCE_SHARING.md)。
**1.0.0.10 是未签名的 x64 Release 候选包，不是已批准发布的安装包。**
没有上传、签名、导入证书、改变系统信任或覆盖现有安装。

本次修改仅涉及打包、版本、检查脚本和文档：

- 应用的 `GenerateAppxPackageOnBuild` 不再传播到引用类库，消除 NuGet Pack/Build 循环。
- 打包时保留项目引用构建，不再使用 `BuildProjectReferences=false` 绕过资源收集。
- 将 `LICENSE`、`NOTICE.md` 放入 MSIX；补充 GPL 版原生 LibVLC 的来源说明。
- Release 使用现有 Native AOT 配置；没有删除解码插件来缩小体积。
- 候选版本高于本机预览版 1.0.0.9，但这不代表升级兼容性已经通过测试。

## 构建与包检查

要求 VS 2026 MSBuild、.NET SDK 11、Windows SDK/UWP/C++ 工具链。
在 PowerShell 中设 `$root` 为源码目录的绝对路径，然后运行：

```powershell
& (Join-Path $root 'scripts\Build-LyricsPreview.ps1') -Configuration Release -Package
```

使用 `scripts/Test-ReleasePackage.ps1` 检查生成的实际 MSIX，参数均使用绝对路径：

- `PackagePath`：生成的 `Screenbox_1.0.0.10_x64.msix`。
- `OutputDirectory`：一个尚不存在的检查结果目录。
- `MakePriPath`：Windows SDK 的 x64 `makepri.exe`。

脚本检查包身份、版本、x64 架构、关键原生库、许可证、意外调试/测试/密钥文件，
以及随包提供的框架依赖名称、Publisher、架构和最低版本。
它从 MSIX 提取 PRI，用 MakePRI 检查源码中每个 XAML 对应的编译资源；
接受嵌入 PRI 的 XBF，也检查 Path 类型引用的 XBF 是否实际存在。
**Release 中没有独立 `.xbf` 文件不等于资源缺失。**
结果写入 `package-report.json`，并附带 SHA-256。签名后须重新生成校验值与检查报告。
检查脚本不安装软件，也不验证运行行为或签名可信度。

不要使用旧 `Export-InstallKit.ps1` 直接导出此候选包：它寻找最新输出目录，
且只支持可选复制 `.msixbundle`，可能漏掉本次单架构 `.msix`。

## 本次验证

- VS 2026 Release/x64 构建及 Native AOT 打包成功，无需安装后补文件。
- 实际 MSIX：55,918,795 字节（55.92 MB / 53.33 MiB）。
- 包内未压缩内容合计：122,168,249 字节（116.51 MiB）；
  这不是安装后的磁盘占用测量，不含共享框架或用户数据。
- 671 个 ZIP 条目、15 个 PRI、71 个源码 XAML 的资源检查通过。
- 有匹配的 `Microsoft.UI.Xaml.2.8` 和 `Microsoft.VCLibs.140.00` x64 依赖包。
- 包内无 PDB、测试程序集、HEVC 测试视频或已检查扩展名的私钥文件。
- 仍有翻译资源警告，以及 SharpGen.Runtime/SharpDX 的 IL2104 裁剪警告；
  不能声称零警告或 AOT 运行验证已完成。
- 上一轮应用包身份下的功能测试为 357 通过、0 失败、0 跳过。
  这是之前 Debug 测试记录，**不是本次 Release/AOT 包的运行测试**。
  先前播放测试失败和串行套件挂起的历史记录仍保留，不声称已经定位修复。
  用户已验收封面和刷新问题，不要求为本次打包准备重复验收。

`Build-LyricsPreview.ps1 -Test` 直接运行测试进程，不赋予包身份。
HEVC/LibVLC 集成测试需在兼容的已安装应用包身份下运行，否则可能返回加载错误 15700。
完整验证应使用 `Invoke-CommandInDesktopPackage`，不能把未打包运行当作完整通过。

## 签名路线（已停用，仅保留技术参考）

以下不是当前待办，不要求使用者提供证书；只有未来自行改变发布方式时才适用。

当前候选身份是 `Screenbox.LocalLyrics` / `CN=Screenbox Local Lyrics`。
正式代码签名证书的 Subject 必须与 MSIX Publisher 匹配。

1. 提供公开 `.cer` 的绝对路径，或已安装证书的指纹/Subject，先核对身份。
   不把 PFX、私钥、密码、硬件令牌 PIN 或云签名凭据发送到聊天、仓库或 Release。
2. 若正式证书 Subject 不同，应修改 manifest Publisher，并更新构建脚本的身份保护，
   重新构建；不能通过伪造证书 Subject 解决。
3. Publisher 变化会改变包族身份；旧本地预览数据不会自动迁移到新身份。
   签名前明确长期名称、发布者和持久数据迁移策略，尤其是播放列表。
4. 采用证书提供商支持的本机证书存储、硬件或云签名流程，SHA-256 签名并添加
   可信 RFC 3161 时间戳；使用 SDK SignTool 验证签名链、时间戳和包摘要。
5. 证书可信不等于保证没有 SmartScreen 提示。不要要求用户信任任意根证书。

## 若未来提供面向普通用户的安装版，尚需完成

- [ ] 在干净 Windows VM/测试用户中，使用**最终签名包**正常安装与启动，
      不使用解包注册、不从开发目录补文件；验证所声明的最低 Windows 版本。
- [ ] 核对 Windows App Certification Kit 结果及 Native AOT 警告影响。
- [ ] 基本启动、页面资源、播放/歌词、HEVC 封面、文件关联和后台播放烟测。
- [ ] 同身份旧版到新版升级，检查设置、播放列表、列表项目等持久数据。
- [ ] 如 Publisher 改变，单独验证显式迁移和回退；不要卸载旧版本来“测试升级”。
- [ ] 测试前备份并验证数据；保证商店版和用户原视频不变。

## 许可证、源码与发布资产

这是非官方修改版，保留上游版权与 GPL v3。原生 `LibVLC.UWP` 声明 GPL-2.0-or-later，
与 `LibVLCSharp.UWP` 的 LGPL 说明不是同一个组件。

- [ ] 归档与最终二进制对应的修改版源码及构建脚本，保留原始来源和修改记录。
      当前下载目录没有 `.git`，不能声称存在已验证的发布 commit/tag。
- [ ] 核对原生 LibVLC 精确版本、构建配方、补丁和其编解码依赖的对应源码与通知。
      NuGet 中的 packaging commit 不等于所有原生组件的源码版本。
      仅链接上游首页或保留 `LICENSE` 不足以宣告全部分发义务已完成。
- [ ] 核对所有托管/原生传递依赖、字体和可视化素材的许可证及必要声明；
      `NOTICE.md` 不是已经完成审计的保证。
- [ ] 确认自己的 GitHub 账号、仓库、可见性和发布目标，不使用上游商店身份。
- [ ] 当前仅准备源码 ZIP、修改说明、构建指南及 SHA-256，不附带原生依赖二进制。
      如未来分发二进制，再提供必要依赖、安装说明和对应源码，并重新验证分发义务。
- [ ] 排除个人媒体、截图、日志、数据库、证书私钥、构建缓存和开发环境路径。

可安全缩减的候选包括原生包自带的 `sdk/include`、`sdk/lib` 开发文件；
本轮未删除它们，避免混入未验证的精简变更。不要盲删 codec/access 插件。

## 更新说明草稿

- 修复某些 Windows 缺少 HEVC 解码器时首页及视频页封面无法生成的问题。
- Windows 首帧获取失败时，使用独立、静音的软件解码实例回退，不操控播放会话。
- 修复文件夹刷新时列表重建造成的闪烁，保留条目身份，合并刷新并忽略过时导航结果。
- 改进 Release 打包流程及包内资源完整性检查。

以上可作为源码预览的修改摘要，不代表安装包已发布或安装/升级验证通过。
取消签名不免除开源许可证义务，也不把未签名 MSIX 变成普通双击安装包。