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
wearer('buckler crimson_guard dc_vermillion_robe','玄冥光环','buckler',[['bonus_aoe_armor','护甲']]);
wearer('dc_arcanists_armor','盾护','arcanist',[['bonus_aoe_armor','护甲'],['bonus_aoe_mres','魔法抗性',true]]);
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
const ERMACOR_STAT_LABELS = { str: '力量', agi: '敏捷', int: '智力' };
function collectEquipmentStats(table, otherEffects, eq, slot, calc, attackType, slotConfig) {
  const passive=WEARER_PASSIVES[eq.key], rank=Number((/_(\d+)$/.exec(eq.key)||[])[1])||1;
  const chosenStat = eq.key === 'item_treads_of_ermacor' && slotConfig && Object.hasOwn(ERMACOR_STAT_LABELS, slotConfig.chosenStat)
    ? slotConfig.chosenStat
    : null;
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
    if(chosenStat && st.key==='bonus_selected_stat') {
      const chosenLabel = ERMACOR_STAT_LABELS[chosenStat];
      add(chosenLabel, false, st.key, st, { note: '已选' + chosenLabel });
      continue;
    }
    if(chosenStat && st.key==='bonus_all_stats') {
      const chosenLabel = ERMACOR_STAT_LABELS[chosenStat];
      for (const [k, otherLabel] of Object.entries(ERMACOR_STAT_LABELS)) {
        if (k === chosenStat) continue;
        add(otherLabel, false, st.key, st, { note: '未选属性（' + chosenLabel + '形态）' });
      }
      continue;
    }
    if(st.key==='bonus_secondary_stat'||(eq.key==='item_treads_of_ermacor'&&st.key==='bonus_all_stats'))label='未选的两项属性';
    if(label==='所选属性'||label==='未选的两项属性')reason='需确定切换状态';
    if(eq.key==='item_tranquil_boots' && ['移动速度','生命恢复'].includes(label))note='未破损时';
    add(label,st.isPct,st.key,st,{group:equipmentGroup(eq,label,st.isPct),note,reason});
  }
  if(chosenStat && eq.values) {
    const chosenLabel = ERMACOR_STAT_LABELS[chosenStat];
    const modeNote = '切换属性 · ' + chosenLabel + '形态';
    const modeFields = chosenStat === 'str'
      ? [['bonus_selected_health', '生命值', false], ['bonus_selected_health_regen', '生命恢复', false]]
      : chosenStat === 'agi'
        ? [['bonus_selected_armor', '护甲', false], ['bonus_selected_attack_speed', '攻击速度', false]]
        : [['bonus_selected_max_mana_percentage', '最大魔法值', true], ['bonus_selected_mana_regen', '魔法恢复', false]];
    for (const [field, label, pct] of modeFields) {
      const meta = eq.values[field];
      if (!meta) continue;
      add(label, pct, field, meta, { note: modeNote });
    }
  }
  if(passive) for(const [field,label,pct,requiredType] of passive.fields) {
    const meta=eq.values[field];
    if(!meta) continue;
    const priority=['item_crimson_guard','item_dc_vermillion_robe','item_ristuls_devotion'].includes(eq.key)?1:0;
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

// 节点效果由本版永久升级配置提供。这里只描述数值进入哪一项，百分比与固定值分开。
const BLESSING_STATS = {
  max_health_per_level: '每级生命值', max_mana_per_level: '每级魔法值',
  bonus_primary_stat: '主属性', bonus_all_stat: '全属性',
  bonus_magic_resistance: '直接魔法抗性%', bonus_movement_speed: '移动速度',
  bonus_armor: '护甲', bonus_evasion: '闪避%', bonus_movement_speed_pct: '移动速度%',
  bonus_attack_damage: '攻击力', bonus_attack_speed: '攻击速度', bonus_attack_range: '攻击距离',
  bonus_attack_speed_pct: '攻击速度%', bonus_lifesteal: '攻击吸血%',
  bonus_cast_range: '施法距离', bonus_spell_amp: '技能增强%', cooldown_reduction: '冷却时间减少%',
  bonus_aoe: '作用范围', bonus_spell_lifesteal: '法术吸血%',
};

// 这些已知效果只列说明，不加到英雄面板。值为旧图鉴的节点键词干；
// 两种开局强化共用 starting_augment，不能据这个旧键猜测具体档位。
const BLESSING_NON_STAT_TYPES = new Map([
  ['starting_enchantment_scroll', 'starting_augment'], ['starting_enchantment_scroll_upgrade', 'starting_augment'],
  ['potion_effectiveness', 'potion_recovery'], ['starting_life', 'starting_life'],
  ['max_life_starting_life', 'max_life'], ['bonus_starting_gold', 'starting_gold'],
  ['shop_reroll_cost', 'shop_reroll_cost'], ['limited_time_offer_slot', 'lto_slot'],
  ['shop_free_reroll', 'free_reroll'], ['shop_item_slot', 'shop_slot'],
  ['shop_discount_amount', 'discount_amount'], ['augment_cost', 'augment_cost'],
  ['life_cost', 'life_cost'], ['shop_discount_item', 'discount_item'], ['luck_increase', 'luck'],
  ['legendary_augment_chance', 'legendary_augment_chance'], ['augment_frequency', 'augment_frequency'],
]);
const LEGACY_NON_STAT_KEYS = new Set(BLESSING_NON_STAT_TYPES.values());

// 旧版离线图鉴只有节点键和“+数值”说明。保留这些快照的面板计算，不借用新版数值。
function legacyPanelType(kind) {
  const special = { health_per_level: 'max_health_per_level', mana_per_level: 'max_mana_per_level',
    cooldown: 'cooldown_reduction', aoe_bonus: 'bonus_aoe' };
  return special[kind] || 'bonus_' + kind;
}

function collectBlessingStats(table, otherEffects, unlockedNodes, heroStats) {
  const missingNodes = [];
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
    const legacy = node.type == null || node.type === '';
    const stem = legacy && typeof node.key === 'string' ? node.key.replace(/_\d+$/, '') : '';
    const type = legacy ? legacyPanelType(stem) : node.type;
    const stat = Object.hasOwn(BLESSING_STATS, type) ? BLESSING_STATS[type] : null;
    if (!stat) {
      const knownEffect = legacy ? LEGACY_NON_STAT_KEYS.has(stem) : BLESSING_NON_STAT_TYPES.has(type);
      if (!knownEffect) {
        missingNodes.push(node.name);
      } else if (node.desc) {
        otherEffects.push({
          slot: -1,
          name: '永久升级 · ' + node.trackName,
          title: node.name,
          body: node.desc,
        });
      }
      continue;
    }
    const value = legacy ? Number(/^\+(\d+(?:\.\d+)?)(?:%|\s)/.exec(node.desc)?.[1]) : node.value;
    if (!Number.isFinite(value)) {
      missingNodes.push(node.name);
      continue;
    }
    if (stat === '主属性') {
      if (heroStats && heroStats.primary === 'all') {
        const split = value / 3;
        add('力量', false, node, split, '全才三分之一');
        add('敏捷', false, node, split, '全才三分之一');
        add('智力', false, node, split, '全才三分之一');
      } else {
        const lbl = primaryNames[heroStats && heroStats.primary] || '力量';
        add(lbl, false, node, value, '主属性');
      }
    } else if (stat === '攻击距离') {
      const isMelee = heroStats && heroStats.attackType === '近战';
      const val = isMelee ? value * 0.5 : value;
      add('攻击距离', false, node, val, isMelee ? '近战折半' : '远程全额');
    } else {
      add(stat.replace(/%$/, ''), stat.endsWith('%'), node, value, '');
    }
  }
  return missingNodes;
}
