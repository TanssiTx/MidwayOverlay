import copy
from contextlib import closing
import io
import json
import sqlite3
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import app

class GuideCatalog(unittest.TestCase):
    def test_service_urls_are_root_origins_only(self):
        self.assertEqual("https://codex.example.org", app.service_origin("guide","https://CODEX.example.org:443/"))
        self.assertEqual("http://127.0.0.1:18732", app.service_origin("share","http://127.0.0.1:18732"))
        for bad in ("", "https://", "http://example.org", "https://user:pass@example.org/",
                    "https://example.org/path", "https://example.org:70000", "https://example.org/?key=private",
                    "https://example.org/#bad", "https://example.org/../", "https://example.org:0"):
            with self.subTest(bad=bad), self.assertRaisesRegex(ValueError, "MWMR_GUIDE_URL") as result:
                app.service_origin("MWMR_GUIDE_URL",bad)
            self.assertNotIn("private",str(result.exception))

    def test_offline_html_uses_data_only_and_preserves_item_mapping(self):
        guide = {"meta":{"clientBuildId":"1","heroStatsBuildId":"1"},
                 "reportCatalog":{"entries":{"ABC":{"n":"词条","eid":"ev-13"}},"items":{"7":"gear"},"heroes":{}},
                 "items":[{"id":"ev-13","cat":"event","name":"奇遇"}],
                 "equipment":[{"key":"gear","name":"装备","icon":"g"}],
                 "stages":[],"bosses":[],"bonusRounds":[],"enemyUnits":{},"assets":{"g":"https://example.org/icon"}}
        with tempfile.TemporaryDirectory() as td, patch.object(app,"CATALOG",Path(td)/"guide.html"):
            app.catalog.cache_clear()
            self.addCleanup(app.catalog.cache_clear)
            app.CATALOG.write_text('<script id="codex-data" type="application/json">'+json.dumps(guide)+'</script>',encoding="utf8")
            cat = app.catalog()
            self.assertTrue(cat["terms"]["abc"]["cost"])
            self.assertEqual(cat["terms"]["itemid:7"]["n"],"装备")
            self.assertEqual(cat["icons"],{})
            app.catalog.cache_clear()
            app.CATALOG.write_text('<html></html>',encoding="utf8")
            with self.assertRaisesRegex(ValueError,"缺少图鉴数据"):
                app.catalog()


