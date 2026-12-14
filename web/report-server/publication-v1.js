// A publication can be read in HK without loading the guide, or entirely offline inside the guide.
function mountPublication(host, file, catalog, opts={}) {
  const p=file.publication, b=p.build, r=p.report;
  const esc=v=>String(v??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const term=k=>catalog.terms[(k||'').toLowerCase()], name=k=>term(k)?.n||'图鉴未收录';
  const img=k=>{const src=catalog.icons[term(k)?.ic];return src?'<img class="pub-icon" alt="" src="'+esc(src)+'">':'';};
  const kind=b&&r?'方案＋来源战报':b?'Build 方案':'队伍战报';
  let slot=r?.selected_slot, tab=b?'build':'report';
  const guide=opts.guide||'https://dota2.tydesc.com/';
  const buttons=(b&&r?'<div class="pub-tabs" role="group" aria-label="阅读内容"><button data-page="build" aria-pressed="true">方案</button><button data-page="report" aria-pressed="false">来源战报 · '+r.players.length+' 人</button></div>':'');
  host.innerHTML='<div class="pub-identity"><div class="pub-kicker">迷乱奇境 / '+kind+'</div><h1>'+esc(p.title)+'</h1>'+
    (p.description?'<p>'+esc(p.description)+'</p>':'')+'<small>'+esc(p.author||'匿名玩家')+' · '+(p.catalogRevision==='unknown'?'图鉴版本未提供':'图鉴 '+esc(p.catalogRevision))+'</small></div>'+
    (catalog.revision && p.catalogRevision!=='unknown' && p.catalogRevision!==catalog.revision?'<p class="pub-status">作品与当前图鉴版本不同；数值释义按当前图鉴，原始结算记录保留。</p>':'')+
    buttons+'<section data-part="build"></section><section data-part="report" class="pub-report"></section>'+
    '<div class="pub-actions"><button data-download class="pub-primary">'+(b&&r?'保存方案和战报':b?'保存 Build 方案':'保存匿名战报')+'</button>'+
    (b?'<button data-clean>提取纯净版</button>':'')+(r?'<button data-player-build hidden>从此队员另存 Build</button>':'')+
    (opts.flag?'<button data-flag>举报</button>':'')+'</div><p class="pub-status" role="status"></p>';
  const buildPane=host.querySelector('[data-part="build"]'), reportPane=host.querySelector('[data-part="report"]'), status=host.querySelector('[role="status"]');
  if(b){
    const load=b.loadout, gear=load?.slots||[];
    buildPane.innerHTML='<div class="pub-heading"><h2>'+esc(b.heroKey?name(b.heroKey):'通用方案')+'</h2><span>'+(load?load.level+' 级 · ':'')+'方案 v'+b.revision+'</span></div>'+
      (load?'<div class="pub-slots">'+gear.map((s,i)=>s?'<details><summary>'+img(s.itemKey)+'<b>'+esc(name(s.itemKey))+'</b><small>栏位 '+(i+1)+' · '+s.sockets.filter(Boolean).length+' 条强化</small></summary><ol>'+
        s.sockets.map(a=>'<li>'+(a?esc(name(a.affixId))+' · '+a.tier+' 档':'空孔')+'</li>').join('')+'</ol></details>':'<div class="pub-empty-slot">空装备位 '+(i+1)+'</div>').join('')+'</div>':'<p class="muted">此方案记录购买目标，没有六格配装。</p>')+
      '<div class="pub-heading"><h2>目标顺序</h2><span>'+b.goals.length+' 项</span></div><ol class="pub-goals">'+b.goals.map(g=>'<li><span class="pub-kind">'+['装备','纪念品','强化','升级'][g.kind]+'</span> '+g.keys.map(k=>esc(k==='scepter'?'阿哈利姆神杖':k==='shard'?'阿哈利姆魔晶':name(k))).join(' 或 ')+
        ' ×'+g.quantity+(g.minLevel>1?' · 最低 '+g.minLevel+' 档':'')+(g.carrierKey?' · 装在'+esc(name(g.carrierKey)):'')+'</li>').join('')+'</ol>';
    if(load&&b.heroKey?.startsWith('npc_dota_hero_')){
      const rev=p.catalogRevision==='unknown'?catalog.revision:p.catalogRevision;
      if(rev){
        const tuple=[1,rev,b.heroKey.slice('npc_dota_hero_'.length),load.level,gear.map(s=>s?[s.itemKey,s.sockets.map(a=>a?[a.affixId,a.tier]:null)]:null)];
        const bytes=new TextEncoder().encode(JSON.stringify(tuple));
        const code=btoa(Array.from(bytes,x=>String.fromCharCode(x)).join('')).replace(/\+/g,'-').replace(/\//g,'_').replace(/=+$/,'');
        if(code.length<=8192){const a=document.createElement('a');a.className='pub-link';a.textContent='在六格工坊预览 →';a.href=guide+'#view=builder&b='+code;buildPane.prepend(a);}
      }
    }
  }
  function select(page){tab=page;buildPane.hidden=tab!=='build';reportPane.hidden=tab!=='report';
    host.querySelectorAll('[data-page]').forEach(x=>x.setAttribute('aria-pressed',String(x.dataset.page===tab)));
    const extract=host.querySelector('[data-player-build]');if(extract)extract.hidden=tab!=='report';}
  if(r)mountMatchReader(reportPane,{r,terms:catalog.terms,icons:catalog.icons,heroes:catalog.heroes},s=>{slot=s;});
  select(tab);
  host.onclick=async e=>{
    const btn=e.target.closest('button');if(!btn||!host.contains(btn))return;
    try{
      if(btn.dataset.page){select(btn.dataset.page);return;}
      if(btn.hasAttribute('data-download')){
        if(b&&!r) PublicationCodec.saveJson(PublicationCodec.localPackage(b,p.title,p.catalogRevision),p.title);
        else if(file.publicationId)PublicationCodec.saveJson(file,p.title);
        else throw Error('本地文件尚未发布；请保留原文件。');
        status.textContent='已生成离线文件。';
      }
      if(btn.hasAttribute('data-clean')){
        const clean=PublicationCodec.clean(b,k=>term(k)?.cost===true||k.startsWith('item_dark_carnival_affix_eldritch_'));
        PublicationCodec.saveJson(PublicationCodec.localPackage(clean,(b.heroKey?name(b.heroKey):'Build')+' · 纯净版',p.catalogRevision),(b.heroKey?name(b.heroKey):'Build')+'-纯净版');
        status.textContent='已移除图鉴已知的负面词条，生成独立方案，不含来源战报。';
      }
      if(btn.hasAttribute('data-player-build')){
        const pl=r.players.find(x=>x.player_slot===slot), hero=catalog.heroes[pl.hero_id];
        const plan=PublicationCodec.fromPlayer(pl,hero?.k,term);
        if(file.publicationId){
          PublicationCodec.saveJson({...file,publication:{...p,title:(hero?.n||'队员')+'结算方案',build:plan,report:{...r,selected_slot:slot}}},(hero?.n||'队员')+'-方案和战报');
        }else PublicationCodec.saveJson(PublicationCodec.localPackage(plan,(hero?.n||'队员')+'结算方案'),'队员方案');
        status.textContent='已保存所选队员的方案。';
      }
      if(btn.hasAttribute('data-flag') && opts.flag && confirm('将这份作品提交给管理员复核？')){
        await opts.flag();btn.disabled=true;status.textContent='已提交举报。';
      }
    }catch(err){status.textContent=err.message;}
  };
}
{
  const node=document.getElementById('publication');
  if(node){
    const d=JSON.parse(node.textContent),pk=d.file.publicationId;
    const local=['localhost','127.0.0.1'].includes(location.hostname);
    const guide=local?location.origin+'/guide':(d.guide||'https://dota2.tydesc.com/');
    document.getElementById('back-plaza').href=guide+'#view=plaza';
    document.title=d.file.publication.title+' · 迷乱奇境';
    mountPublication(document.getElementById('publication-reader'),d.file,d,{guide,flag:async()=>{
      const res=await fetch('/api/publications/'+pk+'/flag',{method:'POST',credentials:'omit',referrerPolicy:'no-referrer'});
      if(!res.ok)throw Error('举报未送达（HTTP '+res.status+'）。');
    }});
  }
}
