import copy
import io
import json
import os
import secrets
import tempfile
import time
import unittest
from pathlib import Path
from unittest.mock import patch
from urllib.parse import urlencode

import app
from publications import moderate

class Publications(unittest.TestCase):
    def setUp(self):
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup);self.addCleanup(patch.stopall)
        patch.object(app,"DB",str(Path(temp.name)/"pub.sqlite3")).start()
        patch.dict(os.environ,{"MWMR_PLAZA_SUBMISSIONS":"1"}).start()
        fixture=json.loads((app.ROOT.parent/"tests/fixtures/settlement.json").read_text(encoding="utf8"))
        fixture.pop("match_id");fixture["selected_slot"]=1
        self.report=fixture
        self.hero=lambda slot: "npc_dota_hero_test"+str(slot)
        cat={"heroes":{str(p["hero_id"]):{"k":self.hero(p["player_slot"]),"n":"测试英雄","ic":"hero:test"} for p in fixture["players"]},
             "terms":{},"icons":{}}
        patch.object(app,"catalog",return_value=cat).start()
        app.initialize()
        self.build={"heroKey":self.hero(0),"revision":1,"goals":[{"kind":1,"keys":["item_dark_carnival_relic_first"],"quantity":1,"minLevel":1,"carrierKey":None}],"loadout":None}
        self.pub={"format":"midway-publication-v1","catalogRevision":"unknown","title":"本机测试 · 双方案","author":"","description":"用于测试","build":self.build,"report":self.report}
        self.token=secrets.token_urlsafe(32)
    def call(self,method,path,data=None,token=None,origin=None,**extra):
        path,_,query=path.partition("?"); raw=app.compact(data) if data is not None else b""
        env=dict(REQUEST_METHOD=method,PATH_INFO=path,QUERY_STRING=query,CONTENT_LENGTH=str(len(raw)),CONTENT_TYPE="application/json")
        if token: env["HTTP_AUTHORIZATION"]="Bearer "+token
        if origin is not None: env["HTTP_ORIGIN"]=origin
        env.update(extra);env["wsgi.input"]=io.BytesIO(raw)
        result=[]; raw=b"".join(app.application(env,lambda status,h:result.extend([int(status[:3]),dict(h)])))
        return result[0],json.loads(raw) if raw and result[1].get("Content-Type","").startswith("application/json") else raw
    def create(self,visibility="link",pub=None,token=None,**extra):
        return self.call("POST","/api/publications",{"visibility":visibility,"publication":self.pub if pub is None else pub},token or self.token,**extra)
    def entries(self,**params): return self.call("GET","/api/plaza?"+urlencode(params))[1]["entries"]
    def test_self_hosted_reader_and_receipts_use_configured_services(self):
        guide, service = "https://guide.example.org", "https://share.example.org:8443"
        with patch.multiple(app, PUBLIC=service, GUIDE_URL=guide, ORIGINS={guide,service}):
            self.assertEqual(self.create(origin="https://dota2.tydesc.com")[0],403)
            status, receipt = self.create(origin=guide)
            self.assertEqual(status,201)
            status, page = self.call("GET","/s/"+receipt["id"])
            self.assertEqual(status,200)
            self.assertIn((guide+"/#view=plaza").encode(),page)
            self.assertIn(('"guide":"'+guide+'/"').encode(),page)
            self.assertNotIn(b"dota2.tydesc.com",page)
            self.assertEqual(self.call("GET","/api/publications/receipt",token=self.token,origin=guide)[1],receipt)
            self.assertEqual(self.call("DELETE","/api/publications/"+receipt["id"],token=self.token,origin=guide)[0],204)
    def test_duplicate_retry_review_expiry_independence_and_withdrawal(self):
        status,r=self.create("plaza"); self.assertEqual((status,r["state"]),(201,"pending"))
        pk=r["id"];path="/api/publications/"+pk
        self.assertEqual(self.create("plaza")[1],r)
        self.assertEqual(self.create("link")[0],409)
        self.assertEqual(self.call("GET","/api/publications/receipt",token=self.token)[1],r)
        self.assertEqual(self.entries(),[])
        self.assertEqual(self.call("GET",r["url"])[0],200)
        moderate("approve",pk);self.assertEqual([x["id"] for x in self.entries()],[pk])
        status,old=self.call("POST","/api/reports",self.report,origin="https://dota2.tydesc.com")
        self.assertEqual(status,201)
        with patch("time.time",return_value=time.time()+86400*366):
            app.prune()
            self.assertEqual(self.call("GET","/r/"+old["id"])[0],404)
            self.assertEqual(self.entries()[0]["id"],pk)
            self.assertEqual(self.call("GET",path)[1]["publication"],self.pub)
        self.assertEqual(self.call("DELETE",path,token=secrets.token_urlsafe(32))[0],403)
        self.assertEqual(self.call("POST",path+"/unlist",token=self.token)[0],204)
        self.assertFalse(self.entries());self.assertEqual(self.call("GET",path)[0],200)
        self.assertEqual(self.call("DELETE",path,token=self.token)[0],204)
        self.assertEqual(self.call("GET",path)[0],404);self.assertEqual(self.call("GET",r["url"])[0],404)
        self.assertEqual(self.create("plaza")[0],410)
    def test_same_player_filters_and_moderation(self):
        self.pub["report"]["players"][1]["items"].append({"name":"item_dark_carnival_relic_second","souvenir":True})
        pk=self.create("plaza")[1]["id"];moderate("approve",pk)
        self.assertEqual(len(self.entries(hero=self.hero(0),souvenir="item_dark_carnival_relic_first",report="1")),1)
        self.assertEqual(len(self.entries(hero=self.hero(1),souvenir="item_dark_carnival_relic_second")),1)
        self.assertFalse(self.entries(hero=self.hero(0),souvenir="item_dark_carnival_relic_second"))
        path="/api/publications/"+pk
        self.assertEqual(self.call("POST",path+"/flag")[0],204);self.assertEqual(moderate("queue")[0]["id"],pk)
        with self.assertRaisesRegex(ValueError,"仅允许清除已下架作品"):
            moderate("purge",pk)
        moderate("block",pk);self.assertFalse(self.entries())
        self.assertEqual(self.call("GET",path)[0],404);self.assertEqual(self.call("GET","/s/"+pk)[0],404)
        self.call("POST",path+"/unlist",token=self.token);self.assertEqual(self.call("GET",path)[0],404)
        moderate("purge",pk)
        self.assertEqual(self.call("GET",path)[0],404);self.assertEqual(self.create("plaza")[0],410)
    def test_contract_limits_and_no_implicit_source(self):
        self.report["replay_build"]=27160998
        for mutate in (lambda p:p.update(match_id="12"),lambda p:p["report"].update(start_time=1),
                       lambda p:p["report"]["players"][0].update(account_id=1),lambda p:p["build"].update(id="local"),
                       lambda p:p.update(author="a@b.com"),lambda p:p.update(title="https://example.com"),
                       lambda p:p["build"]["goals"][0].update(keys=["invalid key"]),lambda p:p.update(build=None,report=None)):
            bad=copy.deepcopy(self.pub);mutate(bad);self.assertEqual(self.create(pub=bad)[0],400)
        self.assertEqual(self.create(origin="null")[0],403); self.assertEqual(self.create(CONTENT_LENGTH="131073")[0],413)
        self.assertEqual(self.call("OPTIONS","/api/publications",origin="https://dota2.tydesc.com")[0],204)
        self.assertEqual(self.call("OPTIONS","/api/publications",origin="https://other.invalid")[0],403)
        with patch.dict(os.environ,{"MWMR_PLAZA_SUBMISSIONS":"0"}):
            self.assertEqual(self.create("plaza")[0],503)
            for b,r in [(self.build,None),(None,self.report),(self.build,self.report)]:
                status,added=self.create(pub={**self.pub,"build":b,"report":r},token=secrets.token_urlsafe(32))
                self.assertEqual(status,201)
                status,doc=self.call("GET","/api/publications/"+added["id"])
                self.assertEqual(status,200);self.assertEqual(doc["publication"]["report"],r);self.assertNotIn("expires",doc)
        with patch.dict(os.environ,{"MWMR_PUBLICATION_WRITES":"0"}):
            self.assertEqual(self.create(token=secrets.token_urlsafe(32))[0],503)
            self.assertEqual(self.call("GET","/api/publications/"+added["id"])[0],200)
    def test_budget_shared_in_both_directions_and_cursor(self):
        with patch.object(app,"MAX_ROWS",1):
            self.create();self.assertEqual(self.call("POST","/api/reports",self.report,origin=app.PUBLIC)[0],507)
            self.call("DELETE","/api/publications/"+self.call("GET","/api/publications/receipt",token=self.token)[1]["id"],token=self.token)
            self.assertEqual(self.call("POST","/api/reports",self.report,origin=app.PUBLIC)[0],201)
            self.assertEqual(self.create(token=secrets.token_urlsafe(32))[0],507)
        for i in range(22):
            pk=self.create("plaza",{**self.pub,"report":None,"title":str(i)},secrets.token_urlsafe(32))[1]["id"]
            moderate("approve",pk)
        a=self.call("GET","/api/plaza")[1];b=self.call("GET","/api/plaza?cursor="+a["next"])[1]
        self.assertEqual([len(a["entries"]),len(b["entries"])],[20,2]);self.assertIsNone(b["next"])
        self.assertEqual(len({v["id"] for v in a["entries"]+b["entries"]}),22)
        self.assertEqual(self.call("GET","/api/plaza?cursor=bad")[0],400)
    def test_eight_sockets_and_tier_five_ancient(self):
        good=copy.deepcopy(self.pub)
        good["report"]=None
        good["build"]["loadout"]={"level":26,"slots":[
            {"itemKey":"item_dc_princes_knife","maxSockets":8,"sockets":[{"affixId":"is-1","tier":5}]*8},
            None,None,None,None,None,
        ]}
        self.assertEqual(self.create("link",good,secrets.token_urlsafe(32))[0],201)
        bad_tier=copy.deepcopy(good);bad_tier["build"]["loadout"]["slots"][0]["sockets"][0]["tier"]=6
        self.assertEqual(self.create("link",bad_tier,secrets.token_urlsafe(32))[0],400)
        bad_sock=copy.deepcopy(good);bad_sock["build"]["loadout"]["slots"][0]["maxSockets"]=9;bad_sock["build"]["loadout"]["slots"][0]["sockets"].append(None)
        self.assertEqual(self.create("link",bad_sock,secrets.token_urlsafe(32))[0],400)

if __name__=="__main__":unittest.main()
