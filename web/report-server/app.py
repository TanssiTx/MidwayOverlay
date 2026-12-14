"""WSGI service for permanent Midway publications and legacy, time-limited reports."""
from __future__ import annotations

import base64
import gzip
import hashlib
import hmac
import html
import json
import math
import os
import re
import secrets
import sqlite3
import sys
import time
from contextlib import closing
from functools import lru_cache
from pathlib import Path
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parent
DB = os.environ.get("MWMR_DB", "/var/lib/mwmr/reports.sqlite3")
CATALOG = Path(os.environ.get("MWMR_CATALOG", str(ROOT / "catalog.json")))


def service_origin(name, value):
    """环境配置只接受根地址，按浏览器 Origin 的格式处理缺省端口。"""
    try:
        url = urlsplit(value)
        host = url.hostname
        port = url.port
        if (host and port != 0 and re.fullmatch(r"https?://[^\s\\/?#@]+/?",value,re.I)
                and (url.scheme == "https" or host == "127.0.0.1")):
            host = "[" + host + "]" if ":" in host else host.encode("idna").decode("ascii")
            default = 443 if url.scheme == "https" else 80
            return f"{url.scheme}://{host}" + (f":{port}" if port and port != default else "")
    except (ValueError, UnicodeError):
        # 不在配置错误中回显可能含凭据的原始地址。
        raise ValueError(f"{name} 的主机名或端口无效。") from None
    raise ValueError(f"{name} 必须为 HTTPS 根地址或本机 http://127.0.0.1:端口。")


PUBLIC = service_origin("MWMR_PUBLIC_URL", os.environ.get("MWMR_PUBLIC_URL", "https://mwmr.tydesc.com"))
GUIDE_URL = service_origin("MWMR_GUIDE_URL", os.environ.get("MWMR_GUIDE_URL", "https://dota2.tydesc.com"))
ORIGINS = {
    service_origin("MWMR_ALLOWED_ORIGINS", origin.strip())
    for origin in os.environ.get("MWMR_ALLOWED_ORIGINS", f"{PUBLIC},{GUIDE_URL}").split(",")
    if origin.strip()
}
MAX_BODY, MAX_STORE, MAX_ROWS = 128 * 1024, 256 * 1024**2, 20000
LEGACY_REPORT_TTL = 30 * 86400
ID = re.compile(r"[A-Za-z0-9_-]{22}\Z")
KEY = re.compile(r"[A-Za-z][A-Za-z0-9_]{0,127}\Z")
SECURITY = [("X-Content-Type-Options", "nosniff"), ("Referrer-Policy", "no-referrer"),
            ("X-Robots-Tag", "noindex, nofollow, noarchive"), ("Cache-Control", "no-store, no-transform")]


class Problem(Exception):
    def __init__(self, status, message):
        self.status, self.message = status, message


def number(v):
    return type(v) in (int, float) and -1e12 <= v <= 1e12 and math.isfinite(v)


def game_key(v):
    return isinstance(v, str) and (v == "" or KEY.fullmatch(v))


def validate(v, spec):
    if isinstance(spec, dict):
        if not isinstance(v, dict) or v.keys() - spec.keys():
            raise ValueError("有未允许的字段")
        for k, x in v.items():
            validate(x, spec[k])
    elif isinstance(spec, list):
        maximum, child = spec
        if not isinstance(v, list) or len(v) > maximum:
            raise ValueError("列表长度超限")
        for x in v:
            validate(x, child)
    elif isinstance(spec, tuple):   # bounded numeric-keyed maps
        maximum, child = spec
        if not isinstance(v, dict) or len(v) > maximum or not all(re.fullmatch(r"\d{1,3}", k, re.ASCII) for k in v):
            raise ValueError("索引无效")
        for x in v.values():
            validate(x, child)
    elif not spec(v):
        raise ValueError("字段值无效")


