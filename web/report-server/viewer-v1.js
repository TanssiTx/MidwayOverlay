function mountMatchReader(app, data, onSlot) {
  'use strict';
  const {r, expires, terms, heroes, icons}=data;
  const esc=x=>String(x??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const n=x=>x==null?'—':Number(x).toLocaleString('zh-CN'), term=k=>k?terms[String(k).toLowerCase()]:null, name=k=>term(k)?.n||(k?'图鉴未收录':'未记录');
  const ico=k=>icons[k]?'<img class="icon" alt="" src="'+esc(icons[k])+'">':'';
  const hero=p=>heroes[p.hero_id]?.n||'玩家槽位 '+p.player_slot, active=(x,y)=>x===y?'true':'false';
  const ranks=['','普通','罕见','稀有','传说','远古'], diffs=['小丑','王牌小丑','宫廷小丑','花衣小丑','木偶王','疯魔'];
  let slot=r.selected_slot, tab='items';
  const entry=(title,body,icon)=>'<article class="entry"><header>'+ico(icon)+'<h3>'+esc(title)+'</h3></header>'+body+'</article>';
  const block=(title,body)=>'<section class="block"><h2>'+esc(title)+'</h2>'+body+'</section>';
  const list=arr=>arr.length?'<ul>'+arr.map(x=>'<li>'+x+'</li>').join('')+'</ul>':'<p class="muted">未记录</p>';
  function affix(a) {
    const props=(term(a.name)?.pr||[]).map(([,label,values])=>{
      if(!Number.isInteger(a.level)||a.level<1)return '';
      const raw=values[a.level-1]; if(raw==null||raw==='')return '';
      const number=Number(raw), v=Number.isFinite(number)&&a.bonus_pct?+(number*(1+a.bonus_pct/100)).toFixed(2):raw;
      const pct=/[（(]%[）)]/.test(label);
      return label.replace(/[（(]%[）)]/g,'')+' '+v+(pct?'%':'');
    }).filter(Boolean);
    const isEldritch=String(a.name||'').toLowerCase().includes('_affix_eldritch_');
    const rankLabel=isEldritch?'邪异':(ranks[a.level]||(a.level==null?'档位未知':'原始等级 '+a.level));
    return ico(term(a.name)?.ic)+esc(name(a.name))+' <span class="tag">'+esc(rankLabel)+(a.bonus_pct?' · +'+n(a.bonus_pct)+'%':'')+'</span>'+
      (a.socket_index!=null?'<small>孔位 '+n(a.socket_index+1)+'</small>':'')+
      (props.length?'<small>'+esc(props.join(' · '))+'</small>':'')+(a.eldritch_affix?'<small>附带邪异：'+esc(name(a.eldritch_affix))+'</small>':'');
  }
  function items(p) {
    const arr=p.items||[], normal=arr.filter(x=>!x.souvenir).sort((a,b)=>(a.slot??999)-(b.slot??999)), souvenirs=arr.filter(x=>x.souvenir);
    const labels=normal.map(it=>entry((it.slot!=null&&it.slot>=0&&it.slot<6?'装备栏 '+(it.slot+1):it.slot!=null&&it.slot>=6&&it.slot<9?'背包 '+(it.slot-5):'栏位 '+n(it.slot))+' · '+(it.name?name(it.name):'物品 #'+n(it.item_id)),
      it.affixes?.length?list(it.affixes.map(affix)):'<p class="muted">'+(it.affixes_known===false?'未取得强化明细':'无强化记录')+'</p>',term(it.name)?.ic));
    const ability=(p.abilities||[]).map(a=>esc(name(a.name))+' · '+n(a.level)+' 级');
    return block('装备与强化','<div class="grid">'+(labels.join('')||'<p class="muted">未记录装备</p>')+'</div>')+
      (souvenirs.length?block('纪念品',list(souvenirs.map(s=>ico(term(s.name)?.ic)+esc(name(s.name))+(s.affixes?.length?list(s.affixes.map(affix)):'')))):'')+
      (ability.length?block('技能',list(ability)):'');
  }
  function combat(p) {
    return [['伤害来源','damage_sources'],['首领伤害来源','boss_sources'],['治疗来源','healing_sources']].map(([title,k])=>
      block(title,'<div class="entry">'+((p[k]||[]).length?[...p[k]].sort((a,b)=>b.value-a.value).map(s=>'<div class="line"><span>'+esc(name(s.ability||s.unit))+
      (s.ability&&s.unit?'<small>'+esc(name(s.unit))+'</small>':'')+'</span><b>'+n(s.value)+'</b></div>').join(''):'<span class="muted">未记录来源明细</span>')+'</div>')).join('');
  }
  function rounds(p) {
    return block('逐关战绩','<div class="grid">'+((r.rounds||[]).map(d=>{
      const rw=d.objective_rewards?.[p.player_slot],rewards=rw?[...(Object.values(rw.item||{})),...(Object.values(rw.augment||{}))].map(x=>name(x.name)+(x.level?' · '+x.level+' 级':'')):[];
      if(rw?.gold_reward)rewards.push(n(rw.gold_reward)+' 金'); if(rw?.option&&!rewards.length)rewards.push(name(rw.option));
      const stars=d.max_stars===0?'不计星':d.stars_earned==null||d.max_stars==null?'星数未知':n(d.stars_earned)+' / '+n(d.max_stars)+' 星';
      return entry('第 '+n(d.round)+' 关 · '+name(d.encounter_name),'<span class="tag">'+stars+'</span><p>个人 '+n(d.player_gold?.[p.player_slot])+' 金 · 全队 '+n(d.gold_earned)+' 金</p>'+
        (d.objective?'<small>'+ (d.objective_result===1?'已完成可选目标':'含可选目标')+'</small>':'')+(d.objective_event_npc?'<small>'+esc(name(d.objective_event_npc))+'</small>':'')+
        (rewards.length?'<small>奖励：'+esc(rewards.join('、'))+'</small>':''));
    }).join('')||'<p class="muted">未记录逐关数据</p>')+'</div>');
  }
  function render() {
    const p=r.players.find(x=>x.player_slot===slot), e=r.event, sec=e.game_time==null||e.game_time<0?null:Math.round(e.game_time);
    const metrics=[['总伤害',p.hero_damage==null||p.unit_damage==null?null:p.hero_damage+p.unit_damage],['首领伤害',p.boss_damage],['治疗',p.healing],['承受伤害',p.damage_taken],['杀敌数',[p.creep_kills,p.captain_kills,p.elite_kills].some(x=>x==null)?null:p.creep_kills+p.captain_kills+p.elite_kills],['死亡',p.deaths]];
    const notes=[p.has_scepter?'阿哈利姆神杖':'',p.has_shard?'阿哈利姆魔晶':'',p.tickets_earned!=null?'齿轮 '+n(p.tickets_earned):'',p.active_blessing_points!=null?'祝福点数 '+n(p.active_blessing_points):'',
      ...(r.accolades||[]).filter(a=>a.player_id===slot).map(a=>name(a.accolade))].filter(Boolean);
    const result=e.won_game===true?'通关获胜':e.won_game===false?'未通关':'胜负待确认';
    app.innerHTML='<section class="hero"><div class="eyebrow">MATCH REPORT</div><h1>'+result+'</h1><p>'+
      (e.ascension_level==null||e.ascension_level<0?'难度未知':'难度 '+(e.ascension_level+1)+' · '+(diffs[Math.min(5,e.ascension_level)]||''))+
      '　/　'+(sec==null?'时长未知':Math.floor(sec/60)+':'+String(sec%60).padStart(2,'0'))+(r.coverage==='basic'?'　/　仅基础战绩':'')+'</p></section>'+
      '<div class="roster" role="group" aria-label="选择队员">'+r.players.map(x=>'<button data-slot="'+x.player_slot+'" aria-pressed="'+active(x.player_slot,slot)+'">'+ico(heroes[x.hero_id]?.ic)+'<span>'+esc(hero(x))+'<small>'+n(x.level)+' 级</small></span></button>').join('')+'</div>'+
      '<dl class="metrics">'+metrics.map(([k,v])=>'<div><dt>'+k+'</dt><dd>'+n(v)+'</dd></div>').join('')+'</dl>'+
      (notes.length?'<p class="tag">'+esc(notes.join(' · '))+'</p>':'')+'<nav aria-label="战报板块">'+[['items','配装与强化'],['combat','输出与治疗'],['rounds','逐关战绩']].map(([k,v])=>'<button data-tab="'+k+'" aria-pressed="'+active(tab,k)+'">'+v+'</button>').join('')+'</nav>'+
      (tab==='items'?items(p):tab==='combat'?combat(p):rounds(p))+(expires?'<p class="fine">匿名分享 · 到期时间 '+esc(new Date(expires*1000).toLocaleString('zh-CN'))+'</p>':'');
    if(expires)document.title=hero(p)+' · '+result+'｜迷乱奇境战报';
    if(onSlot)onSlot(slot);
  }
  app.addEventListener('click',e=>{const btn=e.target.closest('button');if(!btn)return;
    if(btn.hasAttribute('data-slot'))slot=Number(btn.dataset.slot);else if(btn.dataset.tab)tab=btn.dataset.tab;else return;
    const selector=btn.hasAttribute('data-slot')?'[data-slot="'+slot+'"]':'[data-tab="'+tab+'"]';render();app.querySelector(selector)?.focus({preventScroll:true});});
  render();
}
if(document.getElementById('snapshot') && document.getElementById('app'))
  mountMatchReader(document.getElementById('app'),JSON.parse(document.getElementById('snapshot').textContent));
