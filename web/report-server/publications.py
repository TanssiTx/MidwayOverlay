"""Immutable public works. Only moderated entries appear in the plaza; no publication expires."""
import gzip
import hashlib
import hmac
import json
import os
import re
import secrets
import time
from contextlib import closing
from urllib.parse import parse_qs

import app

FORMAT = "midway-publication-v1"
FILE_FORMAT = "midway-publication-file-v1"
JSON = "application/json; charset=utf-8"
HTML = "text/html; charset=utf-8"
BAD = "400 Bad Request"
NO_ENTRY = "作品不存在、已撤回或已下架。"
KEY = re.compile(r"[A-Za-z][A-Za-z0-9_-]{0,127}\Z")
CONTACT = re.compile(r"(?:[a-z][a-z0-9+.-]*://|www\.|[a-z0-9-]+\.[a-z]{2,}(?:\b|/)|[\w.+-]+@[\w.-]+\.[a-z]{2,}|(?:微信|wechat|vx|qq)\s*[:：号]?\s*[a-z0-9_-]{4,}|[0-9]{9,})", re.I)
VISIBILITIES = {"link", "plaza"}


def moderate(action, pk=None):
    """作品审核只供主机上的管理程序调用，不提供 HTTP 接口。"""
    with closing(app.connect()) as db, db:
        if action == "queue":
            return [dict(id=i, state=s, flagged=bool(f), title=json.loads(b)["title"], url=app.PUBLIC + "/s/" + i)
                    for i,s,f,b in db.execute("SELECT id,state,flagged,summary FROM publications WHERE state='pending' OR flagged=1 ORDER BY created LIMIT 100")]
        if not app.ID.fullmatch(pk or ""):
            raise ValueError("无效作品 ID")
        if action == "approve":
            cur = db.execute("UPDATE publications SET state='listed',flagged=0 WHERE id=? AND state='pending'", (pk,))
        elif action == "decline":
            cur = db.execute("UPDATE publications SET state='link',flagged=0 WHERE id=? AND state='pending'", (pk,))
        elif action == "dismiss":
            cur = db.execute("UPDATE publications SET flagged=0 WHERE id=? AND flagged=1", (pk,))
        elif action == "block":
            cur = db.execute("UPDATE publications SET state='blocked',flagged=0 WHERE id=? AND state!='blocked'", (pk,))
        elif action == "purge":
            db.execute("BEGIN IMMEDIATE")
            owner = db.execute("SELECT owner FROM publications WHERE id=? AND state='blocked'", (pk,)).fetchone()
            if not owner:
                raise ValueError("仅允许清除已下架作品。")
            db.execute("INSERT OR REPLACE INTO publication_withdrawals VALUES(?,?)", (owner[0], int(time.time()) + 86400))
            db.execute("DELETE FROM publication_filters WHERE id=?", (pk,))
            cur = db.execute("DELETE FROM publications WHERE id=?", (pk,))
        else:
            raise ValueError("无效操作")
        if not cur.rowcount:
            raise ValueError("作品不存在，或当前状态不支持此操作")
        return {"id": pk, "action": action}


def initialize(db):
    db.execute("""CREATE TABLE IF NOT EXISTS publications(
        id TEXT PRIMARY KEY, owner BLOB UNIQUE NOT NULL, created INTEGER NOT NULL,
        state TEXT NOT NULL CHECK(state IN ('link','pending','listed','blocked')),
        intent TEXT NOT NULL, flagged INTEGER NOT NULL DEFAULT 0, kind TEXT NOT NULL,
        summary BLOB NOT NULL, body BLOB NOT NULL)""")
    db.execute("CREATE INDEX IF NOT EXISTS publication_latest ON publications(state,created DESC,id DESC)")
    db.execute("""CREATE TABLE IF NOT EXISTS publication_filters(
        id TEXT NOT NULL, hero TEXT NOT NULL, souvenir TEXT NOT NULL,
        PRIMARY KEY(id,hero,souvenir)) WITHOUT ROWID""")
    db.execute("CREATE INDEX IF NOT EXISTS publication_filter_lookup ON publication_filters(hero,souvenir,id)")
    db.execute("CREATE TABLE IF NOT EXISTS publication_withdrawals(owner BLOB PRIMARY KEY, until INTEGER NOT NULL)")