N = lambda v: v is None or number(v)
NN = lambda v: v is None or (number(v) and v >= 0)
I = lambda v: v is None or (type(v) is int and -1 <= v <= 100000)
NI = lambda v: v is None or (type(v) is int and 0 <= v <= 100000)
B = lambda v: v is None or type(v) is bool
slot = lambda v: type(v) is int and 0 <= v <= 255
named = {"name": game_key, "level": I}
source = {"unit": game_key, "ability": game_key, "value": number, "is_hero": B}
affix = dict(named, entry_number=I, eldritch_affix=game_key, bonus_pct=N)
item = dict(named, item_id=I, slot=I, list_order=I, souvenir=B, affixes=[32, affix])
player = dict.fromkeys(("hero_damage", "unit_damage", "boss_damage", "healing", "damage_taken", "creep_kills",
                        "captain_kills", "elite_kills", "deaths", "tickets_earned", "active_blessing_points"), N)
player.update(player_slot=slot, hero_id=lambda v: type(v) is int and 0 <= v <= 10000, level=I, has_scepter=B, has_shard=B,
              abilities=[128, named], items=[128, item], damage_sources=[384, source], healing_sources=[384, source], boss_sources=[384, source])
reward = {"option": game_key, "gold_reward": N, "item": (64, named), "augment": (64, named)}
round_spec = dict(round=I, encounter_name=game_key, stars_earned=I, max_stars=I, gold_earned=N, objective=I,
                  objective_result=I, objective_event_npc=game_key, player_gold=(10, N), objective_rewards=(10, reward))
SCHEMA = {"guide_format": lambda v: v == "midway-settlement-v1", "coverage": lambda v: v in ("basic", "detailed"),
          "selected_slot": slot, "event": dict(event_name=lambda v: v == "dark_carnival", won_game=B, ascension_level=NI, game_time=NN),
          "players": [10, player], "rounds": [128, round_spec], "accolades": [128, {"player_id": slot, "accolade": game_key}]}


def read_snapshot(body):
    try:
        obj = json.loads(body)
        validate(obj, SCHEMA)
        if set(obj) != set(SCHEMA) or obj["event"].get("event_name") != "dark_carnival":
            raise ValueError("快照不完整")
        slots = [p["player_slot"] for p in obj["players"]]
        if len(slots) != len(set(slots)) or obj["selected_slot"] not in slots or any("hero_id" not in p for p in obj["players"]):
            raise ValueError("队员或选中槽位无效")
        return obj
    except (KeyError, ValueError, TypeError, RecursionError, OverflowError) as e:
        raise Problem("400 Bad Request", "无法读取脱敏战报：格式、字段或数量无效。") from e


def compact(obj):
    return json.dumps(obj, ensure_ascii=False, separators=(",", ":"), allow_nan=False).encode()


def connect():
    db = sqlite3.connect(DB, timeout=3)
    return db


def initialize():
    import publications
    with closing(connect()) as db:
        db.execute("PRAGMA journal_mode=WAL")
        db.execute("CREATE TABLE IF NOT EXISTS reports(id TEXT PRIMARY KEY, expires INTEGER NOT NULL, secret BLOB NOT NULL, body BLOB NOT NULL)")
        db.execute("CREATE INDEX IF NOT EXISTS report_expiry ON reports(expires)")
        publications.initialize(db)
        db.commit()


def prune():
    with closing(connect()) as db, db:
        db.execute("DELETE FROM reports WHERE expires <= ?", (int(time.time()),))
        # 仅回收旧版限时战报及短期防重试记录；新作品没有过期字段。
        db.execute("DELETE FROM publication_withdrawals WHERE until <= ?", (int(time.time()),))


def check_budget(db, added_bytes):
    count, used = db.execute("""SELECT SUM(n),SUM(bytes) FROM (
        SELECT COUNT(*) n,COALESCE(SUM(length(body)),0) bytes FROM reports
        UNION ALL SELECT COUNT(*),COALESCE(SUM(length(body)),0) FROM publications)""").fetchone()
    if count >= MAX_ROWS or used + added_bytes > MAX_STORE:
        raise Problem("507 Insufficient Storage", "分享空间已满，可改发本地文件。")


