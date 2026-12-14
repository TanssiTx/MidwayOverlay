// Equipment header fields and explicitly identified wearer effects feed one ledger.
// Enemy auras and activated AbilityValues may use the same field names: do not scan all values.
const BOOTS = new Set(('arcane_boots berserkers_sabatons boots boots_of_bearing dc_boots_of_bearing ' +
  'dc_force_boots dc_tranquil_boots gravel_foot guardian_greaves phase_boots power_treads ' +
  'slippers_of_the_abyss treads_of_ermacor tranquil_boots').split(' ').map(k=>'item_'+k));
const SANGE_FAMILY = new Set(['item_sange','item_sange_and_yasha','item_kaya_and_sange','item_dc_trident','item_dc_paladin_sword','item_dc_minotaur_horn']);
const KAYA_FAMILY = new Set(['item_kaya','item_kaya_and_sange','item_yasha_and_kaya','item_dc_trident','item_wand_of_the_brine']);
const YASHA_FAMILY = new Set(['item_yasha','item_manta','item_sange_and_yasha','item_yasha_and_kaya','item_dc_trident']);
const DRAGON_RANGE = new Set(['item_dragon_lance','item_hurricane_pike','item_harpoon','item_hydras_breath','item_dc_ballista']);
const DIMINISHING = new Set(['魔法抗性%','状态抗性%','减速抗性%','闪避%','生命恢复增强%','冷却时间减少%','魔法消耗降低%']);
const clampPercent = n => Math.min(100, Math.max(0,n));
function remainingPercent(values) {
  return 100 * (1 - values.reduce((product,n) => product * (1-clampPercent(n)/100),1));
}

// [field in the Midway item, displayed stat, percentage?]. Group keys distinguish
// non-stacking instances of one aura from separate personal bonuses on the same item.
const WEARER_PASSIVES = {};
function wearer(items, name, group, fields) {
  for (const k of items.split(' ')) WEARER_PASSIVES['item_'+k] = {name,group,fields};
}
wearer('assault', '强袭光环', 'assault', [['aura_attack_speed','攻击速度'],['aura_positive_armor','护甲']]);
wearer('ancient_janggo boots_of_bearing dc_boots_of_bearing','迅捷光环','swiftness',[['aura_movement_speed','移动速度'],['aura_health_regen','生命恢复']]);
wearer('arcane_boots ring_of_basilius','王者光环','basilius',[['aura_mana_regen','魔法恢复']]);
wearer('guardian_greaves','卫士光环','guardian',[['aura_health_regen','生命恢复'],['aura_mana_regen','魔法恢复']]);
wearer('headdress','恢复光环','headdress',[['aura_health_regen','生命恢复']]);
wearer('mekansm','梅肯斯姆光环','mekansm',[['aura_health_regen','生命恢复']]);
wearer('pipe','洞察光环','insight',[['magic_resistance_aura','魔法抗性',true]]);
wearer('bear_cloak','毛糙熊皮','bear',[['aura_bonus_magic_resist','魔法抗性',true]]);
wearer('buckler crimson_guard','玄冥光环','buckler',[['bonus_aoe_armor','护甲']]);
const offering = [['lifesteal_aura','攻击吸血',true],['damage_aura','基础攻击力增幅',true],['armor_aura','护甲'],['mana_regen_aura','魔法恢复']];
wearer('vladmir','弗拉迪米尔光环','offering',offering);
wearer('ristuls_devotion','瑞斯图尔光环','offering',[...offering,['spell_lifesteal_aura','法术吸血',true]]);
wearer('sign_of_the_arachnid','蛛形光环','arachnid',[['bonus_move_speed_pct','移动速度',true],['attack_speed','攻击速度']]);
wearer('preserved_skull','祈灵光环','skull',[['aura_mana_regen','魔法恢复'],['cooldown_reduction_pct','冷却时间减少',true]]);
wearer('carapace_of_qaldin','酸性恢复','qaldin',[['bonus_restore_pct','生命恢复增强',true],['bonus_restore_pct','魔法恢复增强',true]]);
wearer('dc_force_boots','以太','cast:lens',[['cast_range_bonus','施法距离']]);
// Its header already exposes the wearer's self_cast_range. Do not add the allied cast_range again.
wearer('dc_telescope','预知光环','telescope',[['attack_range','攻击距离',false,'远程']]);

