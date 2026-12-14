# 正式版发布

奇境工具箱的正式版就是 **Release 配置下的 win-x64 NativeAOT Publish 产物**。压缩、附带许可和上传都不重新编译或替换 EXE。Debug 仅用于本机开发，不提交、不分发。

## 从源码生成正式版

在 Windows x64 上准备 .NET 11 SDK、C++ 链接工具和 Windows SDK。先阅读[图鉴资料说明](../web/GUIDE-DATA.md)。在仓库根目录执行：

```powershell
dotnet publish src/MidwayOverlay/MidwayOverlay.csproj -c Release -p:PublishProfile=win-x64-aot -p:DownloadGuide=true -o publish/win-x64
```

有本地图鉴时可省略 `-p:DownloadGuide=true`。在应用项目目录执行 `dotnet publish -c Release` 默认选择 `win-x64-aot`。成品无需安装 .NET。自编译的 Publish 产物使用源码中记录的版本，从[官方发行通道](../README.md#1-下载与启动)检查更新。

只有 Debug 显示「开发版」。普通 Release Build 也可查看版本和日志，但依赖旁边的 DLL，不用于单文件就地更新。对外分发请使用 Publish 目录里的原件，并保持文件名为 `MidwayOverlay.exe`。

发布成功前会检查文件版本、内嵌日志和自动更新能力。可以手动核对：

```powershell
./publish/win-x64/MidwayOverlay.exe --release-info
./publish/win-x64/MidwayOverlay.exe --verify-publish ./src/MidwayOverlay/ReleaseNotes.md
```

## 正式发布与自动更新（维护者流程）

以下流程仅适用于仓库维护者在 `TanssiTx/MidwayOverlay` 签发支持客户端自动检查更新的正式发行版：

1. 将 [ReleaseNotes.md](../src/MidwayOverlay/ReleaseNotes.md) 与对应源码一并提交。文件使用 UTF-8，首行为 `vYYYY.MM.DD.N`，其余部分为本版中文更新日志（不可为空，最多 24000 字）。以北京时间的发布日期为准，每天从 `.0` 开始，末段最大为 65534。
2. Publish 自动从首行设置程序版本。缺文件、日期或序号无效、正文为空、指定版本不一致都会停止构建。本机演练可用 `-p:ReleaseMetadataFile=<日志绝对路径>`；若另传 `-p:Version`，必须和日志首行去掉 `v` 后完全相同。正式发行必须使用对应提交的定稿。运行 `--verify-release-data`、`--verify-update <标签>`、`--release-info` 和 `--smoke-gui` 核对资料、版本、日志和启动。
3. 正式版附件命名为 `MidwayOverlay-<标签>-win-x64.zip`。为兼容现有自动升级，根目录只含 Publish 原件 `MidwayOverlay.exe` 和 [第三方许可附件](../THIRD-PARTY-NOTICES.md) `MidwayOverlay-notices.zip`。分发前核对原始程序、依赖版本、许可文件、SteamKit2 对应源码和可替换组件。
4. 维护者分别批准公开源码和正式发行。正式发行审批绑定源码提交、图鉴修订、版本号、完整日志和 ZIP 摘要；任一项改变都要重新准备和审批。未经批准不创建标签、草稿或发行附件。
5. 只在 `TanssiTx/MidwayOverlay` 已有对应公开提交时发布，标签必须指向实际构建的提交。公开后核对标签、正文、附件及其摘要，验证更新与失败回滚。已发版本有误时发布更高版本，不替换同名附件。

## 从旧发行通道升级

`v2026.12.14.2` 是两个仓库共享的过渡版。它由本仓库的对应提交构建，程序检查版本和下载附件均访问本仓库。先发布本仓库的正式版，核对匿名请求、日志、下载和升级回滚，再将同一份 ZIP 和日志同步到原下载仓库。原仓库的标签只指向其 README 提交，保留该版本供旧客户端升级。

后续新版本仅在本仓库发布。若过渡版本身需要修复，另行审核更高版本，向两个仓库同步修复版，不覆盖已发附件。

Dota 2、迷乱奇境及所有相关游戏资料归 Valve Corporation 所有，不适用本项目的 MIT 许可证。
