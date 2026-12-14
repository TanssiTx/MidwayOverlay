// 桌面方案包、网页工坊与在线阅读器共用同一份公开作品数据契约。
const pubLocal=!publicGuide && ['127.0.0.1','localhost'].includes(location.hostname) && /^\/guide\/?$/.test(location.pathname);
const pubOnline=pubLocal||publicGuide;
const pubBase=pubLocal?location.origin:REPORT_ORIGIN;
const pubGuide=pubLocal?location.origin+'/guide':GUIDE_URL;
const pubReceiptKey=pubLocal?'midway_publication_owners_v1':receiptStorageKey('midway_publication_owners_v1',pubBase);
let plazaGeneration=0, publicationCatalog=null, plazaOpen=null;
const publicStates={link:'仅链接',pending:'待审核',listed:'已在广场展示',blocked:'已下架',sending:'待确认回执'};
function pubCatalog(){
  if(publicationCatalog)return publicationCatalog;
  const terms=Object.create(null), rc=DATA.reportCatalog;
  for(const [k,t] of Object.entries(rc.entries))terms[k.toLowerCase()]={...t};
  for(const item of DATA.items){
    const desc=DATA.mechanics?.events?.[item.id]?.desc||item.desc||'';
    terms[item.id]={n:item.name,ic:item.icon||item.icons?.[0],cat:item.cat,cost:item.cat==='eldritch'||item.cat==='event'&&(['ev-13','ev-18'].includes(item.id)||/ · |，/.test(desc))};
  }
  const byWebId=new Map();
  for(const [k,t] of Object.entries(terms)){
    if(t.eid){t.cost=terms[t.eid]?.cost===true;if(!byWebId.has(t.eid))byWebId.set(t.eid,[]);byWebId.get(t.eid).push(k);}
  }
  for(const eq of DATA.equipment)terms[eq.key]={n:eq.name,ic:eq.icon};
  for(const h of Object.values(rc.heroes))terms[h.k]={n:h.n,ic:h.ic};
  for(const [id,k] of Object.entries(rc.items))terms['itemid:'+id]={...terms[k],key:k};
  publicationCatalog={terms,heroes:rc.heroes,revision:buildRevision(),icons:DATA.assets,byWebId};return publicationCatalog;
}
function workshopPublicBuild(){
  const [_,revision,slug,level,raw]=buildPayload(buildState),cat=pubCatalog(),goals=[];
  const add=(kind,k,minLevel,carrierKey)=>{
    const keys=Array.isArray(k)?k:[k];
    const g=goals.find(x=>x.kind===kind&&x.keys.length===keys.length&&x.keys.every((v,i)=>v===keys[i])&&x.minLevel===minLevel&&x.carrierKey===carrierKey);
    if(g)g.quantity++;else goals.push({kind,keys,quantity:1,minLevel,carrierKey});};
  const slots=raw.map(s=>{if(!s)return null;add(0,s[0],1,null);
    return {itemKey:s[0],maxSockets:s[1].length,sockets:s[1].map(a=>{if(!a)return null;
      add(2,cat.byWebId.get(a[0])||a[0],a[1],s[0]);return {affixId:a[0],tier:a[1]};})};});
  for(const sid of (buildState.souvenirs||[])){
    const sv=itemById.get(sid);
    const rk=sv?.clientKey || (cat.byWebId.get(sid)||[]).find(k=>k.startsWith('item_dark_carnival_relic_'));
    if(rk)add(1,rk,1,null);
  }
  return PublicationCodec.build({revision:1,heroKey:'npc_dota_hero_'+slug,goals,loadout:{level,slots}});
}
function reportPublicDraft(){
  const r=reportState.reports.find(x=>x.matchId===reportState.activeMatchId)||reportState.reports[0];
  if(!r)throw Error('请先导入战报或选择本地方案包。');
  const slot=r.players.find(x=>x.slot===reportState.activeSlot)?.slot??r.players[0].slot;
  const converted=portableSettlement(r);
  for(const [field,prop] of [['metadata_version','metadataVersion'],['event_id','eventId'],['replay_build','replayBuild'],['provider_patch','providerPatch']])converted[field]=r[prop]??null;
  converted.players.forEach((pl,pi)=>pl.items.forEach((it,ii)=>{
    const item=r.players[pi].items[ii];it.affixes_known=item.affixesKnown??(r.coverage==='detailed'&&Array.isArray(item.affixes));
    it.affixes.forEach((a,ai)=>{a.socket_index=item.affixes[ai].socketIndex??null;});
  }));
  if(r.coverage==='basic' && !r.isConfirmedMidway){converted.guide_format='midway-build-basic-v1';delete converted.event.event_name;converted.event.won_game=null;}
  return PublicationCodec.report(converted,slot);
}
function pubControls(source){
  return '<button class="btn btn--primary" type="button" data-pub-source="'+source+'">发布到网站</button>';
}
function pubReceipts(){
  const raw=localStorage.getItem(pubReceiptKey);
  const data=raw?JSON.parse(raw):[];
  if(!Array.isArray(data))throw Error('本机发布回执无法读取，请保留浏览器数据。');
  return data;
}
function writePubReceipt(item){
  const rows=pubReceipts().filter(x=>x.token!==item.token); rows.unshift(item);
  localStorage.setItem(pubReceiptKey,JSON.stringify(rows));
}
async function pubRequest(path,options={}){
  if(!pubOnline)throw Error('离线文件不会连接发布服务。请打开在线图鉴管理作品。');
  const ctrl=new AbortController(),timer=setTimeout(()=>ctrl.abort(),15000);
  try{
    const res=await fetch(pubBase+path,{...options,signal:ctrl.signal,credentials:'omit',redirect:'error',referrerPolicy:'no-referrer',cache:'no-store'});
    if(!res.ok){let why='';if(res.headers.get('content-type')?.includes('json')){try{why=(await res.json()).error||'';}catch{}}
      const err=Error(why||({429:'操作过于频繁，请稍后重试。',413:'作品超过 128 KiB，可改发本地文件。',507:'分享空间已满。'}[res.status])||'分享服务暂不可用（HTTP '+res.status+'）。');err.status=res.status;throw err;}
    return res.status===204?null:res.json();
  }catch(e){if(e.name==='AbortError')throw Error('连接超时。请保留草稿重试，或在「我的发布」检查回执。');throw e;}finally{clearTimeout(timer);}
}
function publicDialog(title,body){
  currentShare={publication:true};document.getElementById('share-title').textContent=title;shareBody.innerHTML='<div class="pub-surface">'+body+'</div>';if(!shareDialog.open)shareDialog.showModal();
}
const termName=k=>pubCatalog().terms[(k||'').toLowerCase()]?.n||'图鉴未收录';
function renderPlaza(){
  const generation=++plazaGeneration,cat=pubCatalog();
  const choices=(entries)=>entries.map(([k,n])=>'<option value="'+esc(k)+'">'+esc(n)+'</option>').join('');
  const heroes=Object.values(cat.heroes).map(h=>[h.k,h.n]).sort((a,b)=>a[1].localeCompare(b[1],'zh-CN'));
  const souvenirs=Object.entries(DATA.reportCatalog.entries).filter(([k])=>k.startsWith('item_dark_carnival_relic_')).map(([k,t])=>[k,t.n]).sort((a,b)=>a[1].localeCompare(b[1],'zh-CN'));
  const plazaOrnament = (UI_ICONS.emblemCn && ASSETS[UI_ICONS.emblemCn])
    ? '<img class="pub-header-emblem" src="' + ASSETS[UI_ICONS.emblemCn] + '" width="128" height="128" alt="" aria-hidden="true" decoding="async">'
    : '';
  dom.viewRoot.innerHTML='<section class="pub-surface"><header class="pub-identity"><div class="pub-identity-main"><div class="pub-kicker">迷乱奇境 / 玩家作品</div><h1>方案广场</h1><p>找一套配装，看看它在实战里如何发挥。</p></div>'+plazaOrnament+'</header>'+
    '<div class="pub-actions"><button class="pub-primary" data-pub-source="choose">发布作品</button><button data-pub-file>打开本地作品</button><button data-pub-manage>我的发布</button></div>'+
    '<div class="pub-filters"><label>英雄 <select class="pub-field" id="pl-hero"><option value="">全部英雄</option>'+choices(heroes)+'</select></label>'+
    '<label>纪念品 <select class="pub-field" id="pl-relic"><option value="">全部纪念品</option>'+choices(souvenirs)+'</select></label><label><input type="checkbox" id="pl-report"> 含战报</label></div>'+
    '<div class="pub-heading"><h2>最新作品</h2></div><div class="pub-gallery" id="pl-cards"></div><p class="pub-status" role="status" id="pl-status"></p><button id="pl-next" hidden>查看更多</button></section>';
  const el=id=>document.getElementById(id),cards=el('pl-cards'),msg=el('pl-status'),more=el('pl-next');
  const hashHero = new URLSearchParams((location.hash || '').slice(1)).get('phero') || '';
  if (hashHero && el('pl-hero')?.querySelector('option[value="' + hashHero.replace(/"/g, '') + '"]')) {
    el('pl-hero').value = hashHero;
  }
  let serial=0,cursor=null;
  async function load(append=false){
    const seq=++serial;
    if(!append){cursor=null;cards.replaceChildren();}
    more.hidden=true;
    if(!pubOnline){msg.textContent='离线时可打开本地作品文件。';const a=document.createElement('a');a.href=GUIDE_URL+'#view=plaza';a.textContent='在线浏览方案广场';msg.append(' ',a);return;}
    msg.textContent='正在读取广场…';
    const q=new URLSearchParams();if(el('pl-hero').value)q.set('hero',el('pl-hero').value);if(el('pl-relic').value)q.set('souvenir',el('pl-relic').value);if(el('pl-report').checked)q.set('report','1');if(append&&cursor)q.set('cursor',cursor);
    try{
      const data=await pubRequest('/api/plaza?'+q);
      if(seq!==serial||generation!==plazaGeneration||!cards.isConnected)return;
      plazaOpen=data.submissionsOpen;
      for(const x of data.entries){
        if(!/^[A-Za-z0-9_-]{22}$/.test(x.id))continue;
        const card=document.createElement('a');card.className='pub-card';card.href=pubBase+'/s/'+x.id;
        card.innerHTML='<div class="pub-card-head">'+renderIconAsset(cat.terms[x.hero]?.ic,'pub-portrait','',56,32)+'<div><span class="pub-kind">'+({bundle:'方案＋战报',build:'Build 方案',report:'队伍战报'}[x.kind]||'作品')+'</span><h3>'+esc(x.title)+'</h3></div></div>'+
          '<small>'+esc(x.hero?termName(x.hero):'通用')+' · '+esc(x.author||'匿名玩家')+'</small><div class="pub-gear">'+x.items.map(k=>renderIconAsset(cat.terms[k.toLowerCase()]?.ic,'','',36,27)).join('')+'</div>'+
          '<p>'+esc(x.description)+'</p><small>'+(x.souvenirs.length?(x.kind==='report'?'实战持有：':'方案目标：')+esc(x.souvenirs.map(termName).join('、')):'')+'</small>'+
          '<div class="pub-card-foot"><span>'+(x.players?x.players+' 人战报':'独立配装')+'</span><time>'+esc(new Date(x.created*1000).toLocaleDateString('zh-CN'))+'</time></div>';cards.append(card);
      }
      cursor=data.next; more.hidden=!cursor;msg.textContent=cards.children.length?'已展示 '+cards.children.length+' 篇作品。':'暂无符合条件的公开作品。';
    }catch(e){if(seq===serial&&cards.isConnected){msg.textContent=e.message;more.hidden=false;more.textContent='重新加载';}}
  }
  for(const k of ['pl-hero','pl-relic','pl-report'])el(k).onchange=()=>{more.textContent='查看更多';load();};
  more.onclick=()=>{more.textContent='查看更多';load(!!cursor);};load();
}
function freshPublication(build,report,title){
  return {format:PublicationCodec.format,title,description:'',author:'',catalogRevision:buildRevision(),build,report};
}
function choosePublication(){
  publicDialog('发布作品','<div class="pub-form"><button data-pub-source="builder">当前六格配装</button><button data-pub-source="report">当前战报</button><button data-pub-file>选择本地方案包或战报</button><p class="pub-status" role="status"></p></div>');
}
function publicationForm(draft){
  const cat=pubCatalog();
  const hasBuild=!!draft.build,hasReport=!!draft.report;
  const scopes=[[hasBuild&&hasReport,'bundle','方案和来源战报'],[hasBuild,'build','仅 Build'],[hasReport,'report','仅战报']].filter(x=>x[0]);
  publicDialog('发布到网站','<form id="pub-form" class="pub-form"><label>分享内容<select name="scope" class="pub-field">'+scopes.map(([,v,t])=>'<option value="'+v+'">'+t+'</option>').join('')+'</select></label>'+
    (hasReport?'<label>默认展示队员<select class="pub-field" name="slot">'+draft.report.players.map(p=>'<option value="'+p.player_slot+'" '+(draft.report.selected_slot===p.player_slot?'selected':'')+'>'+esc(cat.heroes[p.hero_id]?.n||'队员')+' · 槽位 '+p.player_slot+'</option>').join('')+'</select></label>':'')+
    '<label>作品标题<input required maxlength="64" class="pub-field" name="title" value="'+esc(draft.title)+'"></label><label>玩法说明（选填）<textarea maxlength="360" class="pub-field" name="description">'+esc(draft.description)+'</textarea></label>'+
    '<label>公开署名（选填）<input maxlength="32" class="pub-field" name="author" placeholder="匿名玩家" value="'+esc(draft.author)+'"></label>'+
    '<label class="pub-checkbox"><input type="checkbox" name="plaza" '+(plazaOpen===false?'disabled':'')+'> '+(plazaOpen===false?'广场暂未开放投稿，可生成阅读链接':'投稿到广场，审核后展示')+'</label><p class="pub-note" id="pub-note"></p>'+
    '<div class="pub-actions"><button type="button" data-pub-preview>预览读者页面</button>'+
    (hasBuild?'<button type="button" data-pub-clean>提取纯净版</button>':'')+
    (hasReport&&!hasBuild?'<button type="button" data-pub-derive>带上此队员的 Build</button>':'')+
    '<button class="pub-primary" type="submit" '+(pubOnline?'':'disabled')+'>生成分享链接</button></div>'+
    (!pubOnline?'<p>可在本机预览作品。要分享或投稿，请在<a href="'+GUIDE_URL+'#view=plaza">在线方案广场</a>打开方案文件。</p>':'')+
    '<p class="pub-status" id="pub-status" role="status"></p></form><div id="pub-preview" hidden></div>');
  const form=document.getElementById('pub-form'),status=document.getElementById('pub-status'),preview=document.getElementById('pub-preview'),f=form.elements;
  function selected(){
    const p={...draft,title:f.title.value.trim(),description:f.description.value.trim(),author:f.author.value.trim(),build:f.scope.value==='report'?null:draft.build,
      report:f.scope.value==='build'?null:draft.report&&{...draft.report,selected_slot:Number(f.slot.value)}};
    return PublicationCodec.snapshot(p);
  }
  function note(){
    const scope=f.scope.value;
    document.getElementById('pub-note').textContent=(pubOnline?'发布至 '+new URL(pubBase).host+'。':'')+
      (scope!=='report'?draft.build.goals.length+' 项方案目标。':'')+
      (scope!=='build'?draft.report.players.length+' 名队员的结算将随作品分享。':'不含战报。')+'不上传比赛号、账号或录像。'+
      (f.plaza.checked?'审核前仅链接可读，审核后出现在广场。':'任何持链接者可读，不在广场展示。')+'无固定到期日，可撤回。';
    form.querySelector('[type=submit]').textContent=f.plaza.checked?'提交到广场':'生成分享链接';
    if(f.slot){f.slot.disabled=scope!=='report';if(scope==='bundle')f.slot.value=String(draft.report.selected_slot);}preview.hidden=true;
  }
  form.oninput=note; note();
  form.onclick=e=>{
    try{
      if(e.target.closest('[data-pub-preview]')){mountPublication(preview,{publication:selected()},cat,{guide:pubGuide});preview.hidden=false;}
      if(e.target.closest('[data-pub-clean]')){publicationForm({...draft,title:(f.title.value.slice(0,57)+' · 纯净版'),author:f.author.value,description:'',report:null,build:PublicationCodec.clean(draft.build,k=>cat.terms[k.toLowerCase()]?.cost===true||k.startsWith('item_dark_carnival_affix_eldritch_'))});}
      if(e.target.closest('[data-pub-derive]')){const pl=draft.report.players.find(x=>x.player_slot===Number(f.slot.value));publicationForm({...draft,title:f.title.value,description:f.description.value,author:f.author.value,build:PublicationCodec.fromPlayer(pl,cat.heroes[pl.hero_id]?.k,k=>cat.terms[k.toLowerCase()]),report:{...draft.report,selected_slot:pl.player_slot}});}
    }catch(err){status.textContent=err.message;}
  };
  form.onsubmit=async e=>{
    e.preventDefault();if(!pubOnline||form.dataset.busy)return;
    const submit=form.querySelector('[type=submit]');submit.disabled=true;form.dataset.busy='1';
    try{
      const p=selected(),body=JSON.stringify({visibility:f.plaza.checked?'plaza':'link',publication:p});
      if(new Blob([body]).size>131072)throw Error('作品超过 128 KiB。可改发仅 Build 或离线方案包。');
      const fp=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(body))),b=>b.toString(16).padStart(2,'0')).join('');
      let rec=pubReceipts().find(x=>x.state==='sending'&&x.fingerprint===fp);
      if(!rec){const token=btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(32)))).replace(/\+/g,'-').replace(/\//g,'_').replace(/=+$/,'');
        rec={token,fingerprint:fp,title:p.title,state:'sending'};writePubReceipt(rec);}
      status.textContent='正在发布…';
      const data=await pubRequest('/api/publications',{method:'POST',headers:{'Content-Type':'application/json',Authorization:'Bearer '+rec.token},body});
      if(!/^[A-Za-z0-9_-]{22}$/.test(data.id)||!['link','pending','listed','blocked'].includes(data.state))throw Error('回执格式无效。请在我的发布中检查。');
      writePubReceipt({...rec,id:data.id,state:data.state});if(form.isConnected)managePublications();
    }catch(err){status.textContent='未完成发布：'+err.message;}
    finally{delete form.dataset.busy;submit.disabled=!pubOnline;}
  };
}
async function managePublications(){
  let rows;try{rows=pubReceipts();}catch{publicDialog('我的发布','<p>无法读取浏览器保存的管理回执。</p>');return;}
  publicDialog('我的发布','<p>仅列本浏览器创建的作品。撤回不会删除读者已保存的副本。</p><div id="pub-owned"></div><p class="pub-status" role="status"></p>');
  const list=document.getElementById('pub-owned'),status=shareBody.querySelector('[role=status]');
  if(!rows.length){list.textContent='暂无发布。';return;}
  rows.forEach(rec=>{
    const row=document.createElement('section');row.className='pub-receipt';list.append(row);
    function draw(){
      const link=/^[A-Za-z0-9_-]{22}$/.test(rec.id||'')?pubBase+'/s/'+rec.id:null;
      row.innerHTML='<b>'+esc(rec.title)+'</b> · '+esc(publicStates[rec.state]||'待检查')+(link?'<p><a target="_blank" rel="noopener" href="'+link+'">'+link+'</a></p>':'')+
        '<div class="pub-actions"><button data-refresh>检查状态</button>'+(link?'<button data-copy>复制链接</button><button data-revoke>撤回</button>':'')+
        (link&&['pending','listed'].includes(rec.state)?'<button data-unlist>退出广场</button>':'')+'</div>';
      row.onclick=async e=>{
        const btn=e.target.closest('button');if(!btn)return;btn.disabled=true;const auth={Authorization:'Bearer '+rec.token};
        try{
          if(btn.hasAttribute('data-copy')){await navigator.clipboard.writeText(link);status.textContent='链接已复制。';return;}
          if(btn.hasAttribute('data-revoke')){if(!confirm('撤回后，此链接和下载将对所有人失效。确定撤回？'))return;
            try{await pubRequest('/api/publications/'+rec.id,{method:'DELETE',headers:auth});}catch(err){if(err.status!==404)throw err;}
            localStorage.setItem(pubReceiptKey,JSON.stringify(pubReceipts().filter(x=>x.token!==rec.token)));row.remove();status.textContent='作品已撤回。';return;}
          const unlist=btn.hasAttribute('data-unlist');
          if(unlist)await pubRequest('/api/publications/'+rec.id+'/unlist',{method:'POST',headers:auth});
          const d=await pubRequest('/api/publications/receipt',{headers:auth});rec.id=d.id;rec.state=d.state;
          status.textContent=unlist&&d.state==='link'?'已退出广场，原链接仍可读。':'状态已更新。';
          writePubReceipt(rec);draw();
        }catch(err){status.textContent=err.message;}finally{btn.disabled=false;}
      };
    }draw();
  });
}
async function pickPublicationFile(){
  const input=document.createElement('input');input.type='file';input.accept='.json,application/json';
  input.onchange=async()=>{
    try{
      const f=input.files[0];if(!f)return;if(f.size>8*1024*1024)throw Error('本地文件超过 8 MiB。');
      const obj=JSON.parse(await f.text()),draft=PublicationCodec.fromFile(obj,buildRevision());
      if(obj.format===PublicationCodec.fileFormat){
        publicDialog('离线作品','<div id="pub-imported"></div><button type="button" class="btn" id="pub-republish">用这份内容发布新作品</button>');
        mountPublication(document.getElementById('pub-imported'),{publicationId:obj.publicationId,format:obj.format,publication:draft},pubCatalog(),{guide:pubGuide});
        document.getElementById('pub-republish').onclick=()=>publicationForm(draft);
      }else publicationForm(draft);
    }catch(err){publicDialog('无法打开作品','<p role="alert">'+esc(err.message)+'</p><button class="btn" data-pub-file>重新选择</button>');}
  };input.click();
}
document.addEventListener('click',e=>{
  const el=e.target.closest('[data-pub-source],[data-pub-manage],[data-pub-file]');if(!el)return;
  try{
    if(el.hasAttribute('data-pub-manage')){managePublications();return;}
    if(el.hasAttribute('data-pub-file')){pickPublicationFile();return;}
    if(el.dataset.pubSource==='choose'){choosePublication();return;}
    if(el.dataset.pubSource==='builder'){
      const b=workshopPublicBuild();
      publicationForm(freshPublication(b,null,(pubCatalog().terms[b.heroKey]?.n||'六格工坊')+'配装'));
    }
    if(el.dataset.pubSource==='report')publicationForm(freshPublication(null,reportPublicDraft(),'迷乱奇境战报'));
  }catch(err){publicDialog('发布作品','<p role="alert">'+esc(err.message)+'</p><button class="btn" data-pub-file>选择本地文件</button>');}
});