def submissions_open():
    return os.environ.get("MWMR_PLAZA_SUBMISSIONS") == "1"


def require(test, message="作品格式或字段无效。"):
    if not test:
        raise app.Problem(BAD, message)


def obj(value, keys):
    require(isinstance(value, dict) and set(value) == set(keys.split()))


def integer(v, low, high):
    return type(v) is int and low <= v <= high


def text_ok(v, limit, required=False):
    return (isinstance(v, str) and len(v) <= limit and (not required or v.strip())
            and all(ord(c) >= 32 or c == "\n" for c in v) and not CONTACT.search(v))


def key(v):
    return isinstance(v, str) and KEY.fullmatch(v) is not None


def check_build(b):
    obj(b, "revision heroKey goals loadout")
    require(integer(b["revision"], 1, 2147483647) and (b["heroKey"] is None or key(b["heroKey"])))
    goals = b["goals"]
    require(isinstance(goals,list) and 0 < len(goals) <= 512,"方案须有 1 至 512 项目标。")
    for g in goals:
        obj(g, "kind keys quantity minLevel carrierKey")
        require(integer(g["kind"],0,3) and isinstance(g["keys"],list) and 0 < len(g["keys"]) <= 64 and
                all(key(k) for k in g["keys"]) and integer(g["quantity"],1,99) and integer(g["minLevel"],1,99) and
                (g["carrierKey"] is None or key(g["carrierKey"])))
    if b["loadout"] is None:
        return
    load = b["loadout"]
    obj(load,"level slots")
    require(integer(load["level"],1,30) and isinstance(load["slots"],list) and len(load["slots"]) == 6)
    for s in load["slots"]:
        if s is None: continue
        obj(s,"itemKey maxSockets sockets")
        require(key(s["itemKey"]) and integer(s["maxSockets"],1,8) and isinstance(s["sockets"],list) and len(s["sockets"])==s["maxSockets"])
        for a in s["sockets"]:
            if a is not None:
                obj(a,"affixId tier")
                require(key(a["affixId"]) and integer(a["tier"],1,5))


def check_report(r):
    # Extend the old report schema locally; never loosen the /api/reports contract.
    version = lambda v: v is None or integer(v,0,2147483647)
    schema = dict(app.SCHEMA, guide_format=lambda v: v in ("midway-settlement-v1","midway-build-basic-v1"),
                  metadata_version=version,event_id=app.NI,replay_build=version,provider_patch=version)
    schema["players"] = [10,dict(app.player,items=[128,dict(app.item,affixes_known=app.B,
                                                             affixes=[32,dict(app.affix,socket_index=app.NI)])])]
    try:
        app.validate(r,schema)
        require(set(app.SCHEMA) <= set(r))
        slots = [p["player_slot"] for p in r["players"]]
        require(len(slots) == len(set(slots)) and r["selected_slot"] in slots and all("hero_id" in p for p in r["players"]))
        if r["guide_format"] == "midway-build-basic-v1":
            require(r["coverage"]=="basic" and "event_name" not in r["event"] and r["event"].get("won_game") is None)
        else:
            require(r["event"].get("event_name")=="dark_carnival")
            require(r.get("event_id") in (None,54),"战报活动编号与迷乱奇境不符。")
        for p in r["players"]:
            for item in p.get("items",[]):
                require(not (item.get("affixes_known") is False and item.get("affixes")))
    except (ValueError,TypeError,KeyError):
        raise app.Problem(BAD,"战报包含非公开字段、未知格式或无效队员。") from None


def validate_publication(p):
    obj(p,"format title description author catalogRevision build report")
    require(p["format"]==FORMAT)
    require(text_ok(p["title"],64,True) and text_ok(p["description"],360) and text_ok(p["author"],32),
            "请使用纯文本标题（1–64 字）、说明（最多 360 字）和署名（最多 32 字）；不要填写比赛号、长账号、网址或联系方式。")
    require(isinstance(p["catalogRevision"],str) and re.fullmatch(r"(?:\d{1,12}/\d{1,12}|unknown)",p["catalogRevision"]))
    require(p["build"] is not None or p["report"] is not None,"没有选择要分享的内容。")
    if p["build"] is not None: check_build(p["build"])
    if p["report"] is not None: check_report(p["report"])


