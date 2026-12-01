# Screenbox Lyrics：源码预览

当前决定：**不签名，优先分享源码**，不再等待证书。见 [源码分享指南](SOURCE_SHARING.md)。

## 定位与许可

这是基于 [Screenbox](https://github.com/huynhsontung/Screenbox) 的非官方修改版，
不是微软商店中的官方 Screenbox，也不是 Apple Music 客户端。
动画仅参考其歌词阅读体验；没有逐字高亮、弹簧错峰或在线歌词抓取。

保留上游版权说明、GPL v3 `LICENSE` 和 `NOTICE.md`。新增修改沿用项目许可。
原作者的商店、赞助及截图链接仅介绍上游。音乐、歌词、专辑封面的权利不由代码
许可授予，用户需自行提供有权使用的媒体；不要把个人试听素材放进仓库或 Release。

## 从源码构建

需要 Windows、Visual Studio 2026（v18）的 UWP/.NET 和 C++ 构建工具、
.NET SDK 11、Windows SDK 10.0.26100.0，以及 NuGet 源的网络访问权限。
功能验收范围为 Debug/x64；另已完成 Release/x64 构建和包内资源检查，
但尚未完成正式签名安装验证。不要推断 ARM64、x86 或 Xbox 已验证。

在下载或克隆后的仓库根目录打开 Windows PowerShell：

```powershell
& .\scripts\Build-LyricsPreview.ps1 -Test
```

脚本通过 vswhere 查找 VS 2026 MSBuild，不绑定用户名、安装盘符或 Community 版。
也可通过 `-MSBuildPath` 传入 MSBuild.exe 的完整路径。所有项目均由 VS MSBuild
编译，随后直接运行测试程序；不要使用 `dotnet build` 编译 UWP 项目。
脚本不修改 Windows 设置、不安装应用，也不会替换或卸载商店版。

## 安装与打包限制

**目前仍不应上传未签名候选 MSIX 作为正式可安装版本。**

`Build-LyricsPreview.ps1 -Configuration Release -Package` 可生成 Release 候选包。
已修正打包属性向引用项目传播造成的循环，不再跳过项目引用构建。
新检查脚本验证 PRI 中嵌入的 XBF 和源码资源对应关系；详情见 [RELEASE.md](RELEASE.md)。
此前 Debug 预览依赖补文件后的解包注册，不能作为最终签名 MSIX 安装成功的证据。
`-Test` 不赋予进程包身份，HEVC 集成测试须另在应用包身份下运行。

在完成签名、干净安装、升级和许可审查前，不提供通用一键安装承诺。
不要运行上游 `Update-AppxManifest.ps1` 来打包歌词版，它会改用上游身份。
候选暂保持 `Screenbox.LocalLyrics` / `CN=Screenbox Local Lyrics`；正式证书的
Subject 若不同，必须明确修改身份和数据迁移方案，不能沿用不匹配的 Publisher。

## 验证范围

- 最新功能测试记录：应用包身份下 357 项通过；这不是 Release/AOT 包安装验证。
  普通换句、大跨度前后跳转、滚轮浏览后恢复跟随已有本机记录。
- 自动测试覆盖解析、内嵌 FLAC 标签、设置、取色和滚动几何，不替代 UI 实机验证。
- 尚需实机验证：触屏操作、系统动画关闭、高对比度、反复卸载/重建控件，
  以及不同窗口尺寸下长双语文本和首尾行的完整回归。
- 构建可能报告翻译资源和第三方裁剪警告；不能称为零警告构建。

## GitHub 发布检查表

- [ ] 确认自己的 GitHub 账号、仓库名和可见性；建议基于上游 Fork。
- [ ] 从上游基线建立分支并保留历史，不把下载的源码冒充原创项目。
- [ ] 检查完整暂存区及历史，排除媒体、私人截图、日志、证书、密钥和个人路径。
- [ ] 保留 LICENSE、NOTICE.md、修改日期及修改记录。
- [ ] 在当前提交上运行构建与测试，并检查 GitHub Actions 的实际运行结果。
- [ ] 仅发布源码预览；不附带未经干净环境验证的安装包。

上游 Store/winget/Crowdin 和自动打包任务已加仓库条件，在本分支的 Fork 中跳过。
原有格式检查和测试仍可运行，但托管运行器的工具链兼容性尚未在线验证。
请把歌词版问题反馈到自己的 Fork，不要把本分支问题直接报告给上游。