function equipmentGroup(eq, label, pct) {
  if (label==='移动速度') {
    if (pct && YASHA_FAMILY.has(eq.key)) return '夜叉系移速';
    if (!pct && BOOTS.has(eq.key)) return '鞋类移速';
    return eq.key;
  }
  if (['状态抗性','减速抗性','生命恢复增强'].includes(label) && SANGE_FAMILY.has(eq.key)) return '散华系';
  if (['技能增强','魔法恢复增强','施法速度加成','魔法消耗降低'].includes(label) && KAYA_FAMILY.has(eq.key)) return '慧光系';
  if (label==='攻击距离') return DRAGON_RANGE.has(eq.key) ? '魔龙枪系' : eq.key;
  if (label==='施法距离' && (/^item_dagon(?:_[2-5])?$/.test(eq.key)||['item_aether_lens','item_dc_devils_will'].includes(eq.key))) return 'cast:lens';
  if (label==='作用范围') return '裂隙之石系';
  if (['冷却时间减少','施法距离','技能增强','负面状态持续时间'].includes(label)) return eq.key;
  return '';
}
function collectEquipmentStats(table, otherEffects, eq, slot, calc, attackType) {
  const passive=WEARER_PASSIVES[eq.key], rank=Number((/_(\d+)$/.exec(eq.key)||[])[1])||1;
  function add(label, pct, field, meta, options={}) {
    const parts=String(meta.value).trim().split(/\s+/);
    const raw=Number(parts.length===1?parts[0]:parts[rank-1])*(meta.prefix==='-'?-1:1);
    if (!Number.isFinite(raw)) return;
    const mult=1+(meta.scaleStat?calc.totalStatPct/100:0)+(meta.scaleActive?calc.totalActivePct/100:0);
    const id=label+(pct?'%':''), entry=table.get(id)||{id,label,isPct:!!pct,sources:[],sum:0};
    const src={slot,item:eq.key,name:eq.name,field,raw,mult,value:raw*mult,group:'',priority:0,note:'',reason:'',...options};
    if(parts.length>1) src.note=[src.note,'第 '+rank+' 档'].filter(Boolean).join(' · ');
    entry.sources.push(src);
    table.set(id,entry);
  }
  for(const st of eq.stats||[]) {
    let label=st.label.replace(/<[^>]+>/g,'').trim(), note='', reason='';
    const attackMatch=/（(?:仅)?(近战|远程)(?:英雄)?）/.exec(label);
    if(attackMatch) {
      note='仅'+attackMatch[1];label=label.replace(attackMatch[0],'');
      if(attackMatch[1]!==attackType)reason='当前为'+attackType+'英雄';
    }
    if(st.key==='hp_regen_amp')label='生命恢复增强';
    else if(label==='吸血')label='攻击吸血';
    else if(label==='技能吸血')label='法术吸血';
    else if(st.key==='manacost_reduction')label='魔法消耗降低';
    if(st.key==='bonus_secondary_stat'||(eq.key==='item_treads_of_ermacor'&&st.key==='bonus_all_stats'))label='未选的两项属性';
    if(label==='所选属性'||label==='未选的两项属性')reason='需确定切换状态';
    if(eq.key==='item_tranquil_boots' && ['移动速度','生命恢复'].includes(label))note='未破损时';
    add(label,st.isPct,st.key,st,{group:equipmentGroup(eq,label,st.isPct),note,reason});
  }
  if(passive) for(const [field,label,pct,requiredType] of passive.fields) {
    const meta=eq.values[field];
    if(!meta) continue;
    const priority=['item_crimson_guard','item_ristuls_devotion'].includes(eq.key)?1:0;
    add(label,pct,field,meta,{group:passive.group,priority,note:passive.name+(requiredType?' · 仅'+requiredType:''),
      reason:requiredType&&attackType!==requiredType?'当前为'+attackType+'英雄':''});
  }
  if(eq.key==='item_stonework_pendant')add('魔力转为额外生命',true,'stonework',{value:100},{group:'stonework',note:'最大魔法与每秒魔法恢复等额计入生命'});
  const extraText = {item_assault:'强袭光环还会降低附近敌人的护甲，未从持有者护甲扣减。',
    item_carapace_of_qaldin:'酸性恢复还会反弹受到的部分伤害；反弹不等于减伤。',
    item_stonework_pendant:'施法改为消耗生命，消耗量取决于实际施放的技能。'}[eq.key];
  if (extraText) otherEffects.push({slot,name:eq.name,title:'其他作用',body:extraText});
  for(const a of eq.abilities||[]) {
    const title=a.heading||'', key=title.split('：').pop();
    if(passive && key===passive.name) continue;
    if(eq.key==='item_stonework_pendant'||['吸血','技能吸血','月夜之视','宁静'].includes(key)||!a.body) continue;
    const text=resolveTooltipTemplate(a.body,eq,calc).replace(/<[^>]*>/g,'').trim();
    if(text) otherEffects.push({slot,name:eq.name,title:key || '装备效果',body:text});
  }
}
function finalizeEquipmentStats(table) {
  for(const entry of table.values()) {
    const winners=new Map();
    const incoming=entry.sources;
    for(const s of incoming) {
      if(s.item==='item_buckler' && s.field==='bonus_aoe_armor' && incoming.some(x=>['assault','offering'].includes(x.group))) s.reason='由强袭或祭品光环覆盖';
      if(s.reason||!s.group)continue;
      const winner=winners.get(s.group);
      if(!winner || s.priority>winner.priority || (s.priority===winner.priority && s.value>winner.value)) winners.set(s.group,s);
    }
    for(const s of incoming) if(!s.reason && s.group && winners.get(s.group)!==s) {
      const w=winners.get(s.group);
      const antiqueFamily=['散华系','慧光系','夜叉系移速','魔龙枪系'].includes(s.group) && s.item!==w.item &&
        [s.item,w.item].some(k=>k.startsWith('item_dc_')||k==='item_wand_of_the_brine'||k==='item_hydras_breath');
      const rule=s.priority<w.priority?'上位光环优先':antiqueFamily?'按'+s.group+'最高值估算':'同类只取最高值';
      s.reason=rule+'，由槽 '+(w.slot+1)+' '+w.name+' 覆盖';
    }
    const values=incoming.filter(s=>!s.reason).map(s=>s.value);
    entry.applied=values.length>0;
    entry.sum=DIMINISHING.has(entry.id) ? remainingPercent(values.filter(n=>n>=0))-remainingPercent(values.filter(n=>n<0).map(Math.abs)) : values.reduce((a,b)=>a+b,0);
  }
}

