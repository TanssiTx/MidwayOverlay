# 贡献指南（Contributing）

欢迎为 MidwayOverlay 桌面工具箱、迷乱奇境网页图鉴与方案广场服务提交改进。提交 Pull Request 前，请确认改动符合以下安全红线、工程约束与验证清单。

## 1. 安全红线（零注入设计，不可逾越）

- **严禁**任何形式的 DLL 注入、`CreateRemoteThread`、带 DLL 的全局 `SetWindowsHookEx`、DirectX / Vulkan 渲染管线拦截。
- **严禁**对 `dota2.exe` 调用 `OpenProcess` / `ReadProcessMemory` 读取游戏内存，**严禁**使用 `SendInput` 模拟游戏键鼠输入或宏操作。
- **仅允许**使用自身进程内的标准 Win32 窗口管理 API（如 `SetWindowLongPtrW`、`DwmGetWindowAttribute`、`RegisterHotKey`、`SetWinEventHook(..., WINEVENT_OUTOFCONTEXT)`）以及严格绑定 `127.0.0.1` 的 Dota 2 官方 GSI（`-gamestateintegration`）本地 HTTP 监听。

## 2. NativeAOT 与代码架构约定

- **运行时与 AOT 零反射**：项目固定使用 `net11.0` 并开启 `<IsAotCompatible>true</IsAotCompatible>`。JSON 序列化与反序列化一律经 `src/MidwayOverlay/Models/OverlayJsonContext.cs` 源生成器完成；Win32 互操作一律使用 `[LibraryImport]`；**严禁**使用 `#pragma warning disable IL*` 或 `[UnconditionalSuppressMessage]` 屏蔽剪裁或 AOT 警告。
- **编译期绑定与图标规范**：所有 AXAML 模板必须保留 `x:DataType` 编译期绑定；`src/MidwayOverlay/Styles/Icons.axaml` 供 `PathIcon` 填充渲染，仅可放入闭合填充路径。窗口焦点、穿透与多 DPI 停靠规则详见 [界面交互与集成指导](docs/UI-INTERACTION-GUIDE.md)。
- **职责分层与可测性**：平台窗口能力、GSI 接收、配置读写与资料加载通过 `src/MidwayOverlay/Contracts/` 接口注入，确保 ViewModel 与业务服务可在 Avalonia Headless 环境下离线运行单元测试。
- **界面文案可读性**：面向用户的界面文本、错误提示与文档必须使用自然、准确、通顺的中文，禁止直接暴露客户端内部字段名、占位符或枚举值（例如 `m_nCarnivalTickets`、`%abilityduration%`、`antique_extra`）。

## 3. 资料版权与隐私边界

- Dota 2、迷乱奇境及所有相关游戏资料归 Valve Corporation 所有，不在本项目的 MIT 授权范围内。**请勿**在 PR 中提交提取自 Dota 2 客户端的图像、原始解包数据表或完整游戏文案包（桌面端构建通过 `-p:DownloadGuide=true` 或本地离线包输入，详见 [使用图鉴资料](web/GUIDE-DATA.md)）。
- **请勿**提交包含个人账号标识、聊天记录或未脱敏身份字段的原始录像与测试样本。

## 4. 提交前本地验收

在仓库根目录依次执行以下命令，确保全部通过且编译为 **0 警告、0 错误**：

```powershell
# 1. Release 全方案编译（警告按错误处理；首次拉取固定修订资料加 -p:DownloadGuide=true）
dotnet build MidwayOverlay.slnx -c Release -warnaserror -p:DownloadGuide=true

# 2. 运行桌面端 UI 与后端单元测试
dotnet test tests/MidwayOverlay.UI.Tests/MidwayOverlay.UI.Tests.csproj -c Release --no-build --blame-hang-timeout 60s

# 3. 若改动涉及 Win32 窗口命中、穿透或全局热键，运行本机桌面窗口冒烟测试
dotnet run -c Release --no-build --project tests/MidwayOverlay.Win32Smoke

# 4. 运行作品与战报分享服务离线单元测试
python -X utf8 -m unittest discover -s web/report-server
```