def preview(p):
    build, report = p["build"],p["report"]
    cat = app.catalog()
    filters=set()
    def add(hero, souvenirs):
        # Empty souvenir covers hero-only matches. Both predicates refer to the same hero.
        filters.update((hero or "",s) for s in ["",*souvenirs] if s is not None)
    if report:
        for player in report["players"]:
            add(cat["heroes"].get(str(player["hero_id"]),{}).get("k"),[i["name"] for i in player.get("items",[]) if i.get("souvenir") and i.get("name")])
    if build:
        goals=build["goals"]
        relics=[k for g in goals if g["kind"]==1 for k in g["keys"]]
        add(build["heroKey"],relics)
        slots=(build["loadout"] or {}).get("slots",[])
        items=[s["itemKey"] for s in slots if s] or [g["keys"][0] for g in goals if g["kind"]==0]
        hero=build["heroKey"]
    else:
        player=next(pl for pl in report["players"] if pl["player_slot"]==report["selected_slot"])
        hero=cat["heroes"].get(str(player["hero_id"]),{}).get("k")
        items=[i.get("name") for i in player.get("items",[]) if not i.get("souvenir") and 0 <= (i.get("slot") if i.get("slot") is not None else -1) < 6 and i.get("name")]
        relics=[i["name"] for i in player.get("items",[]) if i.get("souvenir") and i.get("name")]
    kind="bundle" if build and report else "build" if build else "report"
    return kind, dict(kind=kind,title=p["title"],author=p["author"],description=p["description"][:140],hero=hero,
                      items=items[:6],souvenirs=relics[:4],players=len(report["players"]) if report else 0,
                      coverage=report["coverage"] if report else None), filters


def read_body(env):
    if env.get("CONTENT_TYPE","").split(";")[0].strip().lower()!="application/json":
        raise app.Problem("415 Unsupported Media Type","仅接受 JSON。")
    length=env.get("CONTENT_LENGTH","")
    if not re.fullmatch(r"[0-9]{1,8}",length) or not 0<int(length)<=app.MAX_BODY:
        raise app.Problem("413 Payload Too Large","作品超过 128 KiB 或为空。可改发本地方案包。")
    try: return json.loads(env["wsgi.input"].read(int(length)))
    except (ValueError,UnicodeError,RecursionError): raise app.Problem(BAD,"无法读取作品 JSON。") from None


def owner_hash(env):
    auth=env.get("HTTP_AUTHORIZATION","")
    if not re.fullmatch(r"Bearer [A-Za-z0-9_-]{43}",auth):
        raise app.Problem("403 Forbidden","缺少有效的作品管理凭据。")
    return hashlib.sha256(auth[7:].encode("ascii")).digest()


def receipt(pk,state):
    return {"id":pk,"state":state,"url":"/s/"+pk}


def create(env):
    digest=owner_hash(env)
    data=read_body(env)
    obj(data,"visibility publication")
    vis,p=data["visibility"],data["publication"]
    require(isinstance(vis,str) and vis in VISIBILITIES)
    validate_publication(p)
    canonical=json.dumps(p,sort_keys=True,ensure_ascii=False,separators=(",",":"),allow_nan=False).encode()
    body=gzip.compress(canonical,mtime=0)
    kind,summary,tags=preview(p)
    require(len(tags)<=512,"此作品的筛选组合超过 512 项。可改发本地文件。")
    now=int(time.time())
    with closing(app.connect()) as db, db:
        db.execute("BEGIN IMMEDIATE")
        old=db.execute("SELECT id,state,body,intent FROM publications WHERE owner=?",(digest,)).fetchone()
        if old:
            if gzip.decompress(old[2])!=canonical or old[3]!=vis:
                raise app.Problem("409 Conflict","同一次发布的内容发生了变化，请重新预览并发布。")
            return receipt(old[0],old[1])
        db.execute("DELETE FROM publication_withdrawals WHERE until<=?",(now,))
        if db.execute("SELECT 1 FROM publication_withdrawals WHERE owner=?",(digest,)).fetchone():
            raise app.Problem("410 Gone","这次发布已撤回。")
        if os.environ.get("MWMR_PUBLICATION_WRITES","1")!="1":
            raise app.Problem("503 Service Unavailable","已暂停新发布。现有作品仍可阅读或撤回。")
        if vis=="plaza" and not submissions_open():
            raise app.Problem("503 Service Unavailable","广场暂未开放投稿，可主动改为仅链接分享。")
        db.execute("DELETE FROM reports WHERE expires<=?",(now,))
        app.check_budget(db,len(body))
        pk=secrets.token_urlsafe(16)
        state="pending" if vis=="plaza" else "link"
        db.execute("INSERT INTO publications(id,owner,created,state,intent,kind,summary,body) VALUES(?,?,?,?,?,?,?,?)",
                   (pk,digest,now,state,vis,kind,app.compact(summary),body))
        db.executemany("INSERT INTO publication_filters VALUES(?,?,?)",[(pk,h,s) for h,s in tags])
    return receipt(pk,state)


