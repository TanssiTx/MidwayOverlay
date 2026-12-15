// 无依赖。没有资料时仅验证专题守卫；传入同版离线图鉴可复算十套配装。
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import vm from 'node:vm';

const source = readFileSync(new URL('../src/hidden-mechanics.js', import.meta.url), 'utf8');
const syntheticNode = { itemId: 'bl-1', type: 'luck_increase', value: 4, cost: 1 };
const tracks = Array.from({ length: 8 }, (_, i) => ({ id: 't' + i, nodes: Array(8).fill(syntheticNode) }));
function loadUnverified(clientBuildId, rows) {
  return vm.runInNewContext(source + '\n;({ badge: getHiddenMechanicsNavBadge(), builds: HM_BUDGET_BUILDS })', {
    DATA: { heroes: [], meta: { clientBuildId }, blessingsTree: { tracks: rows } },
    heroByName: new Map(), itemById: new Map([['bl-1', syntheticNode]]), INTERMISSION: {},
  });
}
const { builds, badge } = loadUnverified('older', tracks);
assert.equal(badge, '待核验');
for (const invalid of [undefined, [], tracks.slice(1), tracks.map((t, i) => i === 0 || i === 7 ? {...t, nodes: t.nodes.slice(1)} : t)])
  assert.equal(loadUnverified('27397758', invalid).badge, '待核验');
console.log('通过：版本或升级树不完整时专题仍可初始化为待核验。');
if (process.argv.includes('--synthetic')) process.exit(0);

