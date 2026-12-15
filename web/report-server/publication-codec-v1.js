// Shared by the offline guide and the small public reader. Project fields before any network operation.
const PublicationCodec = (() => {
  'use strict';
  const format='midway-publication-v1', fileFormat='midway-publication-file-v1', packageFormat='midway-build-package-v1';
  const fail=m=>{throw Error(m);}, isObj=v=>v && typeof v==='object' && !Array.isArray(v);
  const code=k=>typeof k==='string' && /^[A-Za-z][A-Za-z_0-9-]{0,127}$/.test(k);
  const numeric=(v,a,b)=>Number.isInteger(v)&&v>=a&&v<=b;
  const copy=(o,nums='',keys='',bools='')=>{
    if(!isObj(o))fail('文件中的记录格式有误。');
    const out={};
    for(const k of nums.split(' ').filter(Boolean))if(Object.hasOwn(o,k)){
      const v=o[k];if(v!==null && (!Number.isFinite(v)||Math.abs(v)>1e12))fail('数值字段无效。');out[k]=v;
    }
    for(const k of keys.split(' ').filter(Boolean))if(Object.hasOwn(o,k)){
      if(o[k]!=='' && !code(o[k]))fail('游戏数据键无效。');out[k]=o[k];
    }
    for(const k of bools.split(' ').filter(Boolean))if(Object.hasOwn(o,k)){
      if(o[k]!==null && typeof o[k]!=='boolean')fail('标记字段无效。');out[k]=o[k];
    }
    return out;
  };
  const arr=(v,fn,n)=>{if(!Array.isArray(v)||v.length>n)fail('记录列表过长或格式无效。');return v.map(fn);};
  const numbered=(v,fn,max)=>{if(!isObj(v)||Object.keys(v).length>max)fail('记录序号无效。');
    return Object.fromEntries(Object.entries(v).map(([k,x])=>{if(!/^\d{1,3}$/.test(k))fail('记录序号无效。');return [k,fn(x)];}));};
  const named=o=>copy(o,'level','name');
  const sources=o=>copy(o,'value','unit ability','is_hero');
  function report(r,slot){
    if(!isObj(r)||!['midway-settlement-v1','midway-build-basic-v1'].includes(r.guide_format)||
       !['basic','detailed'].includes(r.coverage)||!numeric(slot,0,255))fail('没有可公开的队伍战报或来源槽位。');
    const out={...copy(r,'metadata_version event_id replay_build provider_patch'),guide_format:r.guide_format,coverage:r.coverage,selected_slot:slot,
      event:copy(r.event,'ascension_level game_time','event_name','won_game')};
    if(r.guide_format==='midway-build-basic-v1' ? r.coverage!=='basic'||out.event.won_game!=null||out.event.event_name!=null : out.event.event_name!=='dark_carnival')
      fail('战报活动身份与明细类型不符。');
    out.players=arr(r.players,p=>{
      const pl=copy(p,'player_slot hero_id level hero_damage unit_damage boss_damage healing damage_taken creep_kills captain_kills elite_kills deaths tickets_earned active_blessing_points','','has_scepter has_shard');
      if(!numeric(pl.player_slot,0,255)||!numeric(pl.hero_id,0,10000))fail('队员槽位或英雄编号无效。');
      pl.abilities=arr(p.abilities||[],named,128);
      pl.items=arr(p.items||[],i=>({...copy(i,'list_order item_id slot level','name','souvenir affixes_known'),
        affixes:arr(i.affixes||[],a=>copy(a,'entry_number level bonus_pct socket_index','name eldritch_affix'),32)}),128);
      for(const k of ['damage_sources','healing_sources','boss_sources'])pl[k]=arr(p[k]||[],sources,384);
      return pl;
    },10);
    if(new Set(out.players.map(p=>p.player_slot)).size!==out.players.length || !out.players.some(p=>p.player_slot===slot))fail('未找到唯一来源队员。');
    out.rounds=arr(r.rounds||[],d=>({...copy(d,'round stars_earned max_stars gold_earned objective objective_result','encounter_name objective_event_npc'),
      player_gold:numbered(d.player_gold||{},v=>{if(v!=null&&!Number.isFinite(v))fail('金币无效。');return v;},10),
      objective_rewards:numbered(d.objective_rewards||{},rw=>({...copy(rw,'gold_reward','option'),item:numbered(rw.item||{},named,64),augment:numbered(rw.augment||{},named,64)}),10)}),128);
    out.accolades=arr(r.accolades||[],a=>copy(a,'player_id','accolade'),128);return out;
  }
  function build(p){
    if(!isObj(p)||!numeric(p.revision,1,2147483647)||p.heroKey!=null&&!code(p.heroKey))fail('方案英雄或修订号无效。');
    const goals=arr(p.goals,g=>{
      if(!isObj(g)||!numeric(g.kind,0,3)||!numeric(g.quantity,1,99)||!numeric(g.minLevel,1,99)||g.carrierKey!=null&&!code(g.carrierKey))fail('购买目标无效。');
      const keys=arr(g.keys,k=>code(k)?k:fail('目标键无效。'),64);if(!keys.length)fail('目标没有候选项。');
      return {kind:g.kind,keys,quantity:g.quantity,minLevel:g.minLevel,carrierKey:g.carrierKey??null};
    },512);
    if(!goals.length)fail('请先添加至少一个目标或装备。');
    let loadout=null;
    if(p.loadout!=null){
      const l=p.loadout;if(!isObj(l)||!numeric(l.level,1,30)||!Array.isArray(l.slots)||l.slots.length!==6)fail('六格配装格式无效。');
      loadout={level:l.level, slots:l.slots.map(s=>{
        if(s===null)return null;
        if(!isObj(s)||!code(s.itemKey)||!numeric(s.maxSockets,1,8)||!Array.isArray(s.sockets)||s.sockets.length!==s.maxSockets)fail('装备孔位无效。');
        return {itemKey:s.itemKey,maxSockets:s.maxSockets,sockets:s.sockets.map(a=>a===null?null:isObj(a)&&code(a.affixId)&&numeric(a.tier,1,5)?{affixId:a.affixId,tier:a.tier}:fail('强化或档位无效。'))};
      })};
    }
    return {revision:p.revision,heroKey:p.heroKey??null,goals,loadout};
  }
  const plain=(v,max)=>typeof v==='string'&&v.length<=max&&!/[\x00-\x09\x0b-\x1f]|[a-z][a-z0-9+.-]*:\/\/|www\.|[a-z0-9-]+\.[a-z]{2,}(?:\b|\/)|[\w.+-]+@[\w.-]+\.[a-z]{2,}|(?:微信|wechat|vx|qq)\s*[:：号]?\s*[a-z0-9_-]{4,}|[0-9]{9,}/i.test(v);
  function snapshot(p){
    if(!isObj(p)||p.format!==format||!plain(p.title,64)||!p.title.trim()||!plain(p.author,32)||!plain(p.description,360))fail('请填写纯文本标题；标题、说明和署名均不能含比赛号、长账号、网址或联系方式。');
    if(!/^(?:\d{1,12}\/\d{1,12}|unknown)$/.test(p.catalogRevision)||typeof p.catalogRevision!=='string') fail('图鉴版本无效。');
    if(!p.build&&!p.report)fail('没有可发布的内容。');
    return {format,title:p.title.trim(),description:p.description,author:p.author,catalogRevision:p.catalogRevision,
            build:p.build?build(p.build):null,report:p.report?report(p.report,p.report.selected_slot):null};
  }
  function fromFile(obj,rev){
    if(obj?.format===fileFormat){
      if(!/^[A-Za-z0-9_-]{22}$/.test(obj.publicationId))fail('分享编号无效。');return snapshot(obj.publication);
    }
    if(obj?.format===packageFormat){
      const p=obj.plan,match=String(p.origin?.settlement?.match_id??'');
      const title=plain(p.name,64)&&p.name.trim()&&(!match||!p.name.includes(match))?p.name:'我的配装方案';
      return snapshot({format,title,description:'',author:'',catalogRevision:p.catalogRevision||'unknown',
        build:build(p),report:p.origin?report(p.origin.settlement,p.origin.playerSlot):null});
    }
    if(obj?.guide_format) return snapshot({format,title:'队伍战报',description:'',author:'',catalogRevision:rev,
      build:null,report:report(obj,obj.selected_slot??obj.players?.[0]?.player_slot)});
    fail('请选择工具箱方案包、图鉴战报或网站作品文件。');
  }
  function clean(b,isCost){
    b=build(b);b.goals=b.goals.map(g=>g.kind===2?{...g,keys:g.keys.filter(k=>!isCost(k))}:g).filter(g=>g.keys.length);
    if(!b.goals.length)fail('移除负面词条后没有可保存的目标。');
    if(b.loadout)for(const s of b.loadout.slots)if(s)s.sockets=s.sockets.map(a=>a&&isCost(a.affixId)?null:a);
    return b;
  }
  function fromPlayer(p,hero,term){
    const goals=[],slots=Array(6).fill(null);
    function add(kind,k,minLevel=1,carrierKey=null){if(!k)return;const prev=goals.find(g=>g.kind===kind&&g.keys[0]===k&&g.minLevel===minLevel&&g.carrierKey===carrierKey);
      if(prev)prev.quantity++;else goals.push({kind,keys:[k],quantity:1,minLevel,carrierKey});}
    for(const i of p.items||[]){
      const k=i.name || term('itemid:'+i.item_id)?.key;if(!k)continue;
      add(i.souvenir?1:0,k);const sockets=[];
      for(const a of i.affixes||[]){
        add(2,a.name,Math.max(1,a.level||1),k);
        const id=term(a.name)?.eid;if(!id||sockets.length>=8)continue;
        const tier=id==='is-3'?(a.level>=5?5:4):id.startsWith('el-')?1:Math.max(id==='is-5'?2:1,Math.min(5,a.level||1));
        sockets.push({affixId:id,tier});}
      if(!i.souvenir&&numeric(i.slot,0,5)&&!slots[i.slot]){
        while(sockets.length<3)sockets.push(null);slots[i.slot]={itemKey:k,maxSockets:sockets.length,sockets};}
    }
    if(p.has_scepter)add(3,'scepter');if(p.has_shard)add(3,'shard');
    return build({heroKey:hero||null,revision:1,goals,loadout:slots.some(Boolean)?{level:Math.max(1,Math.min(30,p.level||1)),slots}:null});
  }
  function localPackage(b,title,catalogRevision='unknown'){
    return {format:packageFormat,plan:{...b,name:title,id:crypto.randomUUID().replaceAll('-',''),origin:null,catalogRevision}};
  }
  function saveJson(value,name){
    const url=URL.createObjectURL(new Blob([JSON.stringify(value)],{type:'application/json'}));
    const a=document.createElement('a');a.download=name.replace(/[\\/:*?"<>|\x00-\x1f]/g,'-').slice(0,100)+'.midway.json';a.href=url;a.click();
    setTimeout(()=>URL.revokeObjectURL(url),1500);
  }
  return {format,fileFormat,report,build,snapshot,fromFile,clean,fromPlayer,localPackage,saveJson,plain};
})();
