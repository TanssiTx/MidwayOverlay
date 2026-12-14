# 正式版发布

奇境工具箱的正式版就是 **Release 配置下的 win-x64 NativeAOT Publish 产物**。压缩、附带许可和上传都不重新编译或替换 EXE。Debug 仅用于本机开发，不提交、不分发。

## 从源码生成正式版

在 Windows x64 上准备 .NET 11 SDK、C++ 链接工具和 Windows SDK。先阅读[图鉴资料说明](../web/GUIDE-DATA.md)。在仓库根目录执行：

```powershell
dotnet publish src/MidwayOverlay/MidwayOverlay.csproj -c Release -p:PublishProfile=win-x64-aot -p:DownloadGuide=true -o publish/win-x64
```

有本地图鉴时可省略 `-p:DownloadGuide=true`。输出为 `publish/win-x64/MidwayOverlay.exe`，无需安装 .NET 即可运行。没有日期版本号的自编译程序支持查看发行信息，不自动覆盖本地程序。社区开发者自编译自用只需执行上方这一条命令即可，无需准备更新日志元数据或打包许可附件。

## 正式发布与自动更新（维护者流程）

以下流程仅适用于仓库维护者在 `TanssiTx/MidwayOverlay` 签发支持客户端自动检查更新的正式发行版：

1. 在待发布的源码提交上准备 UTF-8 Markdown 日志。首行是 `vYYYY.MM.DD.N`，其余部分是中文正文。以北京时间的发布日期为准，每天从 `.0` 开始，末段最大为 65534。
2. Publish 时增加 `-p:ReleaseMetadataFile=<日志绝对路径>` 和 `-p:Version=<去掉 v 的四段版本号>`。保持程序版本、内嵌日志、Git 标签及发行正文一致。运行 `--verify-release-data`、`--verify-update <标签>`、`--release-info` 和 `--smoke-gui` 核对资料、版本、日志和启动。
3. 正式版附件命名为 `MidwayOverlay-<标签>-win-x64.zip`。为兼容现有自动升级，根目录只含 Publish 原件 `MidwayOverlay.exe` 和 [第三方许可附件](../THIRD-PARTY-NOTICES.md) `MidwayOverlay-notices.zip`。分发前核对原始程序、依赖版本、许可文件、SteamKit2 对应源码和可替换组件。
4. 维护者分别批准公开源码和正式发行。正式发行审批绑定源码提交、图鉴修订、版本号、完整日志和 ZIP 摘要；任一项改变都要重新准备和审批。未经批准不创建标签、草稿或发行附件。
5. 只在 `TanssiTx/MidwayOverlay` 已有对应公开提交时发布，标签必须指向实际构建的提交。公开后核对标签、正文、附件及其摘要，验证更新与失败回滚。已发版本有误时发布更高版本，不替换同名附件。

旧版客户端仍访问原发行仓库。切换时需另行批准过渡版本；待新仓库有可用的正式发行版后，再切换在线图鉴的下载入口。

Dota 2、迷乱奇境及所有相关游戏资料归 Valve Corporation 所有，不适用本项目的 MIT 许可证。
