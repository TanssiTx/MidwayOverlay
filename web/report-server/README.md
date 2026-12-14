# 网站作品与战报分享服务（Report & Plaza Server）

本目录提供「迷乱奇境」方案广场与战报分享的轻量 WSGI 后端及阅读页前端，仅依赖 Python 标准库（SQLite3）即可运行。

新版使用 `POST /api/publications`，只在玩家确认后发送名单内的公开字段。Build、战报及组合分享均**无固定到期日**。默认仅凭链接阅读；明确投稿且经审核才进入广场。旧版 `/api/reports` 与 `/r/{id}` 保留 30 天期限和撤回凭据，旧内容不自动入广场。阅读页按作品按需取图鉴词条与图标，不下载整个图鉴。

## 作品管理与安全契约

- 新作品保存在 SQLite 独立表中，不设 `expires` 字段；`init` 为增量建表，`prune` 仅清理旧版过期战报和已撤回操作的短期重试标记，不按年龄清除新作品。新旧合计默认限制 20,000 条、压缩正文 256 MiB；超限拒绝新发布，不淘汰旧作。
- `GET /api/plaza` 支持 `hero`（英雄游戏键）、`souvenir`、`report=1` 及游标，只读审核通过的卡片摘要；`GET /s/{id}` 打开阅读页，`GET /api/publications/{id}` 返回匿名下载文件。单次发布请求体限制 128 KiB。
- 客户端在提交前按作品生成并保存管理凭据；创建、查询回执、退出广场和撤回均通过 `Authorization` 请求头完成。凭据不写入阅读地址、下载文件、广场列表或服务端日志；桌面端使用 Windows 当前用户 DPAPI 加密保存，服务端仅保存校验值。同一凭据重试相同提交复用原 ID，冲突返回 409。
- 环境变量开关与自托管配置：
  - `MWMR_PLAZA_SUBMISSIONS=1`：开启广场投稿（默认仅开放链接分享）；
  - `MWMR_PUBLICATION_WRITES=0`：暂停新作品创建（保留阅读、管理、举报与撤回）；
  - `MWMR_PUBLIC_URL`：对外作品与短链根地址（默认 `https://mwmr.tydesc.com`）；
  - `MWMR_GUIDE_URL`：配套在线图鉴根地址，用于阅读页与提示页的返回链接（默认 `https://dota2.tydesc.com`）；
  - `MWMR_ALLOWED_ORIGINS`：允许跨域提交的浏览器来源列表，逗号分隔（默认自动取 `MWMR_PUBLIC_URL,MWMR_GUIDE_URL`）。
- 审核由主机侧调用 `publications.moderate(action, pk)` 完成，不提供公网管理接口。支持查看待审队列、批准、退回、解除举报、下架以及清除已下架作品。

桌面端、网页和后端需使用一致的[自托管地址](../GUIDE-DATA.md#自托管图鉴和作品服务)。配置项只接受 HTTPS 根地址或本机 `http://127.0.0.1:端口`。如果两站分开部署，浏览器从图鉴站发起请求时，后端必须允许该来源。默认允许配置的两个站点；显式指定 `MWMR_ALLOWED_ORIGINS` 会替换默认列表。

## 从源码运行

使用 Python 3.11 或更新版本。`app.py` 默认数据库路径为 `/var/lib/mwmr/reports.sqlite3`，本机调试请先通过 `MWMR_DB` 指向可写目录中的新 SQLite 文件，并将 `MWMR_CATALOG` 指向可信的同版离线图鉴 HTML（如 `web/output/index.html`）或已生成的 `catalog.json`。服务只读取图鉴数据，不执行文件中的脚本。Dota 2 游戏资料归 Valve Corporation 所有。

**Windows PowerShell（在仓库根目录执行）：**

```powershell
New-Item -ItemType Directory -Force artifacts/local-report-server | Out-Null
$env:MWMR_DB = (Resolve-Path artifacts/local-report-server).Path + '\preview.sqlite3'
$env:MWMR_CATALOG = (Resolve-Path web/output/index.html).Path
$env:MWMR_PLAZA_SUBMISSIONS = '1'
$env:MWMR_PUBLIC_URL = 'http://127.0.0.1:18732'
$env:MWMR_GUIDE_URL = 'http://127.0.0.1:8080'
Push-Location web/report-server
python app.py init
python -c "from wsgiref.simple_server import make_server; import app; make_server('127.0.0.1', 18732, app.application).serve_forever()"
Pop-Location
```

**Linux / macOS（在 `web/report-server/` 目录执行）：**

```sh
export MWMR_DB=/tmp/mwmr-preview.sqlite3
export MWMR_CATALOG=../../web/output/index.html
export MWMR_PLAZA_SUBMISSIONS=1
export MWMR_PUBLIC_URL=http://127.0.0.1:18732
export MWMR_GUIDE_URL=http://127.0.0.1:8080
python app.py init
python -c "from wsgiref.simple_server import make_server; import app; make_server('127.0.0.1', 18732, app.application).serve_forever()"
```

服务启动后可访问 [健康检查](http://127.0.0.1:18732/healthz) 核对数据库与展示字典。网站来源校验及公开链接域名由应用配置决定，本机调试请始终使用隔离数据库。

## 离线测试

在仓库根目录运行 `python -X utf8 -m unittest discover -s web/report-server`。测试使用临时数据库，覆盖图鉴载入、作品发布和管理、审核、幂等、撤回、容量限制及旧版战报到期。