def store(obj):
    packed = gzip.compress(compact(obj), compresslevel=6, mtime=0)
    key, token = secrets.token_urlsafe(16), secrets.token_urlsafe(32)
    now = int(time.time())
    with closing(connect()) as db, db:
        db.execute("BEGIN IMMEDIATE")
        db.execute("DELETE FROM reports WHERE expires <= ?", (now,))
        check_budget(db,len(packed))
        db.execute("INSERT INTO reports VALUES(?,?,?,?)", (key, now + LEGACY_REPORT_TTL, hashlib.sha256(token.encode()).digest(), packed))
    return {"id": key, "url": PUBLIC + "/r/" + key, "expires": now + LEGACY_REPORT_TTL, "revokeToken": token}


def fetch(key):
    with closing(connect()) as db:
        row = db.execute("SELECT body,expires FROM reports WHERE id=? AND expires>?", (key, int(time.time()))).fetchone()
    if not row:
        raise Problem("404 Not Found", "这份战报不存在、已到期或已被撤回。")
    return json.loads(gzip.decompress(row[0])), row[1]


def revoke(key, authorization):
    if not re.fullmatch(r"Bearer [A-Za-z0-9_-]{43}", authorization or ""):
        raise Problem("403 Forbidden", "缺少有效的撤回凭据。")
    with closing(connect()) as db, db:
        row = db.execute("SELECT secret FROM reports WHERE id=? AND expires>?", (key, int(time.time()))).fetchone()
        if not row:
            raise Problem("404 Not Found", "战报已不存在。")
        if not hmac.compare_digest(row[0], hashlib.sha256(authorization[7:].encode()).digest()):
            raise Problem("403 Forbidden", "撤回凭据不匹配。")
        db.execute("DELETE FROM reports WHERE id=?", (key,))


@lru_cache(maxsize=1)
def catalog():
    text = CATALOG.read_text(encoding="utf8")
    if CATALOG.suffix.lower() != ".html":
        return json.loads(text)
    # 可直接指定本机离线图鉴。不执行其中的 HTML 或 JavaScript。
    match = re.search(r'<script id="codex-data" type="application/json">(.*?)</script>', text, re.S)
    if not match:
        raise ValueError("指定的 HTML 缺少图鉴数据。")
    return catalog_from_guide(json.loads(match[1]), text)


def catalog_from_guide(guide, html_text):
    report = guide["reportCatalog"]
    terms = {k.lower(): {a:v for a,v in e.items() if a in ("n","ic","pr","eid")}
             for k,e in report["entries"].items()}
    for e in guide["items"]:
        if e["cat"] not in {"eldritch","event","hero_skill","souvenir_affix","item_socket"}:
            continue
        cost = e["cat"] == "eldritch" or (e["cat"] == "event" and
               (e["id"] in ("ev-13","ev-18") or bool(re.search(" · |，", e.get("desc") or ""))))
        terms[e["id"]] = dict(n=e["name"], ic=e.get("icon") or next(iter(e.get("icons",[])),None),
                              cat=e["cat"], cost=cost)
    for e in terms.values():
        if e.get("eid") in terms:
            e["cost"] = terms[e["eid"]]["cost"]
    for e in guide["equipment"]:
        terms[e["key"]] = {"n":e["name"], "ic":e["icon"]}
    for i,k in report["items"].items():
        terms["itemid:"+i] = {"key":k, **terms.get(k,{})}
    for field in ("stages","bosses","bonusRounds"):
        for e in guide[field]:
            terms.setdefault(e["key"], {"n":e["name"]})
    for k,e in guide["enemyUnits"].items():
        terms.setdefault(k, {"n":e["name"]})
    for h in report["heroes"].values():
        terms[h["k"]] = {"n":h["n"], "ic":h["ic"]}
    refs = {e.get("ic") for e in terms.values()}
    icons = {k:v for k,v in guide["assets"].items()
             if k in refs and re.fullmatch(r"data:image/webp;base64,[A-Za-z0-9+/=]+",v)}
    # 只提取展示需要的矢量轮廓，不保留源页面的事件、样式和外部引用。
    symbols = {v:k for k,v in guide.get("svgSyms",{}).items() if k in refs}
    for symbol,box,body in re.findall(r'<symbol id="([a-z0-9_-]+)" viewBox="([-0-9. ]+)">(.*?)</symbol>', html_text, re.S):
        if symbol not in symbols:
            continue
        paths = re.findall(r'<path\b[^>]*\bd="([a-zA-Z0-9., +\-]+)"',body)
        if paths:
            shapes = "".join(f'<path d="{path}" fill="#f4eddf"/>' for path in paths)
            svg = f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{box}">{shapes}</svg>'
            icons[symbols[symbol]] = "data:image/svg+xml;base64," + base64.b64encode(svg.encode()).decode()
    return dict(heroes=report["heroes"], terms=terms, icons=icons,
                revision=guide["meta"]["clientBuildId"]+"/"+guide["meta"]["heroStatsBuildId"])


