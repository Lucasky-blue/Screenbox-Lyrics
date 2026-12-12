# 1.0.0.14 — 渐进式媒体发现与文件授权播放修复

本次在 1.0.0.12 仓库基础上合入经过本机验证的性能和播放修复，保留 Mirror 音乐界面、已有文档与递归文件监听。仅分享源码，不附带签名证书、安装包、个人媒体或本机日志。

## 变化

- 首次打开文件夹时，枚举每批结果后立即显示轻量行，再以最多四项并发补充详情。已有列表刷新仍以最终快照协调更新，保留未变条目与订阅。
- 音乐和视频缓存先报告临时快照，再完成变更追踪与可用性校验。临时可见不代表文件有效；缺失文件仍在最终结果中移除。
- 无缓存扫描先报告文件模型，再加载元数据；详情读取最多四项并发，中间进度间隔由五秒缩短到 250 毫秒。
- 文件关联和选择器提供的 `StorageFile` 使用其授权读流验证可访问性，不再要求同时具有 Win32 路径访问权限。已删除文件仍拒绝播放。
- 异步可观察状态更新留在调用方调度器上；测试辅助调度器在每次续体执行时恢复同步上下文。涉及异步文件访问的播放测试改用真实消息循环，避免线程切换造成误判或挂起。

## 合并后验证

- 使用 Visual Studio 2026 MSBuild 构建核心及测试项目，Debug/x64 成功。
- 以下 91 项针对性测试连续执行两轮，均为 91 通过、0 失败：文件夹发现与刷新、缓存与可用性、播放队列、文件监听、音乐页面、设置、Mirror 布局与封面取色。
- 没有声称完整测试套件通过；保留现有编译警告。
- 先前本机安装版的启动计时和播放验收不直接代表此次保留 Mirror 功能的合并源码；本次没有重新生成或安装该合并版本的应用包。

在仓库根目录的开发者 PowerShell 中：

```powershell
& 'C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe' `
    .\Screenbox.Core.Tests\Screenbox.Core.Tests.csproj /restore /t:Build `
    /p:Configuration=Debug /p:Platform=x64 /m

& .\Screenbox.Core.Tests\bin\x64\Debug\net11.0-windows10.0.26100.0\Screenbox.Core.Tests.exe `
    --treenode-filter '/*/*/FolderViewPageViewModelTests|LibraryDiscoveryTests|LibraryAvailabilityServiceTests|PlayQueueCoordinatorTests|LocalMediaSyncServiceTests|MusicPageViewModelTests|SettingsContextTests|MirrorArtworkTests|MusicPresentationLayoutTests|AlbumPaletteTests/*' `
    --maximum-parallel-tests 1 --timeout 120s
```

MSBuild 路径取决于 Visual Studio 安装位置；必须使用 v18 工具链，不能以 `dotnet build` 替代 UWP 构建。