class Reports(unittest.TestCase):
    def setUp(self):
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.addCleanup(patch.stopall)
        patch.object(app,"DB",str(Path(temp.name)/"reports.db")).start()
        patch.object(app,"catalog",return_value={"terms":{},"heroes":{},"icons":{}}).start()
        app.initialize()
        self.obj=json.loads((Path(__file__).resolve().parents[1]/"tests/fixtures/settlement.json").read_text(encoding="utf8"))
        self.obj.pop("match_id")
        self.obj["selected_slot"]=1

    def call(self,method,path,body=None,**options):
        data=app.compact(body) if body is not None else b""
        env=dict(REQUEST_METHOD=method,PATH_INFO=path,HTTP_ORIGIN="https://dota2.tydesc.com",CONTENT_TYPE="application/json",
                 CONTENT_LENGTH=str(len(data)))
        env.update(options);env["wsgi.input"]=io.BytesIO(data)
        result=[]
        raw=b"".join(app.application(env,lambda status,headers:result.extend([int(status[:3]),dict(headers)])))
        return *result,raw

    def test_publish_read_revoke(self):
        status,headers,body=self.call("POST","/api/reports",self.obj)
        self.assertEqual((status,headers["Access-Control-Allow-Origin"]),(201,"https://dota2.tydesc.com"))
        r=json.loads(body); path="/r/"+r["id"]
        status,h,read=self.call("GET",path)
        self.assertEqual(status,200);self.assertIn("no-store",h["Cache-Control"]);self.assertNotIn(r["revokeToken"].encode(),read)
        self.assertNotIn(b'"match_id"',read);self.assertIn(b"hoodwink_acorn_shot",read)
        self.assertEqual(self.call("DELETE","/api/reports/"+r["id"])[0],403)
        self.assertEqual(self.call("DELETE","/api/reports/"+r["id"],HTTP_AUTHORIZATION="Bearer "+r["revokeToken"])[0],204)
        self.assertEqual(self.call("GET",path)[0],404)

    def test_limits_and_privacy(self):
        self.assertEqual(self.call("POST","/api/reports",self.obj,HTTP_ORIGIN="null")[0],403)
        self.assertEqual(self.call("POST","/api/reports",self.obj,CONTENT_LENGTH="131073")[0],413)
        self.assertEqual(self.call("POST","/api/reports",self.obj,CONTENT_TYPE="text/plain")[0],415)
        for mutate in (lambda o:o.update(match_id="771122"),lambda o:o["players"][0].update(account_id=1),
                       lambda o:o["players"][1]["items"][0].update(name="玩家名字"),lambda o:o.update(selected_slot=99)):
            bad=copy.deepcopy(self.obj);mutate(bad)
            self.assertEqual(self.call("POST","/api/reports",bad)[0],400)
        with patch.object(app,"MAX_STORE",32): self.assertEqual(self.call("POST","/api/reports",self.obj)[0],507)
        self.assertEqual(self.call("OPTIONS","/api/reports")[0],204)
        self.assertEqual(self.call("GET","/api/reports")[0],404)

    def test_expiry_even_before_cleanup(self):
        receipt=json.loads(self.call("POST","/api/reports",self.obj)[2])
        with closing(sqlite3.connect(app.DB)) as db, db:db.execute("UPDATE reports SET expires=1")
        self.assertEqual(self.call("GET","/r/"+receipt["id"])[0],404)
        app.prune()
        with closing(sqlite3.connect(app.DB)) as db:self.assertEqual(db.execute("SELECT COUNT(*) FROM reports").fetchone()[0],0)

    def test_mixed_case_affixes_and_http_edge_cases(self):
        mixed_key="item_dark_carnival_affix_hoodwink_acorn_shot_AbilityCooldown_AbilityManaCost"
        cat={"terms":{mixed_key.lower():{"n":"爆栗出击 · 冷却 / 魔耗","pr":[["cd","冷却缩减（%）",["10","15","20","25"]]]}},
             "heroes":{},"icons":{}}
        with patch.object(app,"catalog",return_value=cat):
            obj=copy.deepcopy(self.obj)
            obj["players"][1]["items"][0]["affixes"].append({"entry_number":2,"name":mixed_key,"level":4,"bonus_pct":0,"eldritch_affix":""})
            status,headers,body=self.call("POST","/api/reports",obj,CONTENT_TYPE="Application/JSON ; charset=utf-8")
            self.assertEqual(status,201)
            r=json.loads(body)
            status,h,html_body=self.call("GET","/r/"+r["id"])
            self.assertEqual(status,200)
            self.assertIn("爆栗出击 · 冷却 / 魔耗".encode("utf8"),html_body)
            status,h,del_body=self.call("DELETE","/api/reports/"+r["id"],HTTP_AUTHORIZATION="Bearer "+r["revokeToken"])
            self.assertEqual(status,204)
            self.assertNotIn("Content-Length",h)
            self.assertNotIn("Content-Type",h)
        status,h,short_body=self.call("GET","/r/short")
        self.assertEqual(status,404)
        self.assertTrue(h["Content-Type"].startswith("text/html"))
        self.assertIn(b"<!doctype html>",short_body)
        bad_neg=copy.deepcopy(self.obj);bad_neg["event"]["ascension_level"]=-1
        self.assertEqual(self.call("POST","/api/reports",bad_neg)[0],400)
        bad_time=copy.deepcopy(self.obj);bad_time["event"]["game_time"]=-10
        self.assertEqual(self.call("POST","/api/reports",bad_time)[0],400)

    def test_custom_public_and_guide_domains(self):
        with patch.multiple(
            app,
            PUBLIC="https://share.example.org",
            GUIDE_URL="https://guide.example.org",
            ORIGINS={"https://share.example.org", "https://guide.example.org"},
        ):
            self.assertEqual(self.call("POST", "/api/reports", self.obj, HTTP_ORIGIN="https://dota2.tydesc.com")[0], 403)
            status, headers, body = self.call("POST", "/api/reports", self.obj, HTTP_ORIGIN="https://guide.example.org")
            self.assertEqual((status, headers["Access-Control-Allow-Origin"]), (201, "https://guide.example.org"))
            r = json.loads(body)
            self.assertTrue(r["url"].startswith("https://share.example.org/r/"))
            status, _, read_html = self.call("GET", "/r/" + r["id"])
            self.assertEqual(status, 200)
            self.assertIn(b"https://guide.example.org/#view=report", read_html)
            status, _, not_found_html = self.call("GET", "/r/short")
            self.assertEqual(status, 404)
            self.assertIn(b"https://guide.example.org/#view=report", not_found_html)

if __name__=="__main__":unittest.main()
