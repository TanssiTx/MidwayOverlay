// The expanded sheet follows the game's Attack / Defense tooltip: one statistic per row.
let heroSheetOpen = false;
const openHeroStatRows = new Set();
const HERO_SHEET_GROUPS = [
  ['攻击', 'hud:attack', [
    ['attack','攻击力','',0], ['baseAttack','基础攻击力 · 白字','',0], ['bonusAttack','额外攻击力 · 绿字','',0],
    ['attackPoints','攻速点数','点',1],
    ['attackRate','实际攻击速度','次/秒',2], ['interval','攻击间隔','秒/次',2,true],
    ['range','攻击距离','',0], ['move','移动速度','距离/秒',0], ['spellAmp','技能增强','%',2],
  ]],
  ['防御', 'hud:armor', [
    ['armorExact','护甲','',2], ['physical','物理抗性','%',2], ['magic','魔法抗性','%',2],
    ['status','状态抗性','%',2], ['slow','减速抗性','%',2], ['evasion','闪避','%',2],
  ]],
  ['恢复与吸血', 'hud:heal', [
    ['hpRegen','生命恢复','点/秒',2], ['mpRegen','魔法恢复','点/秒',2],
    ['hpAmp','生命恢复增强','%',2], ['mpAmp','魔法恢复增强','%',2],
    ['lifesteal','攻击吸血 · 英雄','%',2], ['creepLife','攻击吸血 · 非英雄','%',2],
    ['spellLifesteal','法术吸血 · 英雄','%',2], ['creepSpell','法术吸血 · 非英雄','%',2],
  ]],
  ['属性与施法', 'hud:all', [
    ['str','力量','',3], ['agi','敏捷','',3], ['int','智力','',3],
    ['hp','生命上限','',0], ['mp','魔法上限','',0], ['castRange','额外施法距离','',0],
    ['aoe','额外作用范围','',0], ['cooldown','冷却缩减','%',2],
    ['manaCost','魔法消耗降低','%',2], ['debuffAmp','负面状态持续时间','%',2],
  ]],
];
const heroSheetRows = new Map(HERO_SHEET_GROUPS.flatMap(g => g[2]).map(row => [row[0],row]));
const sheetNumbers=[0,1,2,3].map(digits=>new Intl.NumberFormat('zh-CN',{maximumFractionDigits:digits}));
const sheetFmt = (n,digits) => sheetNumbers[digits].format(+n.toFixed(digits));
function rowNumbers(v, key) {
  if (key === 'attack') return [v.attackMin,v.attackMax];
  if (key === 'baseAttack') return [v.baseAttackMin,v.baseAttackMax];
  if (key === 'bonusAttack') return v.bonusAttackMin === v.bonusAttackMax ? [v.bonusAttackMin] : [v.bonusAttackMin,v.bonusAttackMax];
  return [v.attr[key] ?? v[key]];
}
function sheetCells(def, naked, equipped) {
  const [key,,unit,digits,smallerBetter] = def, a = rowNumbers(naked,key), b = rowNumbers(equipped,key);
  if (a.includes(null)||b.includes(null)) return {base:'—',total:'—',diff:'—',tone:''};
  const basePair = b.length === 2 && a.length === 1 ? [a[0], a[0]] : a;
  const totalPair = a.length === 2 && b.length === 1 ? [b[0], b[0]] : b;
  const delta = totalPair.map((x,i)=>+(x-basePair[i]).toFixed(digits)), positive=delta.some(x=>x>0), negative=delta.some(x=>x<0);
  const compactDelta = delta.every(x=>x===delta[0]) ? delta.slice(0,1) : delta;
  const format=x=>((key==='interval'||key==='attackRate')?x.toFixed(digits):sheetFmt(x,digits))+(unit==='%'?'%':'');
  return {base:a.map(format).join('–'), total:b.map(format).join('–'),
    diff:positive || negative ? compactDelta.map(x=>(x>0?'+':'')+sheetFmt(x,digits)).join(' / ') : '—',
    tone:positive||negative ? ((smallerBetter ? negative : positive) ? 'gain':'loss') : ''};
}
function sheetAria(label,unit,c) {
  const suffix=unit==='%'?'':unit, difference=c.diff==='—'?'无变化':c.diff+(unit==='%'?' 个百分点':suffix);
  return label+'，裸装 '+c.base+suffix+'，差值 '+difference+'，穿装 '+c.total+suffix;
}
function sheetExplanation(key, hero, level, v, totals) {
  const s = hero.stats;
  const f=gearNumber, b=k=>totals.statTotals.get(k)?.sum||0;
  const effective=k=>f(b(k)), retained=n=>f(100-n);
  if (key in HERO_ATTRIBUTES) {
    const w=v.whole[key], converted=key==='str' ? f(w*20)+' 生命、'+f(w*.1)+' 点/秒生命恢复' :
      key==='agi' ? f(w/6)+' 护甲、'+w+' 点攻速' : f(w*12)+' 魔法、'+f(w*.05)+' 点/秒魔法恢复、'+f(w*.125)+' 个百分点基础魔抗';
    return '1 级 '+s[key]+'，每级 +'+s[key+'Gain']+'；'+level+' 级裸装 '+f(s[key]+(level-1)*s[key+'Gain'])+'。穿装后 '+w+' 个完整属性点提供 '+converted+'。'+
      (s.primary===key?'作为主属性，另提供 '+w+' 攻击力。':s.primary==='all'?'全才英雄每点再折算 0.45 攻击力。':'');
  }
  switch (key) {
    case 'attack': return '基础白字 '+v.baseAttackMin+'–'+v.baseAttackMax+'（固有 '+s.attackMin+'–'+s.attackMax+' + 属性 '+f(v.attackAttr)+'），受基础攻击力增幅 '+effective('基础攻击力增幅%')+'% 影响，再加装备与升级固定攻击力 '+effective('攻击力')+'，结果取整。';
    case 'baseAttack': return '固有攻击 '+s.attackMin+'–'+s.attackMax+' + 属性折算 '+f(v.attackAttr)+'（'+(s.primary==='all'?'全才三围合计 × 0.45':'主属性 1:1 折算')+'），向下取整。';
    case 'bonusAttack': return '基础攻击力增幅光环（'+effective('基础攻击力增幅%')+'%）放大白字部分，再加装备与永久升级固定攻击力 '+effective('攻击力')+'（不计入白字基数）。';
    case 'attackPoints': {
      const flat = s.attackSpeed+v.whole.agi+b('攻击速度');
      const pct = b('攻击速度%');
      return '基础 '+s.attackSpeed+' + 敏捷 '+v.whole.agi+' + 装备光环与升级 '+effective('攻击速度')+' = '+f(flat)+' 点'+
        (pct ? '，乘以攻速百分比加成（1 + '+f(pct)+'%）= '+f(flat*(1+pct/100))+' 点' : '')+
        '；'+(v.attackPoints===700?'已达上限，实际按 700 点计算。':'常规上限 700 点。');
    }
    case 'attackRate': return '有效攻速 '+f(v.attackPoints)+' ÷ 100 ÷ 基础攻击间隔 '+s.attackTime+' = '+v.attackRate.toFixed(2)+' 次/秒。';
    case 'interval': return '该英雄的基础攻击间隔 '+s.attackTime+' 秒 × 100 ÷ 有效攻速 '+f(v.attackPoints)+' = '+v.interval.toFixed(2)+' 秒/次。';
    case 'range': return s.attackType+'攻击：基础距离 '+s.range+' + 适用的装备、光环与升级 '+effective('攻击距离')+'（魔龙枪系同组取最高，永久升级独立叠加且近战折半）。';
    case 'move': return '（基础 '+s.move+' + 固定加成 '+effective('移动速度')+'）×（1 + '+effective('移动速度%')+'%），常规上限 550。';
    case 'armorExact': return '固有护甲 '+s.armor+' + '+v.whole.agi+' 敏捷 ÷ 6 + 装备、光环与升级 '+effective('护甲')+' = '+f(v.armorExact)+'。';
    case 'physical': return '物理抗性 = 0.06 × 护甲 ÷（1 + 0.06 × |护甲|）。以未取整的护甲折算，100 点物理伤害剩 '+retained(v.physical)+' 点，不含格挡。';
    case 'magic': {
      if(v.baseMagic==null) return '此版本的英雄快照未收录基础魔抗，无法得出总魔抗。';
      const direct = b('直接魔法抗性%');
      const raw=s.magicResistance+v.whole.int*.125+direct;
      return '固有 '+s.magicResistance+'% + '+v.whole.int+' 智力 × 0.125 个百分点'+
        (direct ? ' + 永久升级直接魔抗 '+f(direct)+' 个百分点' : '')+
        ' = '+f(raw)+'% 基础魔抗'+(raw>100?'（按 100% 封顶）':'')+'。装备与光环再减免剩余伤害的 '+effective('魔法抗性%')+'%；100 点魔法伤害剩 '+retained(v.magic)+' 点。';
    }
    case 'status': return '受状态抗性影响的 5 秒负面状态持续 '+f(5*(1-v.status/100))+' 秒；不等于减速幅度减少。';
    case 'slow': return '原本 50% 的移速减缓，作用于此英雄时变为 '+f(50*(1-v.slow/100))+'%。';
    case 'evasion': return '各有效来源对余下的命中概率依次生效；不计克敌机先时，普通攻击命中率 '+retained(v.evasion)+'%。';
    case 'spellAmp': return '100 点可被技能增强放大的基础伤害，计算目标抗性前为 '+f(100+v.spellAmp)+' 点；敌方易伤不在这里叠加。';
    case 'hp': {
      const perLv = b('每级生命值');
      return '基础 '+s.hp+' + '+v.whole.str+' 力量 × 20 + 固定生命 '+effective('生命值')+
        (perLv ? ' + 永久升级（每级 '+f(perLv)+' × '+level+' 级 = '+f(perLv*level)+'）' : '')+
        (b('魔力转为额外生命%')?' + 魔力转化 '+v.mp:'')+'，取整。';
    }
    case 'mp': {
      const perLv = b('每级魔法值');
      const maxPct = b('最大魔法值%');
      return '基础 '+s.mp+' + '+v.whole.int+' 智力 × 12 + 固定魔法 '+effective('魔法值')+
        (perLv ? ' + 永久升级（每级 '+f(perLv)+' × '+level+' 级 = '+f(perLv*level)+'）' : '')+
        (maxPct ? '，再乘以最大魔法值加成（1 + '+f(maxPct)+'%）' : '')+'，取整。';
    }
    case 'hpRegen': return '（基础 '+s.hpRegen+' + 力量回复 '+f(v.whole.str*.1)+' + 装备与光环 '+effective('生命恢复')+(b('魔力转为额外生命%')?' + 魔力转化 '+f(v.mpRegen):'')+'）×（1 + '+f(v.hpAmp)+'%）= '+f(v.hpRegen)+' 点/秒。';
    case 'mpRegen': return '（基础 '+s.mpRegen+' + 智力回复 '+f(v.whole.int*.05)+' + 装备与光环 '+effective('魔法恢复')+'）×（1 + '+f(v.mpAmp)+'%）= '+f(v.mpRegen)+' 点/秒。';
    case 'hpAmp': return '生命恢复及两类吸血均乘以 '+f(1+v.hpAmp/100)+'。同组散华效果只取最高，不同有效来源按剩余比例叠加。';
    case 'mpAmp': return '每秒魔法回复从 '+f(v.mpFlat)+' 提升至 '+f(v.mpRegen)+'。慧光系的魔法恢复增强只取最高值。';
    case 'lifesteal': case 'creepLife': case 'spellLifesteal': case 'creepSpell': {
      const isSpell=key==='spellLifesteal'||key==='creepSpell', creep=key==='creepSpell'||key==='creepLife';
      return (isSpell?'法术':'攻击')+'吸血 '+effective(isSpell?'法术吸血%':'攻击吸血%')+'% ×（1 + '+f(v.hpAmp)+'% 恢复增强）'+
        (creep?' × '+(isSpell?'20':'60')+'% 非英雄系数':'')+'：每造成 100 点符合条件的实际伤害，回复 '+f(v[key])+' 点生命。';
    }
    case 'castRange': return '在技能原有施法距离上增加 '+f(v.castRange)+'；以太透镜与达贡系不重复计入，永久升级独立叠加。';
    case 'aoe': return '在可受作用范围加成影响的技能半径上增加 '+f(v.aoe)+'；裂隙之石系同组只取最高值，永久升级独立叠加。';
    case 'cooldown': return '各有效来源依次缩短剩余冷却。10 秒 × (1 − '+f(v.cooldown)+'%) = '+sheetFmt(10*(1-v.cooldown/100),3)+' 秒。';
    case 'manaCost': return '各有效魔耗降低来源按剩余消耗比例折减（慧光系只取最高）。原本消耗 100 点魔法的技能变为 '+f(100*(1-v.manaCost/100))+' 点。';
    case 'debuffAmp': return '施加给敌方的负面状态持续时间延长 '+f(v.debuffAmp)+'%。原本 4 秒的负面状态变为 '+f(4*(1+v.debuffAmp/100))+' 秒。';
    default: return '';
  }
}
// List the same inputs used by the calculation, including suppressed sources.
function sheetInputs(hero, totals) {
  const shared=['全属性','所选属性','未选的两项属性'];
  const str=[...shared,'力量'], agi=[...shared,'敏捷'], int=[...shared,'智力'];
  const armor=[...agi,'护甲'], speed=[...agi,'攻击速度','攻击速度%'], hp=['生命值','每级生命值',...str], mp=['魔法值','每级魔法值','最大魔法值%',...int];
  const mpRegen=[...int,'魔法恢复','魔法恢复增强%'], hpRegen=[...str,'生命恢复','生命恢复增强%'];
  if(totals.statTotals.has('魔力转为额外生命%')) {hp.push('魔力转为额外生命%',...mp);hpRegen.push('魔力转为额外生命%',...mpRegen);}
  const primaryStats = hero.stats.primary==='all'?Object.values(HERO_ATTRIBUTES):[HERO_ATTRIBUTES[hero.stats.primary]];
  return {str,agi,int,hp,mp,hpRegen,mpRegen,
    attack:[...shared,...primaryStats,'攻击力','基础攻击力增幅%'],
    baseAttack:[...shared,...primaryStats],
    bonusAttack:['攻击力','基础攻击力增幅%'],
    attackPoints:speed,attackRate:speed,interval:speed,range:['攻击距离'],move:['移动速度','移动速度%'],armorExact:armor,physical:armor,
    magic:[...int,'直接魔法抗性%','魔法抗性%'],
    status:['状态抗性%'],slow:['减速抗性%'],evasion:['闪避%'],spellAmp:['技能增强%'],hpAmp:['生命恢复增强%'],mpAmp:['魔法恢复增强%'],
    lifesteal:['攻击吸血%','生命恢复增强%'],creepLife:['攻击吸血%','生命恢复增强%'],spellLifesteal:['法术吸血%','生命恢复增强%'],creepSpell:['法术吸血%','生命恢复增强%'],
    castRange:['施法距离'],aoe:['作用范围'],cooldown:['冷却时间减少%'],manaCost:['魔法消耗降低%'],debuffAmp:['负面状态持续时间%']};
}
function sourceMarkup(s, entry, withLabel=false) {
  const unit=entry.isPct?'%':'';
  const originTag = s.slot < 0 ? '升级树' : ('槽 ' + (s.slot + 1));
  return '<span class="gear-source'+(s.reason?' is-covered':'')+'"><i>'+originTag+'</i>'+esc(s.name)+
    (s.note?' · '+esc(s.note):'')+' · '+(withLabel?esc(entry.label)+' ':'')+
    (s.mult!==1?gearNumber(s.raw)+unit+' × '+gearNumber(s.mult)+' = ':'')+signedGear(s.value,unit)+
    (s.reason?' <small>未计入：'+esc(s.reason)+'</small>':'')+'</span>';
}
function explanationHtml(key,hero,level,v,totals,inputs) {
  const lines=[...new Set(inputs[key])].map(id=>totals.statTotals.get(id)).filter(Boolean)
    .flatMap(entry=>entry.sources.map(s=>sourceMarkup(s,entry,true)));
  return '<p>'+esc(sheetExplanation(key,hero,level,v,totals))+'</p>'+(lines.length?'<div class="gear-origin stat-origins">'+lines.join('')+'</div>':'');
}
function cadence(v) {return v.attackRate.toFixed(2)+' 次/秒 · '+v.interval.toFixed(2)+' 秒/次';}
function renderHeroDetailSheet(hero, level, totals) {
  const naked=heroPanelValues(hero,level,null), geared=heroPanelValues(hero,level,totals), inputs=sheetInputs(hero,totals);
  return '<details class="hud-stat-sheet"' + (heroSheetOpen?' open':'') + '><summary class="sheet-trigger"><strong>战斗属性明细</strong>' +
    '<span class="sheet-cadence">'+cadence(geared)+'</span><span class="sheet-trigger-action"></span></summary><div class="sheet-groups">' + HERO_SHEET_GROUPS.map(([title,icon,rows]) =>
      '<section class="sheet-group"><header class="sheet-group-head"><div class="sheet-heading">'+renderIconAsset(icon,'hud-icon','',20,20)+'<h3>'+title+'</h3></div>' +
      '<div class="sheet-columns" aria-hidden="true"><span>属性</span><span>裸装</span><span>差值</span><span>穿装</span></div></header>' +
      rows.map(def=>{
        const [key,label,unit]=def, c=sheetCells(def,naked,geared), open=openHeroStatRows.has(key);
        const [statName,target]=label.split(' · ');
        return '<details class="sheet-stat" data-stat-key="'+key+'"'+(open?' open':'')+'><summary aria-label="'+esc(sheetAria(label,unit,c))+'"><span class="sheet-name">'+statName+(target?' <small class="sheet-target">'+target+'</small>':'')+
          (unit&&unit!=='%'?' <small>'+unit+'</small>':'')+'</span><span class="sheet-bare" aria-label="裸装">'+c.base+'</span><span class="sheet-delta" data-tone="'+c.tone+'" aria-label="差值">'+c.diff+
          '</span><b class="sheet-final" aria-label="穿装">'+c.total+'</b></summary><div class="sheet-explain">'+explanationHtml(key,hero,level,geared,totals,inputs)+'</div></details>';
      }).join('')+'</section>').join('')+'</div><p class="sheet-legend">同等级对比 · 百分比的差值为百分点 · 展开属性可查看换算及来源</p>'+
    (totals.otherEffects.length?'<details class="sheet-other"><summary>其他装备与升级效果（不计入常驻数值） · '+totals.otherEffects.length+'</summary>'+
      totals.otherEffects.map(a=>'<div><strong>'+(a.slot<0?'升级树':'槽 '+(a.slot+1))+' · '+esc(a.name)+' · '+esc(a.title)+'</strong><p>'+esc(a.body)+'</p></div>').join('')+'</details>':'')+'</details>';
}
function updateHeroDetailSheet(sheet, hero, level, totals, geared) {
  if (!sheet) return;
  sheet.querySelector('.sheet-cadence').textContent=cadence(geared);
  if (!sheet.open) return;
  const naked=heroPanelValues(hero,level,null);
  for (const row of sheet.querySelectorAll('[data-stat-key]')) {
    const key=row.dataset.statKey, def=heroSheetRows.get(key), c=sheetCells(def,naked,geared);
    row.querySelector('summary').setAttribute('aria-label',sheetAria(def[1],def[2],c));
    row.querySelector('.sheet-bare').textContent=c.base; row.querySelector('.sheet-final').textContent=c.total;
    const d=row.querySelector('.sheet-delta'); d.textContent=c.diff; d.dataset.tone=c.tone;
    row.querySelector('.sheet-explain > p').textContent=sheetExplanation(key,hero,level,geared,totals);
  }
}
function bindHeroDetailSheet(hero, totals) {
  const sheet=dom.viewRoot.querySelector('.hud-stat-sheet');
  if (!sheet) return;
  const trigger=sheet.querySelector('.sheet-trigger');
  let revealOnOpen=false;
  trigger.addEventListener('click',()=>{revealOnOpen=!sheet.open;});
  sheet.addEventListener('toggle', e=>{
    if (!sheet.isConnected) return;
    const target=e.target, level=buildState.level;
    if (target===sheet) {
      heroSheetOpen=sheet.open;
      if (sheet.open) {
        updateHeroDetailSheet(sheet,hero,level,totals,heroPanelValues(hero,level,totals));
        const port=sheet.closest('.builder-workarea'), box=port.getBoundingClientRect(), heading=trigger.getBoundingClientRect();
        if (revealOnOpen && box.bottom-heading.bottom<Math.min(160,box.height/3)) port.scrollTop+=heading.top-box.top;
      }
      revealOnOpen=false;
    } else if(target.matches('.sheet-stat')) {
      if(target.open) openHeroStatRows.add(target.dataset.statKey);
      else openHeroStatRows.delete(target.dataset.statKey);
    }
  },true);
}