def reader(obj, expires):
    cat = catalog()
    terms, refs = {}, set()

    def collect(v):
        if isinstance(v, str):
            lk = v.lower()
            if lk in cat["terms"]:
                terms[lk] = cat["terms"][lk]
        elif isinstance(v, list):
            for x in v: collect(x)
        elif isinstance(v, dict):
            for x in v.values(): collect(x)
    collect(obj)
    heroes = {str(p["hero_id"]): cat["heroes"][str(p["hero_id"])] for p in obj["players"] if str(p["hero_id"]) in cat["heroes"]}
    for h in heroes.values():
        if h.get("ic"): refs.add(h["ic"])
    for p in obj["players"]:
        for it in p.get("items", []):
            icon = terms.get((it.get("name") or "").lower(), {}).get("ic")
            if icon: refs.add(icon)
    data = {"r": obj, "expires": expires, "terms": terms, "heroes": heroes,
            "icons": {k: cat["icons"][k] for k in refs if k in cat["icons"]}}
    payload = compact(data).decode().replace("<", "\\u003c").replace(">", "\\u003e").replace("&", "\\u0026")
    return ((ROOT / "viewer.html").read_text(encoding="utf8")
            .replace("https://dota2.tydesc.com/#view=report", html.escape(GUIDE_URL, quote=True) + "/#view=report")
            .replace("__SNAPSHOT__", payload).encode())