def fetch(pk):
    with closing(app.connect()) as db:
        row=db.execute("SELECT body FROM publications WHERE id=? AND state!='blocked'",(pk,)).fetchone()
    if not row: raise app.Problem("404 Not Found",NO_ENTRY)
    return {"format":FILE_FORMAT,"publicationId":pk,"publication":json.loads(gzip.decompress(row[0]))}


def manage(pk,env,withdraw):
    digest=owner_hash(env)
    with closing(app.connect()) as db, db:
        db.execute("BEGIN IMMEDIATE")
        row=db.execute("SELECT owner,state FROM publications WHERE id=?",(pk,)).fetchone()
        if not row: raise app.Problem("404 Not Found",NO_ENTRY)
        if not hmac.compare_digest(digest,row[0]): raise app.Problem("403 Forbidden","此设备没有这份作品的管理权。")
        if withdraw:
            db.execute("DELETE FROM publication_filters WHERE id=?",(pk,))
            db.execute("DELETE FROM publications WHERE id=?",(pk,))
            db.execute("INSERT OR REPLACE INTO publication_withdrawals VALUES(?,?)",(digest,int(time.time())+86400,))
        elif row[1]!="blocked":
            db.execute("UPDATE publications SET state='link' WHERE id=?",(pk,))


def listing(query):
    params=parse_qs(query,max_num_fields=8)
    require(not params.keys()-{"hero","souvenir","report","cursor"} and all(len(v)==1 for v in params.values()))
    clauses=["p.state='listed'"]; vals=[]
    hero=params.get("hero",[""])[0]; souvenir=params.get("souvenir",[""])[0]
    require((not hero or key(hero)) and (not souvenir or key(souvenir)))
    if hero or souvenir:
        tags=["f.id=p.id"]
        if hero: tags.append("f.hero=?"); vals.append(hero)
        if souvenir: tags.append("f.souvenir=?"); vals.append(souvenir)
        clauses.append("EXISTS(SELECT 1 FROM publication_filters f WHERE "+" AND ".join(tags)+")")
    if "report" in params:
        require(params["report"]==["1"]); clauses.append("p.kind IN ('report','bundle')")
    if "cursor" in params:
        match=re.fullmatch(r"(\d{1,12})\.([A-Za-z0-9_-]{22})",params["cursor"][0])
        require(match,"分页位置无效。"); clauses.append("(p.created,p.id)<(?,?)"); vals.extend((int(match[1]),match[2]))
    with closing(app.connect()) as db:
        rows=db.execute("SELECT p.id,p.created,p.summary FROM publications p WHERE "+" AND ".join(clauses)+
                        " ORDER BY p.created DESC,p.id DESC LIMIT 21",vals).fetchall()
    entries=[dict(json.loads(s),id=i,created=t) for i,t,s in rows[:20]]
    return {"entries":entries,"next":f"{rows[19][1]}.{rows[19][0]}" if len(rows)>20 else None,"submissionsOpen":submissions_open()}


