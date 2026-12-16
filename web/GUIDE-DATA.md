# 使用图鉴资料

Dota 2、迷乱奇境及所有相关游戏资料归 Valve Corporation 所有，不适用源码的 MIT 许可证。请使用有权使用的资料。源码仓库不收录客户端解包文件、原始工作簿和完整游戏文案库。

## 桌面工具箱

桌面工具箱使用 Schema v2 资料。内嵌图鉴和更新缓存都从各自的物品强化属性行读取倍率。对照网页的自组Build时，先确认两边的图鉴修订号相同，再导入同一份含升级进度的分享链接。可任选一种输入：

- **首次联网构建**：在仓库根目录执行 `dotnet build MidwayOverlay.slnx -c Release -p:DownloadGuide=true`。构建从图鉴官网取得项目文件指定的固定修订，校验 SHA-256 后使用（如需切换至镜像或自建静态源，可附加 `-p:GuideBaseUrl=https://<自定义源>`，仍强制校验固定的 `GuideSha256`）。文件缓存在 `obj/guide`，执行 `dotnet clean` 清理缓存后需重新附加 `-p:DownloadGuide=true` 获取。
- **离线构建与 IDE 长期开发**：将对应的无图资料文件命名为 `MidwayFullPack.json.gz`，放入 `src/MidwayOverlay/Data/`（该文件已被 `.gitignore` 忽略），或使用 `-p:GuideBundleDir=<包含该文件的目录>`。可直接使用已核验的同版 `guide-bundle.<修订号>.json.gz`（重命名即可，无需解压）。放入默认目录后，在 Visual Studio / Rider 直接按 F5 调试或 `dotnet clean` 后重编均无需每次传递 `-p:DownloadGuide=true`；显式 `-p:GuideBundleDir` 优先于默认目录。

正式版启动不依赖构建目录。文字图鉴随程序提供；图片优先从本机 Dota 2 读取。关闭 **选项 → 更新 → 自动更新资料和补图** 后，只读取本机图片，不再自动访问资料和图片服务。点击 **检查资料更新** 可单独联网检查一次。同步时核对清单、文件长度、SHA-256、结构和修订号，重启后生效。

## 网页图鉴

1. 从[图鉴官网](https://dota2.tydesc.com/)获取可信的同版图鉴 HTML 并保存到 `web/output/index.html`（该路径已被 `.gitignore` 忽略）。源码加载器 `web/src/guide-source.js` 只读取其中的 `codex-data` JSON 和矢量图标轮廓，不执行原文件脚本：
   - 使用包含内联 Base64 图标的**离线单文件图鉴 HTML** 时，本地预览可显示完整美术；
   - 若直接保存外置 `/assets/` 资源的线上网页，加载器会自动过滤外部图片路径，此时以纯文字与矢量轮廓模式正常调试界面、筛选和配装计算。
2. 在仓库根目录运行 `python -m http.server 8080 --bind 127.0.0.1 --directory web`。
3. 在浏览器打开 [本机图鉴](http://127.0.0.1:8080/)。修改 `web/src/` 的 CSS、JavaScript 或模板后刷新即可。直接双击原始离线 HTML 看到的是原文件自带的界面。

隐藏机制对应 Steam Build 27428287。版本不同、永久升级的 8 轨 64 节点或商店参数不完整，或专题引用的装备、强化和纪念品池缺失时，仅该专题标为**待核验**。普通搜索与工坊仍可用。满级或自选升级树中，效果类型无法识别或面板属性缺少数值时，工坊和分享卡都会列出未计入的升级，保留原草稿。开局强化、商店折扣等已知非面板效果仍单独列出。

在仓库根目录运行 `node web/tests/hidden-mechanics-regression.mjs`，可用上述离线图鉴核对十套配装的造价、孔位、词条和两档木桩输出。没有图鉴时加 `--synthetic` 只检查旧版本和残缺升级树能否安全加载，不校验榜单数值。

本机已有 Playwright 和 Chromium 时，启动上面的源码预览，再运行 `node web/tests/hidden-mechanics-browser.mjs http://127.0.0.1:8080/src/template.html`。测试用临时浏览器配置验证坏包降级、导入与恢复、鞋子属性和旧链接。非默认安装可用 `PLAYWRIGHT_MODULE`、`PLAYWRIGHT_CHROMIUM_EXECUTABLE` 指向本机已有的模块与可执行文件。

静态预览不提供投稿、审核或回执接口。需要这些功能时使用[作品服务](report-server/README.md)。

## 自托管图鉴和作品服务

假设图鉴在 `https://guide.example.org`，作品服务在 `https://share.example.org`。配置使用站点根地址，不带账号、路径、查询参数或片段。公网使用 HTTPS；本机调试可用 `http://127.0.0.1:端口`。只使用可信服务。

1. **图鉴站**：作为静态站部署时，只提供 `web/index.html`、`web/src/`、`web/report-server/` 下的阅读器 JS 和 CSS，以及你有权分发的 `web/output/index.html`。根入口会保留分享链接中的 `#view=...` 并打开源码页。不要将数据库、密钥或私有解包目录放入静态站点。要支持桌面端同步，还需提供 `/data/latest.json`、清单指定的同版压缩资料和 `/assets/<内容哈希>.webp` 或 `.svg`。仅部署静态源码页不会生成这些资料。
2. **网页**：修改可信的 [template.html](src/template.html) 头部（已生成单页则修改该单页），将以下两项替换为自己的地址。浏览器不读取服务器环境变量。若使用内容安全策略，需允许连接对应作品站。

   ```html
   <meta name="MWMR_GUIDE_URL" content="https://guide.example.org">
   <meta name="MWMR_PUBLIC_URL" content="https://share.example.org">
   ```

3. **桌面和后端**：分别在两个进程启动前设置同名环境变量。完全退出托盘中的旧实例再启动。后端跨域设置见[作品服务说明](report-server/README.md)。

   ```powershell
   $env:MWMR_GUIDE_URL = 'https://guide.example.org'
   $env:MWMR_PUBLIC_URL = 'https://share.example.org'
   .\MidwayOverlay.exe
   ```

桌面端和服务端未设置的地址沿用公共实例。网页只有在来源与配置的图鉴站一致时才启用跨站发布；离线 HTML 可生成链接，但不能直接上传。使用自建服务时请同时配置两项，并在确认发布前核对目标域名。图鉴缓存和作品回执按服务地址隔离。换站后，管理已有作品需切回原来的服务；浏览器还需使用原来的图鉴来源和用户配置。

编译参数 `GuideBaseUrl` 只改变构建时下载资料的镜像。以上运行时配置不会改变 GitHub 程序更新、OpenDota 查询和 Steam 服务地址。
