# 使用图鉴资料

Dota 2、迷乱奇境及所有相关游戏资料归 Valve Corporation 所有，不适用源码的 MIT 许可证。请使用有权使用的资料。源码仓库不收录客户端解包文件、原始工作簿和完整游戏文案库。

## 桌面工具箱

当前代码使用 Steam Build 27273056 的 Schema v2 资料。可任选一种输入：

- **首次联网构建**：在仓库根目录执行 `dotnet build MidwayOverlay.slnx -c Release -p:DownloadGuide=true`。构建从图鉴官网取得项目文件指定的固定修订，校验 SHA-256 后使用（如需切换至镜像或自建静态源，可附加 `-p:GuideBaseUrl=https://<自定义源>`，仍强制校验固定的 `GuideSha256`）。文件缓存在 `obj/guide`，执行 `dotnet clean` 清理缓存后需重新附加 `-p:DownloadGuide=true` 获取。
- **离线构建与 IDE 长期开发**：将对应的无图资料文件命名为 `MidwayFullPack.json.gz`，放入 `src/MidwayOverlay/Data/`（该文件已被 `.gitignore` 忽略），或使用 `-p:GuideBundleDir=<包含该文件的目录>`。可直接使用已核验的同版 `guide-bundle.<修订号>.json.gz`（重命名即可，无需解压）。放入默认目录后，在 Visual Studio / Rider 直接按 F5 调试或 `dotnet clean` 后重编均无需每次传递 `-p:DownloadGuide=true`；显式 `-p:GuideBundleDir` 优先于默认目录。

正式版启动不依赖构建目录。文字图鉴随程序提供；图片优先从本机 Dota 2 读取。可在 **选项 → 更新** 管理图鉴同步。同步时核对清单、文件长度、SHA-256、结构和修订号，重启后生效。

## 网页图鉴

1. 从[图鉴官网](https://dota2.tydesc.com/)获取可信的同版图鉴 HTML 并保存到 `web/output/index.html`（该路径已被 `.gitignore` 忽略）。源码加载器 `web/src/guide-source.js` 只读取其中的 `codex-data` JSON 和矢量图标轮廓，不执行原文件脚本：
   - 使用包含内联 Base64 图标的**离线单文件图鉴 HTML** 时，本地预览可显示完整美术；
   - 若直接保存外置 `/assets/` 资源的线上网页，加载器会自动过滤外部图片路径，此时以纯文字与矢量轮廓模式正常调试界面、筛选和配装计算。
2. 在仓库根目录运行 `python -m http.server 8080 --bind 127.0.0.1 --directory web`。
3. 在浏览器打开 [本机图鉴源码页](http://127.0.0.1:8080/src/template.html)。修改 `web/src/` 的 CSS、JavaScript 或模板后刷新即可。直接双击原始离线 HTML 看到的是原文件自带的界面。

静态预览不提供投稿、审核或回执接口。需要这些功能时使用[作品服务](report-server/README.md)。