def reader(file):
    p=file["publication"]; cat=app.catalog(); terms={}; refs=set()
    def collect(x):
        if isinstance(x,str):
            k=x.lower()
            if k in cat["terms"]:
                t=cat["terms"][k]; terms[k]=t
                if t.get("ic"): refs.add(t["ic"])
                # Reverse map from a game affix to its workshop slot ID for extracting a build.
                if t.get("eid") in cat["terms"]: terms[t["eid"]]=cat["terms"][t["eid"]]
        elif isinstance(x,list):
            for v in x: collect(v)
        elif isinstance(x,dict):
            for v in x.values(): collect(v)
    collect(p)
    for pl in (p["report"] or {}).get("players",[]):
        for item in pl.get("items",[]):
            if item.get("item_id") is not None:
                k="itemid:"+str(item["item_id"]);collect(k)
                if k in terms and terms[k].get("key"): collect(terms[k]["key"])
    heroes={str(pl["hero_id"]):cat["heroes"][str(pl["hero_id"])] for pl in (p["report"] or {}).get("players",[])
            if str(pl["hero_id"]) in cat["heroes"]}
    for h in heroes.values():
        if h.get("ic"): refs.add(h["ic"])
    data=dict(file=file,terms=terms,heroes=heroes,revision=cat.get("revision"),guide=app.GUIDE_URL+"/",icons={k:cat["icons"][k] for k in refs if k in cat["icons"]})
    payload=app.compact(data).decode().replace("<","\\u003c").replace(">","\\u003e").replace("&","\\u0026")
    return ((app.ROOT/"publication.html").read_text(encoding="utf8")
            .replace("https://dota2.tydesc.com/#view=plaza",app.html.escape(app.GUIDE_URL,quote=True)+"/#view=plaza")
            .replace("__SNAPSHOT__",payload).encode())


def dispatch(env):
    method,path=env["REQUEST_METHOD"],env["PATH_INFO"]
    if method not in ("GET","HEAD") and env.get("HTTP_ORIGIN","") not in {"",*app.ORIGINS}:
        raise app.Problem("403 Forbidden","请使用图鉴官网或工具箱发布。")
    if method=="OPTIONS":
        return "204 No Content",JSON,b"",[("Access-Control-Allow-Methods","GET,POST,DELETE,OPTIONS"),
                                          ("Access-Control-Allow-Headers","Content-Type,Authorization")]
    if method=="POST" and path=="/api/publications":
        return "201 Created",JSON,app.compact(create(env)),[]
    if method=="GET" and path=="/api/publications/receipt":
        digest=owner_hash(env)
        with closing(app.connect()) as db:
            row=db.execute("SELECT id,state FROM publications WHERE owner=?",(digest,)).fetchone()
        if not row: raise app.Problem("404 Not Found","未找到有效发布回执。")
        return "200 OK",JSON,app.compact(receipt(*row)),[]
    if path=="/api/plaza" and method in ("GET","HEAD"):
        try: page=listing(env.get("QUERY_STRING",""))
        except ValueError: raise app.Problem(BAD,"筛选条件无效。") from None
        return "200 OK",JSON,app.compact(page),[]
    m=re.fullmatch(r"/(api/publications|s)/([A-Za-z0-9_-]{22})(?:/(flag|unlist|manage))?",path)
    if not m: raise app.Problem("404 Not Found",NO_ENTRY)
    bucket,pk,action=m.groups()
    if bucket=="api/publications" and action=="manage" and method=="GET":
        digest=owner_hash(env)
        with closing(app.connect()) as db:
            row=db.execute("SELECT owner,state FROM publications WHERE id=?",(pk,)).fetchone()
        if not row: raise app.Problem("404 Not Found",NO_ENTRY)
        if not hmac.compare_digest(digest,row[0]): raise app.Problem("403 Forbidden","此设备没有这份作品的管理权。")
        return "200 OK",JSON,app.compact(receipt(pk,row[1])),[]
    if not action and method in ("GET","HEAD"):
        doc=fetch(pk)
        return ("200 OK",HTML,reader(doc),[]) if bucket=="s" else ("200 OK",JSON,app.compact(doc),[])
    if bucket=="api/publications" and ((not action and method=="DELETE") or (action=="unlist" and method=="POST")):
        manage(pk,env,method=="DELETE"); return "204 No Content",JSON,b"",[]
    if bucket=="api/publications" and action=="flag" and method=="POST":
        with closing(app.connect()) as db, db:
            if not db.execute("UPDATE publications SET flagged=1 WHERE id=? AND state!='blocked'",(pk,)).rowcount:
                raise app.Problem("404 Not Found",NO_ENTRY)
        return "204 No Content",JSON,b"",[]
    raise app.Problem("405 Method Not Allowed","不支持此操作。")