// Client-verified 64-node Blessings modifier mapping (blessings.vdata_c + dark_carnival_game_mode_modifiers.vdata_c).
// Top-level stays pure data + functions so hero-detail.cjs vm.runInNewContext works standalone.
const BLESSING_STAT_RULES = {
  'bl-9':  { kind: 'stat', label: '每级生命值', value: 3 },
  'bl-10': { kind: 'stat', label: '每级魔法值', value: 3 },
  'bl-14': { kind: 'stat', label: '每级魔法值', value: 6 },
  'bl-15': { kind: 'stat', label: '每级生命值', value: 6 },
  'bl-17': { kind: 'primary', value: 3 },
  'bl-18': { kind: 'primary', value: 3 },
  'bl-19': { kind: 'stat', label: '全属性', value: 2 },
  'bl-21': { kind: 'primary', value: 3 },
  'bl-23': { kind: 'stat', label: '全属性', value: 3 },
  'bl-41': { kind: 'stat', label: '直接魔法抗性', pct: true, value: 2 },
  'bl-42': { kind: 'stat', label: '移动速度', value: 4 },
  'bl-43': { kind: 'stat', label: '护甲', value: 2 },
  'bl-44': { kind: 'stat', label: '闪避', pct: true, value: 4 },
  'bl-45': { kind: 'stat', label: '移动速度', value: 4 },
  'bl-46': { kind: 'stat', label: '直接魔法抗性', pct: true, value: 4 },
  'bl-47': { kind: 'stat', label: '移动速度', value: 4 },
  'bl-48': { kind: 'stat', label: '移动速度', pct: true, value: 5 },
  'bl-49': { kind: 'stat', label: '攻击力', value: 4 },
  'bl-50': { kind: 'stat', label: '攻击速度', value: 5 },
  'bl-51': { kind: 'stat', label: '攻击力', value: 3 },
  'bl-52': { kind: 'attack_range', value: 80 },
  'bl-53': { kind: 'stat', label: '攻击速度', value: 10 },
  'bl-54': { kind: 'stat', label: '攻击力', value: 8 },
  'bl-55': { kind: 'stat', label: '攻击速度', pct: true, value: 5 },
  'bl-56': { kind: 'stat', label: '攻击吸血', pct: true, value: 8 },
  'bl-57': { kind: 'stat', label: '施法距离', value: 40 },
  'bl-58': { kind: 'stat', label: '技能增强', pct: true, value: 2 },
  'bl-59': { kind: 'stat', label: '施法距离', value: 40 },
  'bl-60': { kind: 'stat', label: '冷却时间减少', pct: true, value: 5 },
  'bl-61': { kind: 'stat', label: '技能增强', pct: true, value: 2 },
  'bl-62': { kind: 'stat', label: '作用范围', value: 50 },
  'bl-63': { kind: 'stat', label: '技能增强', pct: true, value: 2 },
  'bl-64': { kind: 'stat', label: '法术吸血', pct: true, value: 8 },
};