def application(env, start):
    path, method = env.get("PATH_INFO", "/"), env["REQUEST_METHOD"]
    origin = env.get("HTTP_ORIGIN", "")
    headers = SECURITY[:]
    mime, status = "application/json; charset=utf-8", "200 OK"
    if origin in ORIGINS:
        headers.extend([("Access-Control-Allow-Origin", origin), ("Vary", "Origin")])
    try:
        match = re.fullmatch(r"/api/reports/([A-Za-z0-9_-]{22})", path)
        if path == "/api/plaza" or path == "/api/publications" or path.startswith(("/api/publications/","/s/")):
            import publications
            status, mime, body, extra = publications.dispatch(env)
            headers.extend(extra)
        elif method == "OPTIONS" and (path == "/api/reports" or match):
            if origin not in ORIGINS: raise Problem("403 Forbidden", "来源未获准。")
            headers.extend([("Access-Control-Allow-Methods", "POST, DELETE, OPTIONS"),
                            ("Access-Control-Allow-Headers", "Content-Type, Authorization"), ("Access-Control-Max-Age", "600")])
            status, body = "204 No Content", b""
        elif path == "/api/reports" and method == "POST":
            if origin not in ORIGINS: raise Problem("403 Forbidden", "请在图鉴官网发布战报。")
            if env.get("CONTENT_TYPE", "").split(";")[0].strip().lower() != "application/json":
                raise Problem("415 Unsupported Media Type", "仅接受 JSON 战报。")
            length = env.get("CONTENT_LENGTH") or ""
            if not length.isascii() or not length.isdigit() or len(length) > 9 or not 0 < int(length) <= MAX_BODY:
                raise Problem("413 Payload Too Large", "战报不可为空，且不得超过 128 KiB。")
            body, status = compact(store(read_snapshot(env["wsgi.input"].read(int(length))))), "201 Created"
        elif match and method == "DELETE":
            if origin not in ORIGINS: raise Problem("403 Forbidden", "来源未获准。")
            revoke(match[1], env.get("HTTP_AUTHORIZATION"))
            status, body = "204 No Content", b""
        elif path.startswith("/r/") and method in ("GET", "HEAD"):
            mime = "text/html; charset=utf-8"
            if not ID.fullmatch(path[3:]):
                raise Problem("404 Not Found", "这份战报不存在、已到期或已被撤回。")
            body = reader(*fetch(path[3:]))
        elif path in ("/viewer-v1.css", "/viewer-v1.js", "/report-reader-v2.js","/publication-v1.js","/publication-v1.css","/publication-codec-v1.js") and method in ("GET", "HEAD"):
            mime = ("text/css" if path.endswith("css") else "text/javascript") + "; charset=utf-8"
            headers = [(k,v) for k,v in headers if k != "Cache-Control"] + [("Cache-Control","public, max-age=3600, no-transform")]
            body = (ROOT / ("viewer-v1.js" if path=="/report-reader-v2.js" else path[1:])).read_bytes()
        elif path == "/healthz" and method in ("GET", "HEAD"):
            with closing(connect()) as db:
                db.execute("SELECT id FROM reports LIMIT 1").fetchone()
                db.execute("SELECT id FROM publications LIMIT 1").fetchone()
            catalog()
            body = b'{"ok":true}'
        elif path == "/" and method in ("GET", "HEAD"):
            mime, body = "text/html; charset=utf-8", message_page("迷乱奇境 · 战报分享", "从图鉴的「分享战报」打开完整战报链接。")
        else:
            raise Problem("404 Not Found", "没有这份资源。")
    except Problem as e:
        status = e.status
        if path.startswith("/s/"): mime = "text/html; charset=utf-8"
        body = message_page("无法查看作品" if path.startswith("/s/") else "无法查看战报", e.message) if mime.startswith("text/html") else compact({"error":e.message})
    except sqlite3.OperationalError:
        status = "503 Service Unavailable"
        msg = "战报服务暂时不可用，请稍后重试。"
        body = message_page("战报服务暂时不可用", msg) if mime.startswith("text/html") else compact({"error": msg})
    if not status.startswith("204"):
        headers.extend([("Content-Type", mime), ("Content-Length", str(len(body)))])
    policy="default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; base-uri 'none'; form-action 'none'; frame-ancestors 'none'"
    if path.startswith("/s/"): policy+="; connect-src 'self'"  # 本篇作品的举报操作
    headers.append(("Content-Security-Policy",policy))
    start(status, headers)
    return [b"" if method == "HEAD" else body]


def message_page(title, message):
    return ('<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">'
            '<link rel="stylesheet" href="/viewer-v1.css"><title>'+html.escape(title)+'</title><main><h1>'+html.escape(title)+'</h1><p>'+
            html.escape(message)+'</p><a href="'+html.escape(GUIDE_URL, quote=True)+'/#view=report">打开迷乱奇境图鉴</a></main></html>').encode()


if __name__ == "__main__":
    if sys.argv[1:] == ["init"]: initialize()
    elif sys.argv[1:] == ["prune"]: prune()
    else: raise SystemExit("Usage: app.py init | prune")