function argument(name) {
  const index = process.argv.indexOf(name);
  if (index < 0) return null;
  assert.ok(process.argv[index + 1] && !process.argv[index + 1].startsWith('--'), name + ' 需要文件路径');
  return process.argv[index + 1];
}
const html = readFileSync(argument('--codex') || fileURLToPath(new URL('../output/index.html', import.meta.url)), 'utf8');
const raw = /<script\b[^>]*\bid=["']codex-data["'][^>]*>([\s\S]*?)<\/script>/i.exec(html);
assert.ok(raw, '离线图鉴缺少 codex-data');
const baseCodex = JSON.parse(raw[1]);
assert.equal(String(baseCodex.meta.clientBuildId), '27397758');
const statsFile = argument('--hero-stats');
const heroStatsByName = statsFile ? JSON.parse(readFileSync(statsFile, 'utf8')).heroes
  : Object.fromEntries(baseCodex.heroes.map(h => [h.name, h.stats]));
const eqByKey = new Map(baseCodex.equipment.map(e => [e.key, e]));
const itById = new Map(baseCodex.items.map(it => [it.id, it]));
assert.equal(builds.length, 10);

const BOSS_ARMOR = 65.0;
const BOSS_MR = 0.35;
const BOSS_HP = 150000.0;
const COMP_DISC = { 1: 238, 2: 475, 3: 760, 4: 1140 };
const SCROLL_DISC = { 1: 475, 2: 950, 3: 1520, 4: 2280 };
const UPGRADE_TOOL_LTO = 1200;
const EXTRACT_TOOL = 500;
const SHARD_LTO = 1120;
const REROLL_BUDGET = 1200;

const physMult = armor => (armor >= 0 ? 1 / (1 + 0.06 * armor) : 2 - 1 / (1 + 0.06 * (-armor)));
const affixRowVal = (aid, rowIdx, tier, ampPct = 0) => {
  const row = itById.get(aid).attrs[rowIdx];
  const label = row[0];
  const vals = [1, 2, 3, 4].map(i => Number(row[i]));
  let v;
  if (tier <= 4) {
    v = vals[tier - 1];
  } else {
    const [v3, v4] = [vals[2], vals[3]];
    if (['冷却', '魔耗', '充能恢复'].some(w => label.includes(w))) {
      const ratio = v3 < 100 ? (100 - v4) / (100 - v3) : 1;
      v = Math.min(99, Math.ceil(100 - (100 - v4) * ratio));
    } else {
      v = v4 + (v4 - v3);
    }
  }
  if (ampPct > 0 && v !== 0) {
    const isInt = vals.filter(x => x !== 0).every(x => Math.abs(x - Math.round(x)) < 1e-6);
    const raw = v * (1 + ampPct / 100);
    v = isInt ? Math.ceil(raw - 1e-9) : raw;
  }
  return v;
};

const evalExactDps = (b, ideal) => {
  const h = b.hero;
  const stH = heroStatsByName[h];
  const pri = stH.primary;
  let S = stH.str + stH.strGain * 25 + 5 + (pri === 'str' ? 9 : pri === 'all' ? 3 : 0);
  let A = stH.agi + stH.agiGain * 25 + 5 + (pri === 'agi' ? 9 : pri === 'all' ? 3 : 0);
  let I = stH.int + stH.intGain * 25 + 5 + (pri === 'int' ? 9 : pri === 'all' ? 3 : 0);
  if (b.souvenirs.includes('se-10')) {
    const baseStr = stH.str + stH.strGain * 25;
    I += baseStr;
    S -= baseStr;
  }
  let eqStr = 0, eqAgi = 0, eqInt = 0, eqDmg = 0, eqAs = 0, eqSpellAmp = 0, eqArmorRed = 0, eqSpellVuln = 0;
  let cdrMult = 0.95, mrRedMult = 1.0, ristulPct = 0.0, hydraMult = 0.0;
  const affSums = new Map(), affCdrs = new Map();
  let t4Seen = 0;

  for (const [ek, socks] of b.slots) {
    const effSocks = socks.map(([aid, tier, srcS]) => {
      let t = tier;
      if (!ideal) {
        if (srcS === 'ditto') t = ek === 'item_octarine_core' ? 4 : 3;
        else if (tier === 4 && (srcS === 'scroll' || srcS === 'comp')) {
          t4Seen += 1;
          if (ek === 'item_octarine_core' || t4Seen > 1) t = 3;
        }
      }
      return [aid, t, srcS];
    });
    const ampPct = effSocks.filter(([aid]) => aid === 'is-5').reduce((s, [aid, t]) => s + affixRowVal(aid, 0, t, 0), 0);
    const statPct = effSocks.filter(([aid]) => aid === 'is-1').reduce((s, [aid, t]) => s + affixRowVal(aid, 0, t, ampPct), 0);
    const m = 1 + statPct / 100;
    const eq = eqByKey.get(ek);
    const ev = {};
    for (const [vk, vv] of Object.entries(eq.values || {})) {
      if (vv.value !== '' && /^-?\d+(?:\.\d+)?$/.test(String(vv.value))) ev[vk] = Number(vv.value);
    }
    const sm = vk => (eq.values?.[vk]?.scaleStat ? m : 1);
    const allS = (ev.bonus_all_stats || 0) * sm('bonus_all_stats');
    eqStr += (ev.bonus_strength || 0) * sm('bonus_strength') + (ev.strength || 0) * sm('strength') + allS;
    eqAgi += (ev.bonus_agility || 0) * sm('bonus_agility') + (ev.agility || 0) * sm('agility') + allS;
    eqInt += (ev.bonus_intellect || 0) * sm('bonus_intellect') + allS;
    if (ek === 'item_treads_of_ermacor') {
      const sel = ev.bonus_selected_stat * sm('bonus_selected_stat');
      // 装备说明：所选属性 +30，另外两项 +12。上一步已把 +12 计入三项。
      const selectedDelta = sel - allS;
      if (b.chosenStat === 'int') eqInt += selectedDelta;
      else if (b.chosenStat === 'str') eqStr += selectedDelta;
      else {
        assert.equal(b.chosenStat, 'agi');
        eqAgi += selectedDelta;
        eqAs += ev.bonus_selected_attack_speed * sm('bonus_selected_attack_speed');
      }
    }
    eqDmg += (ev.bonus_damage || 0) * sm('bonus_damage') + (ev.damage || 0) * sm('damage');
    eqAs += (ev.bonus_attack_speed || 0) * sm('bonus_attack_speed');
    eqSpellAmp += (ev.spell_amp || 0) * sm('spell_amp') / 100;
    if ('bonus_cooldown' in ev) cdrMult *= Math.max(0, 1 - ev.bonus_cooldown * sm('bonus_cooldown') / 100);
    if (ek === 'item_watchers_gaze') {
      eqArmorRed += Math.abs(ev.corruption_armor ?? 8) * sm('corruption_armor');
      eqDmg += (ev.max_damage || 0) * sm('max_damage');
    }
    if (ek === 'item_devastator') mrRedMult *= 1 + 15 * m / 100;
    if (ek === 'item_bloodstone') eqSpellVuln += (ev.aura_spell_vulnerability ?? 8) * sm('aura_spell_vulnerability') / 100;
    if (ek === 'item_ristuls_devotion') ristulPct += (ev.damage_aura ?? 18) * sm('damage_aura') / 100;
    if (ek === 'item_hydras_breath') hydraMult = m;

    for (const [aid, t] of effSocks) {
      if (aid === 'is-1' || aid === 'is-5') continue;
      const attrs = itById.get(aid).attrs;
      for (let rIdx = 0; rIdx < attrs.length; rIdx++) {
        const val = affixRowVal(aid, rIdx, t, ampPct);
        const key = `${aid}:${rIdx}`;
        affSums.set(key, (affSums.get(key) || 0) + val);
        affCdrs.set(key, (affCdrs.get(key) ?? 1) * (1 - val / 100));
      }
    }
  }

  S += eqStr; A += eqAgi; I += eqInt;
  const sumA = (id, r) => affSums.get(`${id}:${r}`) || 0;
  const cdrA = (id, r) => affCdrs.get(`${id}:${r}`) ?? 1;
  if (h === '祈求者') I += 2 * sumA('hs-341', 0) * 3;
  const baseAtk = (stH.attackMin + stH.attackMax) / 2 + (pri === 'str' ? S : pri === 'agi' ? A : pri === 'int' ? I : 0.45 * (S + A + I));
  const ristulDmg = baseAtk * ristulPct;
  const atkDmg = baseAtk + ristulDmg + 15 + eqDmg;
  const spellAmp = 1 + 0.06 + eqSpellAmp + sumA('hs-178', 0) / 100 + sumA('hs-36', 0) * 14 / 100;
  const magicMult = (1 - BOSS_MR) * mrRedMult * (1 + eqSpellVuln) * spellAmp;
  const pm = physMult(Math.max(0, BOSS_ARMOR - eqArmorRed));
  const bat = stH.attackTime;
  const frostbiteDps = procsPerSec => {
    const fbFlat = 10 + sumA('sa-45', 0);
    const fbIntPct = (10 + sumA('sa-45', 1)) / 100;
    const fbDur = 4 + sumA('sa-44', 1);
    const effDur = fbDur < 20 ? fbDur * (1 - fbDur / 40) : 10;
    return procsPerSec * effDur * (fbFlat + I * fbIntPct);
  };
  const hydraRaw = hydraMult > 0 ? BOSS_HP * 0.025 * hydraMult : 0;

  let dps = 0;
  if (h === '矮人直升机') {
    const rps = Math.min(30, 10 + sumA('hs-231', 0));
    const phys = (Math.min(700, (100 + A + 15 + eqAs) * 1.05) / (100 * bat)) * atkDmg * pm;
    dps = (rps * 40 + frostbiteDps(rps + 1.5) + hydraRaw) * magicMult + phys;
  } else if (h === '莉娜') {
    if (ideal) assert.equal(cdrMult, 0, '莉娜理想模式未达零冷却');
    const bolts = 3 + sumA('sa-121', 0);
    const lbDmg = 1100 + sumA('hs-174', 0);
    const castsS = 1 / (20 * cdrMult + 0.69);
    const qCastsS = cdrMult === 0 ? 0 : 1 / (8 * cdrMult + 0.69);
    const fsStacks = 7 + sumA('hs-171', 0);
    const burnMult = 1 + (0.03 + sumA('sa-120', 0) / 100) * fsStacks;
    const lbRaw = (castsS * bolts * lbDmg + qCastsS * 380) * (1 + 0.25 * burnMult);
    dps = (lbRaw + frostbiteDps(castsS * bolts + qCastsS + 1.5) + hydraRaw) * magicMult;
  } else if (h === '祈求者') {
    if (ideal) assert.equal(cdrMult, 0, '祈求者理想模式未达零冷却');
    const meteors = 3 + sumA('sa-212', 0);
    const effM = meteors * 0.6;
    const mMain = 195 + sumA('hs-354', 0);
    const mBurn = 40 + sumA('hs-354', 1);
    const castsS = 1 / (20 * cdrMult + 0.85);
    dps = (castsS * effM * (3.5 * mMain + 3 * mBurn) + frostbiteDps(castsS * effM * 4.5 + 1.5)) * magicMult;
  } else if (h === '熊战士') {
    const asTot = Math.min(700, (100 + A + 15 + eqAs + 200 + sumA('hs-419', 0)) * 1.05);
    const aps = (asTot / (100 * bat)) * (1 + 0.133 * 0.4);
    const avgFs = 0.88 * (8 + sumA('hs-421', 0)) * (42 + sumA('hs-420', 0));
    const bdCh = Math.min(1, 0.15 + sumA('sa-85', 0) / 100);
    const bdMult = 1 + (1 + sumA('sa-85', 1)) / 100 * A;
    const critEv = 0.133 * bdMult + 0.867 * (bdCh * bdMult + (1 - bdCh));
    const ilP = (6 + sumA('sa-169', 0)) * (Math.min(700, 100 + A) / (100 * bat)) * (baseAtk + ristulDmg) * (0.4 + sumA('sa-170', 0) / 100) * pm;
    dps = aps * (atkDmg + avgFs) * critEv * pm + 0.5 * 3 * 1.5 * (0.35 * avgFs) * pm + ilP;
  } else if (h === '琼英碧灵') {
    const aps = Math.min(700, (100 + A + 15 + eqAs) * 1.05) / (100 * bat);
    const shots = aps * (1 + Math.min(1, 0.5 + sumA('hs-29', 0) / 100));
    const ptvUp = Math.min(1, (14 + sumA('hs-33', 0)) / (40 * cdrMult * cdrA('hs-32', 0)));
    const gsBonus = sumA('hs-30', 0);
    const atkM = ptvUp * shots * (atkDmg + gsBonus + baseAtk * (0.6 + sumA('hs-34', 0) / 100)) * magicMult +
      (1 - ptvUp) * shots * (atkDmg + gsBonus) * pm;
    dps = atkM + (shots * 0.5 * (10 + 0.5 * I) + frostbiteDps(shots * ptvUp + shots * 0.5 + 1) + hydraRaw) * magicMult;
  } else if (h === '天穹守望者') {
    const apsBoth = (Math.min(700, (100 + A + 15 + eqAs + 145 + sumA('hs-433', 0)) * 1.05) / (100 * bat)) * 2;
    const swS = apsBoth / 3;
    const swDmg = (550 + sumA('hs-437', 0)) * (1 + sumA('sa-207', 0) / 100);
    dps = (swS * swDmg + frostbiteDps(swS + 3) + hydraRaw) * magicMult + apsBoth * atkDmg * pm;
  } else if (h === '巨魔战将') {
    const fAs = (10 + sumA('hs-253', 0)) * (30 + sumA('hs-254', 0));
    const rawNo = (100 + A + 15 + eqAs + fAs) * 1.05;
    const rawUlt = (100 + A + 15 + eqAs + fAs + 200 + sumA('hs-262', 0)) * 1.05;
    const btUp = Math.min(1, 6.5 / Math.min(20, 50 * cdrMult * cdrA('hs-263', 0)));
    const aps = (btUp * (rawUlt / (100 * bat)) + (1 - btUp) * (Math.min(700, rawNo) / (100 * bat))) * (1 + 0.133 * 0.4);
    const bdCh = Math.min(1, 0.15 + sumA('sa-85', 0) / 100);
    const bdMult = 1 + (1 + sumA('sa-85', 1)) / 100 * A;
    let rem = 1, evC = 0;
    for (const [ch, mu] of [[bdCh, bdMult], [0.2, 2.5], [0.05, 1.5]].sort((x, y) => y[1] - x[1])) {
      const p = rem * ch; evC += p * mu; rem -= p;
    }
    const critEv = 0.133 * bdMult + 0.867 * (evC + rem);
    dps = aps * atkDmg * critEv * pm * 1.1 + aps * atkDmg * (20 + sumA('sa-40', 0)) / 100;
  } else if (h === '电炎绝手') {
    const shredShots = 7 + sumA('hs-139', 0);
    const shredUp = Math.min(1, (shredShots / 7) / (11 * cdrMult * cdrA('hs-140', 0)));
    const baseAps = Math.min(700, (100 + A + 15 + eqAs) * 1.05) / (100 * bat);
    const effAps = shredUp * 7 + (1 - shredUp) * baseAps + (1 / 1.5);
    const shredHit = (60 + sumA('hs-138', 0)) + atkDmg * (0.75 + sumA('hs-138', 1) / 100);
    const phys = (shredUp * 7 * shredHit + (1 - shredUp) * baseAps * atkDmg + (1 / 1.5) * atkDmg) * physMult(Math.max(0, BOSS_ARMOR - Math.min(45, shredShots * 2)));
    dps = phys + (effAps * 0.5 * (10 + 0.5 * I) + frostbiteDps(effAps * 0.5 + 1) + hydraRaw) * magicMult;
  } else if (h === '狙击手') {
    const aps = Math.min(700, (100 + A + 15 + eqAs) * 1.05) / (100 * bat);
    const phys = aps * (atkDmg + Math.min(1, 0.4 + sumA('hs-201', 0) / 100) * (140 + sumA('hs-200', 0))) * pm;
    const pure = aps * atkDmg * (20 + sumA('sa-40', 0)) / 100;
    dps = phys + pure + (aps * 0.5 * (10 + 0.5 * I) + frostbiteDps(aps * 1.5 + 1) + hydraRaw) * magicMult;
  } else if (h === '凯') {
    const aps = Math.min(700, (100 + A + 15 + eqAs) * 1.05) / (100 * bat);
    const bdCh = Math.min(1, 0.15 + sumA('sa-85', 0) / 100);
    const bdMult = 1 + (1 + sumA('sa-85', 1)) / 100 * A;
    const critEv = 0.133 * bdMult + 0.867 * (bdCh * bdMult + (1 - bdCh));
    const ilP = (6 + sumA('sa-169', 0)) * (Math.min(700, 100 + A) / (100 * bat)) * (baseAtk + ristulDmg) * (0.4 + sumA('sa-170', 0) / 100) * pm;
    dps = aps * atkDmg * critEv * pm + aps * atkDmg * 6 * (7 + sumA('hs-87', 0)) / 100 * pm + ilP;
  }

  const bareRaw = b.slots.reduce((s, [ek]) => s + eqByKey.get(ek).cost, 0);
  let scrollG = 0, compG = 0;
  for (const [, socks] of b.slots) {
    for (const [, tier, srcS] of socks) {
      if (srcS === 'upgrade_scroll') scrollG += SCROLL_DISC[4];
      else if (srcS === 'upgrade_comp') compG += COMP_DISC[4];
      else if (srcS === 'scroll') scrollG += SCROLL_DISC[tier];
      else if (srcS === 'comp') compG += COMP_DISC[tier];
    }
  }
  const totalGold = (bareRaw - b.discSave) + SHARD_LTO + scrollG + compG + UPGRADE_TOOL_LTO + EXTRACT_TOOL + REROLL_BUDGET;
  return [Math.round(dps), totalGold];
};

let prevIdeal = Infinity;
const BOOTS_SET = new Set([
  'item_arcane_boots', 'item_berserkers_sabatons', 'item_boots', 'item_boots_of_bearing',
  'item_dc_boots_of_bearing', 'item_dc_force_boots', 'item_dc_tranquil_boots', 'item_gravel_foot',
  'item_guardian_greaves', 'item_phase_boots', 'item_power_treads', 'item_slippers_of_the_abyss',
  'item_treads_of_ermacor', 'item_tranquil_boots',
]);
const ltoKeys = new Set(baseCodex.equipment.filter(e => e.isLto).map(e => e.key));
const leafSockets = (k, seen = new Set()) => {
  const e = eqByKey.get(k);
  if (!e || !e.recipe || seen.has(k)) return 1;
  const comps = e.recipe.components || [];
  if (!comps.length) return 1;
  const next = new Set(seen);
  next.add(k);
  return comps.reduce((s, c) => s + leafSockets(c, next), 0);
};
for (const [rank, b] of builds.entries()) {
  const hp = baseCodex.heroPools[b.hero];
  const legalEq = new Set([...hp.shopItems, ...hp.antiques, ...ltoKeys]);
  const legalSv = new Set([...hp.souvenirPool, ...hp.flexSouvenirPool]);
  const heldSvNames = new Set(b.souvenirs.map(s => itById.get(s).name));
  assert.equal(b.souvenirs.length, 3);
  assert.equal(new Set(b.souvenirs).size, 3);
  for (const s of b.souvenirs) assert.ok(legalSv.has(s), `${b.hero} 使用非法纪念品 ${s}`);
  assert.equal(b.slots.length, 4);
  assert.ok(b.slots.filter(([ek]) => BOOTS_SET.has(ek)).length <= 1, `${b.hero} 重复穿鞋`);

  let totalSocks = 0, t5Up = 0, t5Ditto = 0, t4Nat = 0, doozyCnt = 0, freeCnt = 0;
  let upLoc = '', dittoLoc = '';
  for (const [ek, socks] of b.slots) {
    assert.ok(legalEq.has(ek), `${b.hero} 使用池外装备 ${ek}`);
    const expS = leafSockets(ek);
    assert.equal(socks.length, expS, `${b.hero} ${ek} 孔位数不符`);
    totalSocks += expS;
    for (const [aid, tier, srcS] of socks) {
      const it = itById.get(aid);
      assert.ok(it && !it.dropDisabled && baseCodex.reportCatalog.entries[it.clientKey]?.p !== 'Scepter', `${b.hero} 使用非法或神杖未付费词条 ${aid}`);
      if (it.cat === 'hero_skill') assert.equal(it.hero, b.hero, `${b.hero} 使用他英雄词条 ${aid}`);
      if (it.cat === 'souvenir_affix') assert.ok(heldSvNames.has(it.target), `${b.hero} 使用未持有纪念品词条 ${aid}`);
      const baseTier = Math.min(4, tier);
      assert.ok(it.attrs.some(row => Number(row[baseTier]) !== 0), `${b.hero} ${aid} 在 ${tier} 档全为 0`);
      if (srcS === 'upgrade_scroll' || srcS === 'upgrade_comp') { assert.equal(tier, 5); t5Up++; upLoc = `${ek}:${aid}`; }
      else if (srcS === 'ditto') { assert.equal(tier, 5); t5Ditto++; dittoLoc = `${ek}:${aid}`; }
      else if (srcS === 'doozy') { assert.ok(aid === 'is-5' && tier === 3); doozyCnt++; }
      else if (srcS === 'free') { assert.ok(it.cat !== 'item_socket' && tier <= 3); freeCnt++; }
      else if (srcS === 'scroll') { assert.ok(it.cat === 'item_socket' && tier <= 4); if (tier === 4) t4Nat++; }
      else if (srcS === 'comp') { assert.ok(it.cat !== 'item_socket' && tier <= 4); if (tier === 4) t4Nat++; }
      else assert.fail(`未知词条来源：${srcS}`);
    }
  }
  assert.equal(totalSocks, b.totalSockets);
  assert.ok(t5Up === 1 && t5Ditto === 1 && upLoc === dittoLoc, `${b.hero} 远古升级与复印哥位置不一致`);
  assert.ok(t4Nat <= 2 && doozyCnt === 1 && freeCnt <= 4, `${b.hero} 高阶或免费配额超标`);

  const [dpsBase, gold] = evalExactDps(b, false);
  const [dpsIdeal] = evalExactDps(b, true);
  assert.equal(gold, b.totalGold, `${b.hero} 造价不一致：实算 ${gold} vs 记录 ${b.totalGold}`);
  assert.ok(gold <= 38000, `${b.hero} 超出 38,000 金预算`);
  assert.equal(dpsBase, b.dpsBase, `${b.hero} 保守每秒伤害不一致：实算 ${dpsBase} vs 记录 ${b.dpsBase}`);
  assert.equal(dpsIdeal, b.dpsIdeal, `${b.hero} 理想每秒伤害不一致：实算 ${dpsIdeal} vs 记录 ${b.dpsIdeal}`);
  assert.ok(dpsIdeal < prevIdeal, `Top 10 未严格降序：#${rank + 1} ${b.hero} (${dpsIdeal}) >= ${prevIdeal}`);
  prevIdeal = dpsIdeal;
}
console.log('通过：10 套配装的英雄池、孔位、词条来源、造价、两档木桩输出及排名。');
