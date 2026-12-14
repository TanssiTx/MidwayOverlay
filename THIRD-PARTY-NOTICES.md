# 第三方开源组件与许可声明（Third-Party Notices）

[MIT 许可证](LICENSE)适用于本仓库中桌面工具箱、GC 辅助程序、网页图鉴和作品服务的原创代码、脚本、样式与文档。正式版随附 `MidwayOverlay-notices.zip`。第三方组件、字体与运行库沿用各自的上游许可。

## 桌面端主程序（`src/MidwayOverlay`）

| 组件 | 许可证 | 说明 |
|---|---|---|
| [.NET Runtime & Libraries](https://github.com/dotnet/runtime) | MIT | `.NET 11` 运行时与基础类库（含 NativeAOT 支持） |
| [Avalonia UI](https://github.com/AvaloniaUI/Avalonia)（`11.3.18`） | MIT | 跨平台桌面 UI 框架（含 `Avalonia.Desktop`、`Avalonia.Themes.Fluent`、`Avalonia.Fonts.Inter`、`MicroCom`、`Tmds.DBus`） |
| [SkiaSharp](https://github.com/mono/SkiaSharp) & [HarfBuzzSharp](https://github.com/mono/SkiaSharp) | MIT | 2D 渲染、WebP/SVG 解码与战报/配装长图生成 |
| [ANGLE](https://chromium.googlesource.com/angle/angle) | BSD-3-Clause | Avalonia Windows 图形后端组件 |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)（`8.4.2`） | MIT | 源生成 MVVM 命令与属性通知 |
| [SharpCompress](https://github.com/adamhathcock/sharpcompress)（`0.49.1`） | MIT | `.meta.bz2` / `.meta.zst` 解压支持 |
| [Snappier](https://github.com/brantburnett/Snappier)（`1.3.3`） | [BSD-3-Clause](third-party/notices/Snappier-LICENSE.txt) | Dota 2 `.dem` 录像流 Snappy 解压 |
| [Inter Font](https://rsms.me/inter/) | SIL OFL-1.1 | 界面字体（随 `Avalonia.Fonts.Inter` 引入） |

## 独立 Steam GC 辅助进程（`src/MidwayOverlay.Gc`）

辅助程序的原创代码采用 MIT 许可证，所依赖的 SteamKit2 沿用 LGPL-2.1-only。

| 组件 | 许可证 | 说明 |
|---|---|---|
| [SteamKit2](https://github.com/SteamRE/SteamKit)（`4.0.0-Beta.2`） | **LGPL-2.1** | 用于独立账号定位比赛集群与录像盐值；仅编译进独立短时子进程 `MidwayOverlay.Gc`，不静态链接进 NativeAOT 主程序 |
| [protobuf-net](https://github.com/protobuf-net/protobuf-net) | Apache-2.0 | SteamKit2 序列化依赖 |
| [ZstdSharp](https://github.com/oleg-st/ZstdSharp) | MIT | SteamKit2 压缩依赖 |

[第三方许可目录](third-party/notices/) 保存了第三方许可文本和对应修订的 SteamKit2 源码归档（`SteamKit-source-082594a.zip`）。正式版的许可附件包含：
- 全部第三方许可证与通告文件（`licenses/`）；
- 匹配修订的 `SteamKit2` 上游源码（`SteamKit2/source.zip`）及上游许可文本；
- 可独立替换 `SteamKit2.dll` 并通过 `dotnet MidwayOverlay.Gc.dll --self-check` 验证的托管 GC 组件（`SteamKit2/component/`）。

## 游戏内容与非官方声明

Dota 2、迷乱奇境及所有相关游戏资料均归 Valve Corporation 所有，包括游戏名称与商标、英雄、物品、技能、背景故事、数值、规则、活动内容、图标、美术、音效，以及图鉴和战报中的游戏内容。涉及第三方权利的部分归相应权利人所有。无论以何种格式存储、展示或导出，游戏内容均不适用本项目的 MIT 许可证。用户自行编写的方案和评论不属于这里所说的游戏资料。

本项目为非官方社区工具，与 Valve 无隶属关系，未经 Valve 背书。桌面端优先读取本机已安装的 Dota 2 资源；允许自动联网时，缺失的图片才会从图鉴网站按内容哈希校验并补齐。

### License scope and non-affiliation

The MIT License covers the original code, scripts, styles and documentation of MidwayOverlay, MidwayOverlay.Gc, the web guide and the publication service. SteamKit2 remains under LGPL-2.1-only. Other third-party components retain their own licenses.

Dota 2, The Midway of Madness and all related game materials, including names, trademarks, descriptions, lore, statistics, rules, artwork, icons, audio and game content in catalogs and match data, belong to Valve Corporation. Third-party rights remain with their respective owners. No game content is licensed under the MIT License. This unofficial community project is neither affiliated with nor endorsed by Valve.