function collectBlessingStats(table, otherEffects, unlockedNodes, heroStats) {
  const primaryNames = { str: '力量', agi: '敏捷', int: '智力' };
  const add = (label, pct, node, raw, noteExtra) => {
    const id = label + (pct ? '%' : '');
    const entry = table.get(id) || { id, label, isPct: !!pct, sources: [], sum: 0 };
    const tierNote = node.trackName + ' 第' + (node.col + 1) + '阶' + (noteExtra ? ' · ' + noteExtra : '');
    entry.sources.push({
      slot: -1,
      item: node.itemId,
      name: node.name,
      field: node.itemId,
      raw,
      mult: 1,
      value: raw,
      group: '',
      priority: 0,
      note: tierNote,
      reason: '',
    });
    table.set(id, entry);
  };
  for (const node of (unlockedNodes || [])) {
    const rule = BLESSING_STAT_RULES[node.itemId];
    if (!rule) {
      if (node.desc) {
        otherEffects.push({
          slot: -1,
          name: '永久升级 · ' + node.trackName,
          title: node.name,
          body: node.desc,
        });
      }
      continue;
    }
    if (rule.kind === 'primary') {
      if (heroStats && heroStats.primary === 'all') {
        const split = +(rule.value / 3).toFixed(4);
        add('力量', false, node, split, '全才三分之一');
        add('敏捷', false, node, split, '全才三分之一');
        add('智力', false, node, split, '全才三分之一');
      } else {
        const lbl = primaryNames[heroStats && heroStats.primary] || '力量';
        add(lbl, false, node, rule.value, '主属性');
      }
    } else if (rule.kind === 'attack_range') {
      const isMelee = heroStats && heroStats.attackType === '近战';
      const val = isMelee ? rule.value * 0.5 : rule.value;
      add('攻击距离', false, node, val, isMelee ? '近战折半' : '远程全额');
    } else {
      add(rule.label, !!rule.pct, node, rule.value, '');
    }
  }
}
