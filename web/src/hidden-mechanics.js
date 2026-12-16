  // 迷乱奇境隐藏机制：版本配置、模型参考与历史变化分别说明。
  const HM_VERIFIED_BUILD = '27397758';
  const HIDDEN_MECHANICS_GROUPS = [
    { groupKey: 'prob-truth', label: '概率与运气' },
    { groupKey: 'shop-blacktech', label: '商店控池与洗邪异' },
    { groupKey: 'econ-eldritch', label: '经济与邪异配额' },
    { groupKey: 'breakpoints-tech', label: '质变奇点与永续' },
    { groupKey: 'equip-roi', label: '配装与孔位红黑榜' },
    { groupKey: 'relics-ceiling', label: '纪念品与极限输出' },
    { groupKey: 'boss-bugs', label: '首领盲区与版本录' },
  ];

  // 保留配置快照的字段，供维护者本机的客户端核对脚本读取。卷轴整数列仅用于截断假设。
  const HM_RULES = {
    "affix": {
      "base": [1, 1, 0.5, 1.25],
      "shardScepterBonus": 0.6,
      "step": 0.25,
      "limits": [0, 0, 0, 0.25, 0.25, 0.5, 0.5, 0.75, 0.75, 1, 1, 1.5, 1.5, 2],
      "legendary": 0.01, "increment": 0.002, "rare": 0.08, "uncommon": 0.30,
      "itemSlot": 10, "component": 0,
      "scrollTruncatedWeights": [60, 25, 12, 2],
      "ancientLevel": 5,
      "baseCosts": [250, 500, 800, 1200],
      "scrollPriceMult": 2.0,
      "upgradeToolCost": 1500,
      "extractToolCost": 500,
      "cleanseToolCost": 1000,
      "augmentDiscountPct": 5
    },
    "shop": {
      "upgradeMult": 12,
      "antiqueUpgradeEff": 0.75,
      "antiqueBase": 0.1,
      "unaffordableFirst": 0.04,
      "unaffordableReroll": 0.2,
      "seenNotBought": 0.5,
      "skippedAffordable": 0.05,
      "lowCostMult": 0.02,
      "lowCostPct": 20,
      "rerollStep": 15,
      "rerollQuad": 5,
      "tomeStart": -0.25,
      "tomeStep": 0.25,
      "tomeBaseCost": 500,
      "sellbackCrossRound": 0.75
    },
    "economy": {
      "rolloverStep": 5,
      "rolloverMin": 75,
      "xpKillTargetPct": 80,
      "xpAfterExhaustedPct": 30,
      "eliteChest": { "gold": 55, "tome": 15, "goldAndAffix": 15, "goldAndLife": 15 }
    },
    "combat": {
      "maxAttackSpeed": 700,
      "rocketBarrageHzCap": 30,
      "ursaBaseStacks": [5, 6, 7, 8],
      "kunkkaRumAffix": [3, 5, 7, 9],
      "dazzleBodyReductionLock": 20,
      "princesKnifeSpellAmpDebuff": 40,
      "lifestealerRageThreshold": 30
    },
    "roshanGrabRange": 400,
    "spotlight": {
      "radius": [305, 290, 275, 260, 245, 230],
      "fixed": [120, 130, 140, 150, 160, 170],
      "percent": [31, 33, 35, 37, 39, 41],
      "healReduction": 50
    },
    "apex": { "firstVisit": 1, "returnDelay": 12, "ascension": 5, "chance": 25, "book": 500, "scroll": 250, "hits": [12, 14, 17, 19, 22, 24] }
  };

  // 同一木桩基准下的逐孔配装；从仓库根运行 node web/tests/hidden-mechanics-regression.mjs 可复算。
  const HM_BUDGET_BUILDS = [
    {"hero":"矮人直升机","chosenStat":"int","souvenirs":["se-72","se-25","se-10"],"discSave":2220,"totalSockets":24,"totalGold":37245,"dpsBase":37736,"dpsIdeal":42492,"note":"亲王短刀镶超绝蛙强化增幅放大双远古霜燃伤害，4 孔顶满 30 发每秒弹幕上限。","slots":[["item_dc_princes_knife",[["is-5",3,"doozy"],["sa-45",5,"upgrade_comp"],["sa-45",5,"ditto"],["sa-45",4,"comp"],["sa-45",3,"free"],["sa-45",3,"free"],["sa-45",3,"comp"],["sa-45",3,"comp"]]],["item_treads_of_ermacor",[["is-1",3,"scroll"],["sa-44",4,"comp"],["sa-44",3,"free"],["sa-44",3,"free"],["sa-44",3,"comp"],["hs-231",3,"comp"],["hs-231",3,"comp"]]],["item_hydras_breath",[["is-1",2,"scroll"],["hs-231",3,"comp"],["hs-231",2,"comp"],["hs-232",2,"comp"],["hs-235",2,"comp"]]],["item_octarine_core",[["sa-45",3,"comp"],["sa-45",3,"comp"],["hs-243",2,"comp"],["hs-244",2,"comp"]]]]},
    {"hero":"莉娜","chosenStat":"int","souvenirs":["se-75","se-76","se-25"],"discSave":3050,"totalSockets":20,"totalGold":36705,"dpsBase":17932,"dpsIdeal":35660,"note":"单件满强化质变：双远古基础属性配稀有基础与超绝蛙强化增幅达 406.25% 零冷却，配合血精石与圣斧减 30% 魔抗连发神灭斩（全程常规词条，不依赖神杖池）。","slots":[["item_octarine_core",[["is-1",5,"upgrade_scroll"],["is-1",5,"ditto"],["is-1",3,"scroll"],["is-5",3,"doozy"]]],["item_bloodstone",[["is-1",3,"scroll"],["sa-121",4,"comp"],["hs-174",4,"comp"],["hs-174",3,"free"],["sa-45",3,"free"],["sa-120",3,"free"]]],["item_devastator",[["is-1",3,"scroll"],["is-1",1,"scroll"],["hs-174",3,"comp"],["hs-174",3,"comp"],["hs-174",3,"free"]]],["item_hydras_breath",[["sa-45",3,"comp"],["sa-44",3,"comp"],["hs-174",2,"comp"],["hs-171",2,"comp"],["hs-172",2,"comp"]]]]},
    {"hero":"祈求者","chosenStat":"int","souvenirs":["se-159","se-160","se-25"],"discSave":3050,"totalSockets":20,"totalGold":34785,"dpsBase":10489,"dpsIdeal":22463,"note":"单件满强化质变：玲珑心双远古配超绝蛙强化增幅达成零冷却无限陨石，全包仅 34,785 金且只穿一双鞋。","slots":[["item_octarine_core",[["is-1",5,"upgrade_scroll"],["is-1",5,"ditto"],["is-1",3,"scroll"],["is-5",3,"doozy"]]],["item_bloodstone",[["is-1",3,"scroll"],["sa-212",4,"comp"],["sa-212",3,"free"],["sa-45",4,"comp"],["sa-45",3,"free"],["hs-341",3,"free"]]],["item_treads_of_ermacor",[["is-1",2,"scroll"],["sa-45",3,"comp"],["sa-45",3,"comp"],["sa-44",3,"free"],["sa-44",3,"comp"],["hs-354",2,"comp"],["hs-354",2,"comp"]]],["item_dc_timeless_relic",[["is-1",2,"scroll"],["hs-354",3,"comp"],["hs-356",2,"comp"]]]]},
    {"hero":"熊战士","chosenStat":"agi","souvenirs":["se-153","se-38","se-127"],"discSave":2100,"totalSockets":25,"totalGold":37470,"dpsBase":13127,"dpsIdeal":14723,"note":"亲王短刀增幅双远古太刀敏捷暴击，本版 8 层基础怒意配守卫之眼破甲。","slots":[["item_dc_princes_knife",[["is-5",3,"doozy"],["sa-85",5,"upgrade_comp"],["sa-85",5,"ditto"],["sa-85",4,"comp"],["sa-85",3,"free"],["sa-85",3,"free"],["sa-85",3,"comp"],["sa-85",3,"comp"]]],["item_treads_of_ermacor",[["is-1",3,"scroll"],["hs-420",3,"free"],["hs-420",3,"free"],["hs-420",3,"comp"],["hs-420",2,"comp"],["hs-420",2,"comp"],["hs-420",2,"comp"]]],["item_watchers_gaze",[["is-1",4,"scroll"],["hs-421",3,"comp"],["hs-421",3,"comp"],["hs-421",2,"comp"]]],["item_ristuls_devotion",[["is-1",2,"scroll"],["hs-421",2,"comp"],["sa-169",3,"comp"],["sa-170",3,"comp"],["hs-419",2,"comp"],["hs-423",2,"comp"]]]]},
    {"hero":"琼英碧灵","chosenStat":"int","souvenirs":["se-88","se-25","se-36"],"discSave":2200,"totalSockets":24,"totalGold":36870,"dpsBase":12970,"dpsIdeal":14491,"note":"亲王短刀、血精石、圣斧与怪蛇之息齐聚本英雄池，越界全魔法伤害绕过首领 65 护甲。","slots":[["item_dc_princes_knife",[["is-5",3,"doozy"],["sa-45",5,"upgrade_comp"],["sa-45",5,"ditto"],["sa-45",4,"comp"],["sa-45",3,"free"],["sa-45",3,"free"],["sa-45",3,"comp"],["sa-45",3,"comp"]]],["item_bloodstone",[["is-1",2,"scroll"],["sa-44",3,"free"],["sa-44",3,"free"],["sa-44",3,"comp"],["hs-29",3,"comp"],["hs-29",2,"comp"]]],["item_devastator",[["is-1",4,"scroll"],["hs-29",2,"comp"],["hs-33",2,"comp"],["hs-32",2,"comp"],["hs-32",2,"comp"]]],["item_hydras_breath",[["is-1",2,"scroll"],["hs-34",2,"comp"],["hs-34",2,"comp"],["hs-30",2,"comp"],["hs-36",2,"comp"]]]]},
    {"hero":"天穹守望者","chosenStat":"int","souvenirs":["se-143","se-142","se-25"],"discSave":2200,"totalSockets":25,"totalGold":36480,"dpsBase":11361,"dpsIdeal":11776,"note":"调谐核心本版延长 6 秒，仅需 1 孔即可本体与分身常驻，亲王短刀增幅双远古霜燃。","slots":[["item_dc_princes_knife",[["is-5",3,"doozy"],["sa-45",5,"upgrade_comp"],["sa-45",5,"ditto"],["sa-45",4,"comp"],["sa-45",3,"free"],["sa-45",3,"free"],["sa-45",3,"comp"],["sa-45",3,"comp"]]],["item_treads_of_ermacor",[["is-1",2,"scroll"],["hs-442",3,"free"],["sa-44",3,"free"],["sa-44",3,"comp"],["sa-44",3,"comp"],["hs-437",2,"comp"],["hs-437",2,"comp"]]],["item_dc_khanda",[["is-1",3,"scroll"],["hs-437",3,"comp"],["hs-437",2,"comp"],["sa-207",3,"comp"],["sa-207",2,"comp"]]],["item_hydras_breath",[["is-1",2,"scroll"],["sa-207",2,"comp"],["hs-433",2,"comp"],["hs-443",2,"comp"],["hs-439",2,"comp"]]]]},
    {"hero":"狙击手","chosenStat":"int","souvenirs":["se-22","se-25","se-36"],"discSave":2200,"totalSockets":21,"totalGold":35855,"dpsBase":7173,"dpsIdeal":7469,"note":"完人之锤纯粹伤害稳定触发霜燃，艾莫克之鞋 7 孔增幅双远古霜燃，超远距离安全输出。","slots":[["item_treads_of_ermacor",[["is-5",3,"doozy"],["sa-45",5,"upgrade_comp"],["sa-45",5,"ditto"],["sa-45",4,"comp"],["sa-45",3,"free"],["sa-45",3,"free"],["sa-45",3,"comp"]]],["item_dc_khanda",[["is-1",2,"scroll"],["sa-40",3,"free"],["sa-40",3,"free"],["sa-40",3,"comp"],["sa-40",3,"comp"]]],["item_watchers_gaze",[["is-1",3,"scroll"],["sa-44",3,"comp"],["sa-44",3,"comp"],["sa-44",3,"comp"]]],["item_hydras_breath",[["is-1",2,"scroll"],["hs-200",2,"comp"],["hs-200",2,"comp"],["hs-201",2,"comp"],["hs-195",2,"comp"]]]]},
    {"hero":"电炎绝手","chosenStat":"int","souvenirs":["se-25","se-36","se-8"],"discSave":2300,"totalSockets":25,"totalGold":36850,"dpsBase":6906,"dpsIdeal":7167,"note":"霹雳铁手高频触发闪电与双远古霜燃，搭配欺诈师斗篷 7 孔双人护盾且不重复出鞋。","slots":[["item_dc_trickster_cloak",[["is-5",3,"doozy"],["sa-45",5,"upgrade_comp"],["sa-45",5,"ditto"],["sa-45",4,"comp"],["sa-45",3,"free"],["sa-45",3,"free"],["sa-45",3,"comp"]]],["item_treads_of_ermacor",[["is-1",2,"scroll"],["sa-44",3,"free"],["sa-44",3,"free"],["sa-44",3,"comp"],["hs-139",2,"comp"],["hs-139",2,"comp"],["hs-139",2,"comp"]]],["item_bloodstone",[["is-1",3,"scroll"],["hs-140",2,"comp"],["hs-140",2,"comp"],["hs-138",3,"comp"],["hs-138",2,"comp"],["hs-138",2,"comp"]]],["item_hydras_breath",[["is-1",2,"scroll"],["hs-129",2,"comp"],["hs-142",2,"comp"],["hs-144",2,"comp"],["hs-145",2,"comp"]]]]},
    {"hero":"巨魔战将","chosenStat":"agi","souvenirs":["se-22","se-38","se-33"],"discSave":2100,"totalSockets":25,"totalGold":36710,"dpsBase":5605,"dpsIdeal":5924,"note":"亲王短刀增幅双远古完人之锤纯粹伤害，战斗专注突破 700 攻速上限绕过高护甲。","slots":[["item_dc_princes_knife",[["is-5",3,"doozy"],["sa-40",5,"upgrade_comp"],["sa-40",5,"ditto"],["sa-40",4,"comp"],["sa-40",3,"free"],["sa-40",3,"free"],["sa-40",3,"comp"],["sa-40",3,"comp"]]],["item_treads_of_ermacor",[["is-1",3,"scroll"],["sa-85",3,"free"],["sa-85",3,"free"],["sa-85",3,"comp"],["sa-85",3,"comp"],["hs-254",2,"comp"],["hs-254",2,"comp"]]],["item_watchers_gaze",[["is-1",3,"scroll"],["hs-254",3,"comp"],["hs-253",3,"comp"],["hs-253",3,"comp"]]],["item_ristuls_devotion",[["is-1",2,"scroll"],["hs-262",2,"comp"],["hs-262",2,"comp"],["hs-263",2,"comp"],["hs-263",2,"comp"],["hs-261",2,"comp"]]]]},
    {"hero":"凯","chosenStat":"agi","souvenirs":["se-80","se-38","se-127"],"discSave":2100,"totalSockets":25,"totalGold":35570,"dpsBase":2639,"dpsIdeal":2771,"note":"亲王短刀增幅双远古太刀敏捷暴击，配合幻象与影武长刀流血稳定输出。","slots":[["item_dc_princes_knife",[["is-5",3,"doozy"],["sa-85",5,"upgrade_comp"],["sa-85",5,"ditto"],["sa-85",4,"comp"],["sa-85",3,"free"],["sa-85",3,"free"],["sa-85",3,"comp"],["sa-85",3,"comp"]]],["item_treads_of_ermacor",[["is-1",2,"scroll"],["sa-169",3,"free"],["sa-169",3,"free"],["sa-169",3,"comp"],["hs-87",2,"comp"],["hs-87",2,"comp"],["hs-87",2,"comp"]]],["item_watchers_gaze",[["is-1",3,"scroll"],["sa-170",3,"comp"],["sa-170",3,"comp"],["hs-87",2,"comp"]]],["item_ristuls_devotion",[["is-1",2,"scroll"],["hs-89",2,"comp"],["hs-89",2,"comp"],["hs-90",2,"comp"],["hs-90",2,"comp"],["hs-77",2,"comp"]]]]}
  ];

  // 兼容旧版章节与书签链接，无缝导向新版七大专题。
  const HM_LEGACY_TOPICS = {
    'growth': 'rarity-luck',
    'blessing-cost': 'rarity-luck',
    'blessing-gains': 'rarity-luck',
    'blessing-area': 'rarity-luck',
    'augments': 'bucket-weight',
    'affix-roll': 'bucket-weight',
    'socket-scaling': 'zero-cd-ceil',
    'economy': 'shop-weights',
    'shop-stock': 'shop-weights',
    'shop-dealer': 'drop-wash-hoard',
    'combat': 'zero-cd-ceil',
    'combat-stats': 'zero-cd-ceil',
    'affix-breakpoints': 'sustain-traps',
    'protection': 'team-roi-tables',
    'relics': 'relic-tiers-synergy',
    'souvenir-synergy': 'relic-tiers-synergy',
    'econ-eldritch': 'lto-eldritch',
    'stages': 'gold-xp-rollover',
    'run-tempo': 'gold-xp-rollover',
    'wave-timing': 'gold-xp-rollover',
    'elite-control': 'boss-blindspots',
    'bosses': 'boss-blindspots',
    'arena-bosses': 'boss-blindspots',
    'finale': 'boss-blindspots',
    'apex-route': 'boss-blindspots',
    'budget-max-dps': 'budget-ceiling',
    'team-equip-roi': 'team-roi-tables',
    'equip-bugs': 'version-bug-log',
  };

  const hmRawTracks = Array.isArray(DATA && DATA.blessingsTree && DATA.blessingsTree.tracks)
    ? DATA.blessingsTree.tracks : [];
  const hmTracks = hmRawTracks.filter(t => t && typeof t.id === 'string' && Array.isArray(t.nodes));
  const hmNodes = hmTracks.flatMap(t => t.nodes.filter(Boolean));
  const hmSpend = (track, depth = track && track.nodes ? track.nodes.length : 0) =>
    (track && Array.isArray(track.nodes) ? track.nodes : []).slice(0, depth).reduce((s, n) => s + (Number(n && n.cost) || 0), 0);
  const hmBonus = (type, nodes = hmNodes) =>
    (nodes || []).reduce((s, n) => s + (n && n.type === type && Number.isFinite(n.value) ? n.value : 0), 0);

  function isHiddenMechanicsDataVerified() {
    if (String(DATA && DATA.meta && DATA.meta.clientBuildId || '') !== HM_VERIFIED_BUILD) return false;
    if (hmRawTracks.length !== 8 || hmTracks.length !== 8) return false;
    for (const tr of hmTracks) {
      if (!Array.isArray(tr.nodes) || tr.nodes.length !== 8) return false;
      for (const n of tr.nodes) {
        if (!n || typeof n.itemId !== 'string' || !itemById.has(n.itemId)) return false;
        if (typeof n.type !== 'string' || !n.type || !Number.isFinite(n.value) || !Number.isFinite(n.cost)) return false;
      }
    }
    const rules = INTERMISSION?.rewardRules;
    const shop = rules?.affixShop, weights = rules?.lto?.weights, gold = rules?.combatGoldSplit;
    if (![shop?.lifePrice, shop?.lifeMaxPrice, shop?.lifeIncreasePerAsc, shop?.costs?.[1], shop?.scrollPriceMult,
          gold?.endOfRound, gold?.kills, gold?.stars].every(Number.isFinite)) return false;
    if (!Array.isArray(weights) || !weights.every(w => typeof w?.label === 'string' && Number.isFinite(w.weight) && w.weight >= 0) ||
        !weights.some(w => w.weight > 0)) return false;
    if (!Array.isArray(shop.scrollWeights) || shop.scrollWeights.length !== 4 ||
        !shop.scrollWeights.every(w => Number.isFinite(w) && w >= 0) || !shop.scrollWeights.some(w => w > 0)) return false;
    if (!itemById.get('is-5') || !itemById.get('el-1')) return false;
    return true;
  }

  const hmVerified = isHiddenMechanicsDataVerified();
  const hmDefaultTrack = hmVerified ? hmTracks[7] : (hmTracks[0] || null);
  const hmGrowth = {
    track: hmDefaultTrack ? hmDefaultTrack.id : '',
    hero: heroByName.has('斧王') ? '斧王' : (DATA.heroes[0] ? DATA.heroes[0].name : ''),
    level: 20,
    depth: hmDefaultTrack ? Math.min(8, Math.max(1, hmDefaultTrack.nodes.length)) : 1,
  };

  function hmProjection(hero, level, depths, gear = []) {
    const build = {
      hero: hero.name, level, treeMode: 'custom', treeDepth: depths,
      slots: gear.map(itemKey => ({ itemKey, sockets: [] })),
    };
    return heroPanelValues(hero, level, computeBuildTotals(build));
  }

  function hmRouteGains(track, from, to) {
    const selected = track.nodes.slice(from, to);
    const seen = new Set();
    const effects = [];
    for (const n of selected) {
      if (seen.has(n.type)) continue;
      seen.add(n.type);
      const value = hmBonus(n.type, selected);
      const stat = BLESSING_STATS[n.type];
      switch (n.type) {
        case 'bonus_attack_range': effects.push('攻击距离近战 +' + value / 2 + '、远程 +' + value); break;
        case 'bonus_magic_resistance': effects.push('直接魔抗 +' + value + ' 个百分点'); break;
        case 'starting_enchantment_scroll': effects.push('随机普通强化 ' + value + ' 个'); break;
        case 'starting_enchantment_scroll_upgrade': {
          const rank = hmBonus(n.type, track.nodes.slice(0, to));
          effects.push('初始强化升至' + hmRequire(RARITY_TIERS[rank]).label);
          break;
        }
        case 'potion_effectiveness': effects.push('药水效果 +' + value + '%'); break;
        case 'starting_life': effects.push('初始复活 +' + value); break;
        case 'max_life_starting_life': effects.push('初始复活和持有上限各 +' + value); break;
        case 'bonus_starting_gold': effects.push('开局 +' + value + ' 金'); break;
        case 'shop_reroll_cost': effects.push('刷新费 −' + value + '%'); break;
        case 'limited_time_offer_slot': effects.push('限时优惠 +' + value + ' 栏'); break;
        case 'shop_free_reroll': effects.push('每局免费刷新 +' + value + ' 次'); break;
        case 'shop_item_slot': effects.push('商品 +' + value + ' 栏'); break;
        case 'shop_discount_amount': effects.push('折扣商品额外优惠 ' + value + '%'); break;
        case 'augment_cost': effects.push('强化降价 ' + value + '%'); break;
        case 'life_cost': effects.push('生命降价 ' + value + '%'); break;
        case 'shop_discount_item': effects.push('刷新时有 ' + value + '% 几率多一件商品打折'); break;
        case 'luck_increase': effects.push('运气 +' + value); break;
        case 'legendary_augment_chance': effects.push('传奇强化基础几率翻倍'); break;
        case 'augment_frequency': effects.push('带强化的配件 +' + value + ' 件'); break;
        default:
          hmRequire(typeof stat === 'string' ? stat : null);
          effects.push(stat.replace(/%$/, '') + ' +' + value + (stat.endsWith('%') ? '%' : ''));
      }
    }
    return effects.join('，');
  }

  class MissingMechanicsData extends Error {}
  function hmRequire(value) {
    if (value == null) throw new MissingMechanicsData();
    return value;
  }

  function makeHiddenMechanicsCatalog() {
    const { affix, shop: shopRule, economy } = HM_RULES;
    const { affixShop: shop, lto, combatGoldSplit } = INTERMISSION.rewardRules;
    const gear = key => {
      const full = String(key).startsWith('item_') ? String(key) : 'item_' + key;
      return hmRequire(equipByKey.get(full));
    };
    const sv = name => hmRequire(souvenirByName.get(name));
    const item = id => hmRequire(itemById.get(id));
    const hero = name => hmRequire(heroByName.get(name));
    // 在发布搜索目录前解析它实际使用的引用，包含只在导入按钮中使用的孔位。
    for (const build of HM_BUDGET_BUILDS) {
      hero(build.hero);
      build.souvenirs.forEach(item);
      for (const [key, sockets] of build.slots) {
        gear(key);
        for (const [affixId] of sockets) item(affixId);
      }
    }
    for (const track of hmTracks) hmRouteGains(track, 0, track.nodes.length);
    for (const h of DATA.heroes) {
      const pool = HERO_POOLS[h.name];
      if (!Array.isArray(pool?.souvenirPool) || !Array.isArray(pool?.flexSouvenirPool)) throw new MissingMechanicsData();
    }
    const num = n => Number(n).toLocaleString('zh-CN', { maximumFractionDigits: 2 });
    const money = n => num(n) + ' 金';
    const luckNodes = hmNodes.filter(n => n.type === 'luck_increase').map(n => n.value);
    const totalLuck = luckNodes.reduce((a, b) => a + b, 0);
    const ltoTotalWeight = lto.weights.reduce((s, w) => s + w.weight, 0);
    const ltoGearWeight = lto.weights.filter(w => w.label === '限定池装备').reduce((sum, w) => sum + w.weight, 0);
    const eldritchRows = (itemsByCat.get('eldritch') || []).map(el => {
      const attrs = el.attrs || [];
      const row = attrs[0] || ['效果', el.desc || '—', '—', '—'];
      return [el, row[0] || '惩罚项', row[1] || '—', row[2] || '—', row[3] || '—'];
    });
    const scrollCfgWeights = shop.scrollWeights;
    const scrollCfgText = scrollCfgWeights.map(w => String(Number(w))).join(' / ');
    const scrollCfgLegPct = (Number(scrollCfgWeights[3]) / scrollCfgWeights.reduce((a, b) => a + Number(b), 0) * 100).toFixed(1).replace(/\.0$/, '');
    const scrollTruncText = affix.scrollTruncatedWeights.join(' / ');
    const rankedBudgetBuilds = HM_BUDGET_BUILDS.map((b, idx) => ({ ...b, idx }))
      .sort((a, b) => b.dpsIdeal - a.dpsIdeal);
    const linaBuild = HM_BUDGET_BUILDS.find(b => b.hero === '莉娜') || HM_BUDGET_BUILDS[1];
    const sharedHeroes = (...svNames) => {
      const ids = svNames.map(n => sv(n).id).filter(Boolean);
      return {
        candidates: DATA.heroes.filter(h => {
          const pool = HERO_POOLS[h.name];
          return Boolean(pool) && ids.every(id => pool.souvenirPool.includes(id) || pool.flexSouvenirPool.includes(id));
        }),
      };
    };

    const exclusiveRosterRows = [
      ['矮人直升机', [sv('火箭装置'), sv('僚机徽章')], [sv('飞行员电台')], [sv('燃油阵列')], '—', '火箭装置提供无敌炮塔弹幕，僚机徽章铺满追踪弹幕；燃油阵列仅首次攻击生效。'],
      ['天穹守望者', [sv('调谐核心'), sv('爆火幽魂'), sv('双倍泡泡')], '—', [sv('乱流电容器')], '—', '调谐核心本版延长 6 秒，本体与分身常驻；爆火幽魂每 3 次攻击发射满额幽魂，双倍泡泡全叠加。'],
      ['昆卡', [sv('船长舵轮')], [sv('小船'), sv('铁帆弯刀')], [sv('深海之足')], '—', '船长舵轮 1 级学大招配合洪流风暴清场控杀；铁帆弯刀强化可叠加潮汐使者充能。'],
      ['朗戈', [sv('跺脚节拍器'), sv('无底食道')], [sv('蛙仔脚蹼')], [sv('绝唱乐谱')], '—', '节拍器踩点连发蛙力千钧，无底食道永久叠加力量配五倍全伤害护盾，脚蹼将力量转为增伤。'],
      ['祈求者', [sv('塔拉克的三重天球'), sv('邪阳之镜')], [sv('盖斯特的聚焦透镜'), sv('布鲁冯特之金辉光环')], [sv('塞卓昂的四重碎片')], '—', '三重天球提供三倍陨石清场，邪阳之镜双充能附带灼烧；聚焦透镜清理杂兵稳定。'],
      ['琼英碧灵', [sv('越界行者之衣')], [sv('无休之弹'), sv('亡魂护符')], '—', [sv('神枪手燧发枪')], '越界行者之衣 1 级学大招且击杀续时常驻，全魔法伤害绕过高护甲；燧发枪受冷却限制。'],
      ['莉娜', [sv('隐燃之魂'), sv('碎裂之矢')], [sv('最亮核心')], [sv('龙翼')], '—', '隐燃之魂高攻速叠霜燃颅骨，碎裂之矢对单体首领发射三道神灭斩。'],
      ['熊战士', [sv('熊童军肩带')], [sv('横行之爪'), sv('利爪撕碎者')], [sv('脏脏利爪')], '—', '本版怒意上限提至 8 层且神杖不再吞冷却强化，熊童军三只无敌熊崽极速叠满。'],
      ['巨魔战将', [sv('迷幻盐')], [sv('狂暴乐队')], [sv('狂战士器具')], [sv('飞斧戏法')], '迷幻盐 1 级学大招且击杀续时，拉长极少数可突破 700 攻速上限的爆发窗口。'],
      ['玛西', [sv('风暴束衣'), sv('皇家护卫肩带')], [sv('弹跳之靴')], [sv('搬运工护手')], '—', '风暴束衣脉冲刷新小技能并突破移速上限，护卫肩带 400 码全队共享护盾。'],
      ['凯', [sv('隼影护符'), sv('共鸣打刀')], [sv('克洛的老伙计')], [sv('能手之爪')], '—', '隼影护符触发印记大幅减少双系最长冷却，共鸣打刀本版强化兼增斩击段数与缩短间隔。'],
      ['风行者', [sv('带刃箭羽'), sv('晴风细绳')], [sv('巨兽之筋')], [sv('散射棱镜')], '—', '带刃箭羽闪避反射箭矢触发特效，晴风细绳叠加全伤加深且本版延至 8 秒。'],
      ['电炎绝手', [sv('自动火炮'), sv('散射铁手')], [sv('龙炎炮弹')], [sv('翻糖饼干')], '—', '自动火炮大招持续发射电光石火，散射铁手 1.0 基础攻击间隔一次打三目标极速触发特效。'],
      ['狙击手', [sv('训练瞄准镜'), sv('弹鼓')], [sv('短管枪筒')], [sv('高射炮弹')], '—', '训练瞄准镜 1 级学大招穿透连狙永久叠加敏捷，短管枪筒本版 2 倍爆头且冷却降至 8 秒。'],
      ['森海飞霞', [sv('种子连发器'), sv('强盗之网')], [sv('松鼠瞄准镜')], [sv('针叶铁蒺藜')], '—', '种子连发器普攻无冷却触发爆栗出击，强盗之网种树自动引爆野地奇袭持续控制。'],
      ['神谕者', [sv('虚妄先知的手稿'), sv('命运之轮')], [sv('织焰者的火花')], [sv('命运纺织者的丝线')], '—', '手稿大招结束本关永久叠加全伤，命运之轮本版暴击率提至 35%，强化暴击伤害达 200%。'],
      ['贝格至友', [sv('鲸吞宝珠'), sv('诅咒口哨')], [sv('胆囊肿胀'), sv('丰饶外衣')], '—', '—', '鲸吞宝珠击杀扩大范围并续时，诅咒口哨为友军共享治疗与双吸血。'],
      ['破晓辰星', [sv('脉冲星爆炸'), sv('闪光重锤')], [sv('太阳能电池')], [sv('向阳铠甲')], '—', '本版技能全面降蓝耗，脉冲星爆炸落地掷满重锤，太阳能电池蓝耗降至 25 点。'],
      ['伐木机', [sv('扭曲锯刃'), sv('带刺护板')], [sv('生命锯链')], [sv('旋风装置')], '—', '扭曲锯刃 1 级学大招发射多发锯盘，带刺护板按活性护甲层数环绕纯粹伤害迷你锯。'],
      ['军团指挥官', [sv('指挥官战号'), sv('石堂城护手')], [sv('古铜军团徽章'), sv('焚火烙印')], '—', '—', '战号 1 级学大招召唤无敌步兵帮全队刷攻击，石堂城护手令全队普攻触发勇气之霎。'],
      ['剧毒术士', [sv('巢居之瓮'), sv('瘴毒之牙')], [sv('毒蛇挂坠')], [sv('怨血腺体')], '—', '巢居之瓮合并蛇棒堆高炮台（本版强化新增血量加成），瘴毒之牙亡语降魔抗扩毒星。'],
      ['玛尔斯', [sv('大角斗场'), sv('猎枪')], [sv('全面谴戒')], [sv('军团战旗')], '—', '大角斗场双环叠加且本版强化延长持续时间，猎枪终点大范围 150% 爆炸清理杂兵。'],
      ['水晶室女', [sv('北极外套'), sv('霜冻吊坠')], [sv('极寒手杖')], [sv('微型冰屋')], '—', '北极外套把极寒领域改为可移动光环，霜冻吊坠全图新星兼给全队厚盾。'],
      ['斧王', [sv('血腥战旗'), sv('狂暴旋翼')], [sv('血腥浓汤')], [sv('刽子手的磨刀石')], '—', '血腥战旗嘲讽光环双倍转圈计数，狂暴旋翼五次激活后进入高频转圈爆发。'],
      ['戴泽', [sv('咒术兰华'), sv('虚无徽记')], [sv('德尊护符')], '—', [sv('掘墓人斗篷')], '咒术兰华普攻扩散剧毒之触叠加减甲，虚无徽记强化灵魂攻速与吸血反哺本体。'],
      ['虚无之灵', [sv('以太回响'), sv('回荡手套')], [sv('跨维度之刃'), sv('裂隙急救包')], '—', '—', '以太回响位移起终点留双残阴兼顾控场与爆炸，回荡手套将护盾量转为常驻攻速。'],
      ['光之守卫', [sv('巫师法杖'), sv('神圣法衣')], [sv('念珠')], [sv('天界鞍座')], '—', '巫师法杖每次施法叠加 50% 伤害与范围，神圣法衣致盲之光提供全队全伤害护盾。'],
      ['工程师', [sv('集束电荷'), sv('备用线圈')], [sv('医疗弹簧')], [sv('爆炸性军械')], '—', '集束电荷粘性炸弹裂变至多 20 枚清怪极快，备用线圈地面无敌电塔持续电击。'],
      ['米拉娜', [sv('旭日箭袋'), sv('唤星者之视')], [sv('月行者鞍座')], '—', [sv('月光箭羽')], '旭日箭袋大招令全队普攻附带天界法伤，唤星者之视四秒高频流星轰炸爆发极高。'],
      ['裂魂人', [sv('沉重骰子')], [sv('统帅华服'), sv('位面转移护手')], [sv('狂乱哨声')], '—', '沉重骰子本版新增 50% 重击吸血且可无限连锁，位面转移护手大幅提攻速并加 25% 触发率。'],
      ['黑暗贤者', [sv('袖珍镜'), sv('量子指套')], [sv('依什卡菲尔的万花筒')], '—', [sv('达玛瑞克斯的腰带')], '袖珍镜施法召唤墙幻象铺满战场，量子指套聚怪叠智力并赋予全范围分裂。'],
    ].map(([hName, t0, t1, t2, t3, note]) => [hero(hName), t0, t1, t2, t3, note]);

    return [
      // ==================== 第 1 章：概率与运气 ====================
      {
        id: 'bucket-weight',
        groupKey: 'prob-truth',
        shortTitle: '强化分桶与镶嵌权重',
        tag: { text: '隐藏机制', tone: 'mech' },
        icon: item('is-5').icon,
        title: '强化分桶规则：只有镶嵌进孔才影响刷新池',
        summary: '商店刷新强化先分专属桶与通用池，再在技能与纪念品间按实时权重抽桶。卷轴留背包不镶嵌不加权重；永久升级第一行只改品质档位，不改技能概率。',
        keywords: '分桶 权重 镶嵌 背包 卷轴 先天技能 魔晶 神杖 通用池 强化增幅 属性被动',
        callout: {
          label: '核心机制结论',
          verdict: '仅已镶嵌进装备孔位的词条每条加 +0.25 同桶权重；留在背包未镶嵌加成为 0',
          tone: 'value',
          note: '配件自带强化 100% 只出技能或纪念品专属词条；只有商店独立附魔卷轴栏有 10% 概率落入通用物品池（属性被动、主动技能、强化增幅、额外充能），其余 90% 仍走专属分桶。',
        },
        blocks: [
          {
            title: '专属分桶的初始权重与触发门槛',
            source: 'Build ' + HM_VERIFIED_BUILD + ' 客户端核实',
            wide: true,
            columns: ['分桶类型', '初始权重', '解锁与首次倾斜', '控池要点'],
            rows: [
              ['普通技能或终极技能', '1.00', '开局生效，每镶嵌 1 条同技能词条 +0.25', '前 3 关同桶加权上限为 0，第 4 关起再集中镶嵌定向追核心技能。'],
              ['已持有纪念品', '1.00', '拿到后立即入池，同享每孔 +0.25 倾斜', '不打算强化的功能纪念品会稀释主核池，高难宁缺毋滥。'],
              ['英雄先天技能', '0.50', '基础权重减半，但同样吃镶嵌加权', '不易污染核心池；若先天技能强力，中期补孔即可追平。'],
              ['阿哈利姆魔晶或神杖技能', '1.25（未解锁为 0）', '未买绝不出池；解锁后首次补权 +0.60（合计 1.85）', '未买前无废词条占池；刚买完下一轮商店最容易出对应强化。'],
              ['通用物品强化（属性、主动、增幅、充能）', '独立槽 10%，配件 0%', '与技能分桶分两步计算，不受镶嵌加权影响', '追四档属性被动、强化增幅或额外充能只能盯独立卷轴槽与事件，配件绝不出。'],
            ],
          },
          {
            title: '第 1–14 关单桶镶嵌加权封顶表',
            source: '超额不生效，不限总孔数',
            compact: true,
            columns: ['关卡区间', '单桶最高加权', '吃满需已镶嵌条数', '控池节奏'],
            rows: [
              ['第 1–3 关', '0.00', '不加权', '前 3 关平权抽取，不必强插过渡词条。'],
              ['第 4–5 关', '+0.25', '1 条', '核心技能或纪念品插 1 条即吃满当关倾斜。'],
              ['第 6–7 关', '+0.50', '2 条', '2 条封顶，第 3 条只加战力不加权重。'],
              ['第 8–9 关', '+0.75', '3 条', '第 2 幕首领前可把核心桶权重顶到 1.75。'],
              ['第 10–11 关', '+1.00', '4 条', '第 3 幕单桶权重翻倍至 2.00，成型提速。'],
              ['第 12–13 关', '+1.50', '6 条', '常规商店末期，主核 6 孔把权重拉到 2.50。'],
              ['第 14 关', '+2.00', '8 条', '终场上限，仅影响掉落强化。'],
            ],
            footnote: '加权只按同一目标桶已镶嵌进身上装备的词条数计数，不看品质高低；1 档普通与 4 档传说提供相同同桶权重。桌面奇境工具箱的强化分桶试算中，魔晶与神杖解锁状态可随 GSI 同步或手动切换，纪念品与已镶条数需手动录入。',
          },
          {
            title: '背包留卷轴与提前镶嵌对比',
            source: '控池防坑指南',
            columns: ['操作习惯', '对商店强化池的影响', '建议做法'],
            rows: [
              ['卷轴留在背包或储藏处不镶嵌', '权重加成为 0，商店刷新不统计未镶嵌卷轴', '过渡词条暂存背包，避免抬高无用技能权重。'],
              ['廉价 1–2 档核心词条先插空孔', '立即触发 +0.25 同桶倾斜，显著提高同桶高档刷新率', '第 4 关起见到核心廉价词条可直接垫孔抬高同桶权重。'],
              ['副技能随手插满杂牌词条', '抬高副技能桶权重，直接稀释主核占比', '宁可让过渡装备空孔，不往废桶垫词条。'],
            ],
          },
        ],
      },
      {
        id: 'rarity-luck',
        groupKey: 'prob-truth',
        shortTitle: '品质保底与 36 点运气',
        tag: { text: '进阶攻略', tone: 'guide' },
        icon: hmTracks[7].nodes[7].icon,
        title: '永久升级第一行真相、卷轴权重配置与 36 点运气生效范围',
        summary: '永久升级第一行强化分支与护身符运气分支只提升品质与带词条配件数，不改技能分桶。独立卷轴按客户端配置 ' + scrollCfgText + ' 抽取且不吃传说保底，满级 36 点运气作用于 6 处系统。',
        keywords: '永久升级 第一行 护身符 运气 36点 传奇保底 附魔卷轴 60 25 12.5 2.5 12 2 截断 伪随机',
        callout: {
          label: '品质封顶与保底分家',
          verdict: '商店最高出 4 档传说；唯有强化升级工具可升至 5 档远古（硬上限）；独立卷轴不吃传说保底',
          tone: 'gold',
          note: '配件自带强化享每次未出传说 +0.2% 保底（罕见 30%，稀有 8%，传说 1%，护身符第 4 阶翻倍至 2%）；独立卷轴客户端配置权重为 ' + scrollCfgText + '（传说占 ' + scrollCfgLegPct + '%），若按整数截断推算为 ' + scrollTruncText + '（约 2.02%），目前服务端是否截断尚未证实，本页按配置口径区分列示，不改写未证实的实际概率。整局参考高阶配额为 1 颗传说升远古、复印哥复制第 2 颗远古，外加 1–2 颗自然传说。',
        },
        blocks: [
          {
            title: '永久升级强化线与运气线的作用边界',
            source: '常见误传核实',
            wide: true,
            columns: ['常见说法', '客户端判定', '底层机制'],
            rows: [
              ['点满第一行强化末尾会影响商店技能池', '不成立', '该分支只加属性与开局随机强化品级，完全不改商店技能或纪念品分桶权重。'],
              ['运气满级 36 点对商店和掉落没用', '不成立', '6 个节点合计 ' + totalLuck + ' 点运气（' + luckNodes.join(' + ') + '）已接入 6 处系统：词条升档、多词条判定、商店打折与高品质刷新、木箱品质、高阶掉落与部分队伍均值结算。'],
              ['买独立附魔卷轴能垫传说保底', '不成立', '递增保底（+0.2%）只服务配件附带强化，独立卷轴走固定权重表，不累积也不消耗保底。'],
              ['带强化配件 +1 会多送独立卷轴栏', '不成立', '护身符第 8 阶只增加商店中带词条的配件数，不加独立卷轴栏。'],
            ],
          },
          {
            title: '哪些机制吃运气或触发率加成，哪些走固定随机',
            source: '判定分界',
            wide: true,
            columns: ['判定归类', '代表技能、纪念品与系统', '构筑建议'],
            rows: [
              ['吃护身符 36 点运气', '配件词条品质、多词条率、木箱品级、高阶奖励与部分事件', '高难优先点满护身符路线，多人点满可抬高队伍均值。'],
              ['吃随机效果触发几率加成', '巨力重击、多重施法、沉重骰子、咒术兰华、种子连发器、奥林匹斯护手、幸运胫骨', '裂魂人位面转移护手本版新增 +25% 触发率，开大期间重击与骰子连锁爆发明显提升。'],
              ['不吃运气（固定权重表）', '独立卷轴配置 ' + scrollCfgText + '（整数截断推算为 ' + scrollTruncText + '，服务端是否截断未证实）、限时特惠 63 比 13 比 15 比 5 比 5、精英宝箱 55 比 15 比 15 比 15', '靠控池、扩栏位与留钱应对，运气不改大类占比。'],
            ],
          },
          {
            title: '永久升级逐阶收益对照（含 36 点运气与 8 条路线实算）',
            source: '交互对照工具',
            wide: true,
            growthTool: true,
            columns: ['路线', '阶数与效果', '本阶花费', '累计花费'],
            rows: hmTracks.flatMap(t => t.nodes.map((n, i) => [
              t.name, '第 ' + (i + 1) + ' 阶 · ' + item(n.itemId).name + '：' + item(n.itemId).desc, n.cost + ' 点', hmSpend(t, i + 1) + ' 点',
            ])),
          },
        ],
      },

      // ==================== 第 2 章：商店控池与洗邪异 ====================
      {
        id: 'shop-weights',
        groupKey: 'shop-blacktech',
        shortTitle: '商店权重与压现金防压权',
        tag: { text: '黑科技', tone: 'tech' },
        icon: hmTracks[5].nodes[3].icon,
        title: '商店刷新 8 重隐藏倍率与压现金控池打法',
        summary: '桌面试算用直接配件、当前余额和手录货架来比较候选。普通成装与直出古董的加权不同；这些倍率不能换算成某件物品的实际出货率。',
        keywords: '商店 权重 刷新 12倍 古董 9.25倍 压权 跳过 压现金 免费刷新 刷新费 属性书',
        callout: {
          label: '规避压权核心规则',
          verdict: '买得起却跳过刷新会触发 0.05 倍压权（叠乘已见 0.50 倍后仅剩 1/40）；买不起时刷新不触发压权',
          tone: 'gold',
          note: '对同一件手录商品，若刷新前的余额已低于报价，模型只记已见半权；余额未知时也不判为买得起。',
        },
        blocks: [
          {
            title: '商店刷新 8 重隐藏权重',
            source: '工具箱结合 GSI 与手录货架/刷新推算',
            wide: true,
            columns: ['触发条件', '参考倍率', '如何读工具箱提示'],
            rows: [
              ['持有普通成装的直接配件', '×' + shopRule.upgradeMult, '权重按直接配件计算。挂件也能提醒更底层的散件，但游戏是否按多层配方加权仍待核验。'],
              ['持有本英雄直出古董的直接配件', '×9.25', '模型保留普通成装定向增量的 75%：1 + (12 − 1) × 0.75 = 9.25。'],
              ['直出古董（无直接配件）', '×' + shopRule.antiqueBase, '只检查本局背包；过去打造过该古董不等于现在已持有。'],
              ['本轮商店已刷出但未购买', '×' + shopRule.seenNotBought + ' 倍', '本轮见过的商品降半权，减少连续重复。'],
              ['现金买得起却跳过并刷新', '×' + shopRule.skippedAffordable + '（连同已见共 ×0.025）', '先核对当前报价；同样的相对权重，在不同候选池中的占比也不同。'],
              ['进店首次上架时现金买不起', '×' + shopRule.unaffordableFirst + ' 倍', '刚进后台按兜里现金摆货，昂贵大件难首刷亮相。'],
              ['手动刷新时现金买不起', '×' + shopRule.unaffordableReroll + ' 倍', '权重高于首刷 5 倍，且不会触发 0.05 倍压权惩罚。'],
              ['成品价格不到当前现金的 ' + shopRule.lowCostPct + '%', '×' + shopRule.lowCostMult + ' 倍', '后期现金充裕时自动压低便宜散件至 2% 权重。'],
            ],
            footnote: '桌面奇境工具箱的候选权重推算中，GSI 仅同步英雄、金币、库存、魔晶与神杖；本轮货架商品、已见/跳过记录与付费刷新次数需手动录入。权重占比用于比较相对优先级，不代表实战单格出货率。',
          },
          {
            title: '付费刷新涨价表与属性书热度',
            source: '免费刷新不增加涨价次数',
            wide: true,
            columns: ['刷新价档', '第 1 刷', '第 2 刷', '第 3 刷', '第 4 刷', '控费建议'],
            rows: [
              ['第 1–4 关', '50 金', '70 金', '100 金', '140 金', '表中是基础刷价，未扣永久升级的 5% 减免。'],
              ['第 5–9 关', '125 金', '145 金', '175 金', '215 金', '连续付刷的加价依次为 20、30、40 金。'],
              ['第 10–14 关', '200 金', '220 金', '250 金', '290 金', '免费刷新不推进本关的涨价计数。'],
              ['属性书热度（起价 500 金，每买 +500 金）', '初始降温 -0.25', '每次付费刷新回暖 +0.25', '—', '—', '首见属性书时被压权，每次付费刷新回暖 +0.25；别无刷硬等，也别为高价书浪费刷新费。'],
            ],
          },
        ],
      },
      {
        id: 'drop-wash-hoard',
        groupKey: 'shop-blacktech',
        shortTitle: '丢地洗邪异与无限囤配件',
        tag: { text: '黑科技', tone: 'tech' },
        icon: gear('dc_vambrace').icon,
        title: '零成本丢地洗纯净白板与零刷新费连买通用配件',
        summary: '商店扫描玩家已拥有物品时只查主栏、背包与储藏处，不检测地面。利用这一特性，可 0 金币把恶性邪异配件洗成纯净白板，也能免刷新连买多件通用底材。',
        keywords: '丢地 洗邪异 白板 恶魔刀锋 臂甲 极 艾莫克之鞋 退货 100% 75% 净化工具 囤配件',
        callout: {
          label: '同轮退货与补货的计算前提',
          verdict: '同商店阶段丢地洗邪异净亏 0 金；补刷白板强制原价无折扣，通用底材是 2,000 金的臂甲',
          tone: 'gold',
          note: '第一纠偏：补刷出的白板配件硬编码强制 0% 折扣，不会随机打折。第二纠偏：同时合成极与艾莫克之鞋的底材是 2,000 金的臂甲，不是莫尔迪基安的臂章。',
        },
        blocks: [
          {
            title: '四步操作：0 金把带恶性邪异的配件洗成纯净白板',
            source: '对比 1,000 金强化净化工具',
            wide: true,
            columns: ['步骤', '操作顺序（以带邪异恶魔刀锋合大炮为例）', '底层原因'],
            rows: [
              ['第 1 步：买下脏配件立刻丢地上', '买下带恶性邪异的恶魔刀锋，在合成前立刻丢到地上。', '商店只扫描主栏、背包与储藏处，丢地即判定不再持有该配件。'],
              ['第 2 步：买卷轴或任意配件触发补货', '不要直接卖回商店，接着买下合成卷轴或任意便宜物品。', '购买任意物品会触发货架缺件重算；直接卖回会保留原邪异词条。'],
              ['第 3 步：买下补出的纯净白板', '原位置会补发一件无强化、无邪异、原价的纯净恶魔刀锋，买下完成合成。', '补货分支固定清空全部强化与邪异编号，不会再刷出邪异代价。'],
              ['第 4 步：同阶段捡起脏配件全额退货', '本轮商店结束前捡起地上脏配件卖回商店，拿回 100% 原价（净亏 0 金）。', '本模式取消 10 秒退货倒计时，同轮买入未合成散件全额退货；跨关卖按 75% 回收。'],
            ],
          },
          {
            title: '零刷新费无限连买：8 大共用底材速查',
            source: '按同一商店阶段、不付刷新费估算',
            wide: true,
            columns: ['共用配件', '单价', '可免刷新批量供应的核心分支', '囤货价值'],
            rows: [
              [gear('dc_vambrace'), money(gear('dc_vambrace').cost), [gear('dc_apex'), gear('treads_of_ermacor')], '只要顶层成装未合成，循环买臂甲、丢地上、买便宜物品补货，即可一口气买够多件臂甲同时供给极与艾莫克之鞋。'],
              [gear('mystic_staff'), money(gear('mystic_staff').cost), [gear('dc_apex'), gear('devastator'), gear('wand_of_the_brine'), gear('wind_waker')], '法核与全才核心底材，覆盖 6 条顶配合成分支，一轮囤两把省下数百刷新费。'],
              [gear('reaver'), money(gear('reaver').cost), [gear('dc_apex'), gear('dc_giants_ring')], '前排与力量核顶配底材，覆盖极、巨人之戒、浩劫巨锤、盛势闪光、撒旦之邪力共 5 分支。'],
              [gear('ultimate_orb'), money(gear('ultimate_orb').cost), [gear('dc_spell_prism'), gear('dc_telescope'), gear('ethereal_blade')], '功能装通用底材，通向法术棱镜、望远镜、虚灵之刃、斯嘉蒂之眼、锻星炉共 5 分支。'],
              [gear('hyperstone'), money(gear('hyperstone').cost), [gear('assault')], '物理队攻速底材，通向强袭胸甲、精灵外衣、雷神之锤、银月之晶共 4 分支。'],
              [gear('eagle'), money(gear('eagle').cost), [gear('dc_apex')], '敏捷核三分支底材，通向极、蝴蝶与迅疾闪光。'],
              [gear('demon_edge'), money(gear('demon_edge').cost), '正义之斧、代达罗斯之殇、金箍棒（3 分支）', '物理暴击与破甲核心散件，常用于丢地洗邪异。'],
              [gear('lesser_crit'), money(gear('lesser_crit').cost), '绝刃、代达罗斯之殇（2 分支）', '单件 2,000 金兼顾中期战力与后期双分支转职。'],
            ],
          },
        ],
      },

      // ==================== 第 3 章：经济与邪异配额 ====================
      {
        id: 'gold-xp-rollover',
        groupKey: 'econ-eldritch',
        shortTitle: '未拿金币结转与经验红线',
        tag: { text: '进阶攻略', tone: 'guide' },
        icon: UI_ICONS.cogs,
        title: '双池拆分、跨关结转率与 80% 击杀经验衰减红线',
        summary: '漏捡金币或没拿满三星不会全丢：未拿金币按难度比例滚入下关，未拿经验 100% 全额结转。单关击杀经验触及 80% 红线后骤降至三折，切忌拖关刷怪。',
        keywords: '金币 经验 结转 滚存 80% 衰减 精英宝箱 买命 500 800 星级',
        callout: {
          label: '跨关结转与经验衰减',
          verdict: '未拿金币按难度由 100% 递减至 75% 滚入下关；未拿经验恒定 100% 全额滚入下关',
          tone: 'health',
          note: '桌面奇境工具箱的 16 关流程速览内置跨关结转试算器（关次与已得金币需手动录入；GSI 仅同步英雄、金币、库存、魔晶与神杖，不上报过关结算）。单关击杀经验达到 80% 池上限后溢出仅给 30%，切忌为了贪经验拖关。',
        },
        blocks: [
          {
            title: '各难度跨关结转与额外生命封顶价',
            source: '同局不涨价，难度 4 起封顶 800 金',
            wide: true,
            compact: true,
            columns: ['挑战难度', '未拿金币结转率', '未拿经验结转率', '额外生命原价', '满折扣生命价'],
            rows: [0, 1, 2, 3, 4, 5].map(asc => {
              const keep = Math.max(economy.rolloverMin, 100 - asc * economy.rolloverStep);
              const lifeBase = Math.min(shop.lifeMaxPrice, shop.lifePrice + asc * shop.lifeIncreasePerAsc);
              const lifeDisc = Math.round(lifeBase * (100 - hmBonus('life_cost')) / 100);
              return ['难度 ' + (asc + 1), keep + '%', '100%', money(lifeBase), money(lifeDisc)];
            }),
            footnote: '额外生命同局连续购买不涨价。无复活阵亡每次扣 30% 最大生命（上限 90%），回后台买 1 条命即清除惩罚。',
          },
          {
            title: '每关金币分配、经验衰减与精英宝箱分布',
            source: 'Build ' + HM_VERIFIED_BUILD + ' 客户端核实',
            wide: true,
            columns: ['经济模块', '官方比例或权重', '运营策略'],
            rows: [
              ['常规战斗关金币池拆分', '过关 ' + combatGoldSplit.endOfRound + '%，击杀 ' + combatGoldSplit.kills + '%，星级 ' + combatGoldSplit.stars + '%', '第 13 关总池 4,000 金（星级占 1,000 金）；高难 75% 结转下每漏 1,000 金净亏 250 金。'],
              ['击杀经验池耗尽红线', '达 ' + economy.xpKillTargetPct + '% 后溢出经验降至 ' + economy.xpAfterExhaustedPct + '%（金币 50%）', '正常清怪即可吃满 80% 池，切忌刷怪关或首领召怪时拖时间。'],
              ['精英宝箱四类权重', '金币 ' + economy.eliteChest.gold + '%，属性书 ' + economy.eliteChest.tome + '%，金币加强化 ' + economy.eliteChest.goldAndAffix + '%，金币加生命 ' + economy.eliteChest.goldAndLife + '%', '高难精英关自带生命与属性书，前两幕不必盲目提前囤命。'],
              ['最后进店节点', '第 3、8、13 关后', '第 14、15 关后不再开常规商店，第 13 关后台必须花完余钱备战终局。'],
            ],
          },
        ],
      },
      {
        id: 'lto-eldritch',
        groupKey: 'econ-eldritch',
        shortTitle: '限时特惠与邪异红黑榜',
        tag: { text: '隐藏机制', tone: 'mech' },
        icon: item('el-1').icon,
        title: '八折限时特惠占比与 11 种邪异代价取舍',
        summary: '难度 3 起配件与纪念品附带邪异词条。配件自带强化加价仅为独立卷轴一半，配合特惠与免费事件即可在 38,000 金内成型。',
        keywords: '限时特惠 邪异代价 难度3 净化工具 升级工具 远古 附魔卷轴 复印哥 老滑头 波戈 超绝蛙 破烂王',
        callout: {
          label: '词条双轨差价与邪异避坑',
          verdict: '配件强化加价 250、500、800、1,200 金（独立卷轴半价）；特惠升级工具 1,200 金是升 5 档远古的唯一途径',
          tone: 'damage',
          note: '特惠五类权重：装备 63、魔晶 15、纪念品 13、升级工具 5、净化工具 5。恶性邪异直接丢地 0 金洗净，工具位留给升级工具。',
        },
        blocks: [
          {
            title: '强化双轨售价、镶孔工具与免费来源',
            source: 'Build ' + HM_VERIFIED_BUILD + ' 实价',
            wide: true,
            columns: ['渠道或工具', '原价（1–4 档或单价）', '满 −5% 降价', '策略'],
            rows: [
              ['配件或成装附带强化', '+250、+500、+800、+1,200 金', '+238、+475、+760、+1,140 金', '单价为卷轴半价且可叠装备折扣；同阶段卖出全额退，跨关 75% 回收。'],
              ['独立附魔卷轴', '500、1,000、1,600、2,400 金', '475、950、1,520、2,280 金', '2 倍系数且无装备折扣，只买配件池不出的通用词条（基础属性、主动、强化增幅、额外充能）。'],
              ['强化升级工具', '1,500 金（特惠 1,200 金）', '救波戈 0 金', '唯一将 4 档传说升至 5 档远古（封顶）的工具；点特惠 +1 栏整局期望约 1.1 次。'],
              ['提取工具与破烂王', '提取 500 金，破烂王 0 金', '第 9–13 关必出', '后期破烂王免费拆解过渡件回收全词条；见复印哥前花 500 金清空杂孔保底复制远古。'],
              ['固定免费孔位（5–6 孔）', '0 金', '0 金', '开局 1 枚稀有或传说、第 4/9 关炸毛怪 2 枚纪念品词条、第 12–13 关超绝蛙必送增幅或充能、精英宝箱随机词条。'],
              ['4 选 2：复印哥、老滑头、老铁', '0 金', '0 金', '复印哥（第 7–13 关）定向复制 5 档远古；老滑头（第 5–10 关寄存 2 关）0 金填满大件；老铁同品洗单桶。'],
            ],
          },
          {
            title: '限时特惠槽位权重占比',
            source: '27 件八折装备含玲珑心、强袭、烟斗、赤红甲',
            compact: true,
            columns: ['类别', '权重', '占比', '建议'],
            rows: lto.weights.map(w => [
              w.label,
              String(w.weight),
              (w.weight / ltoTotalWeight * 100).toFixed(1) + '%',
              w.label === '限定池装备' ? '约 ' + (ltoGearWeight / ltoTotalWeight * 100).toFixed(1) + '% 出八折装备，可跨池买玲珑心（4,080 金）、强袭、烟斗、赤红甲。'
                : w.label.includes('魔晶') ? '实付 1,120 金，省 280 金。'
                : w.label.includes('纪念品') ? '扩充纪念品选择，核心未齐时补位。'
                : w.label.includes('升级') ? '约 5% 概率，1,200 金必买用于升 5 档远古。'
                : '约 5% 概率，仅净化无法丢地重买的邪异纪念品或大件。',
            ]),
          },
          {
            title: '11 种邪异代价档位惩罚',
            source: '难度 3 起生效',
            wide: true,
            columns: ['邪异代价', '影响属性', '基础值', '高难递增 1', '高难递增 2'],
            rows: eldritchRows,
            footnote: '承伤加深、扣生命上限、减移速或禁回复坚决丢地洗掉；法核扣少许攻速或物理核扣魔耗可接受。邪异放背包会关正面属性，负面仍 100% 生效。',
          },
        ],
      },

      // ==================== 第 4 章：质变奇点与永续套路 ====================
      {
        id: 'zero-cd-ceil',
        groupKey: 'breakpoints-tech',
        shortTitle: '远古词条、零冷却与向上取整',
        tag: { text: '黑科技', tone: 'tech' },
        icon: gear('octarine_core').icon,
        title: '5 档远古成长律、四孔零冷却玲珑心与禁用词条说明',
        summary: '相邻增幅（相邻强化威力）已禁用掉落无法获取。改用 5 档远古基础属性配复印哥与超绝蛙强化增幅，仅需 1 颗自然传说即可达成 0.00 秒全局零冷却。',
        keywords: '远古 5档 升级工具 复印哥 强化增幅 相邻增幅 禁用掉落 玲珑心 零冷却 0秒 冷却缩减 向上取整 额外等级 额外充能 法术棱镜',
        callout: {
          label: '零冷却最省钱配方（仅耗 1 颗自然传说）',
          verdict: '双 5 档远古基础属性（125% + 125%）加 3 档稀有基础（75%）配超绝蛙 3 档强化增幅（+25%）共 406.25%，达 0.00 秒全局零冷却',
          tone: 'time',
          note: '相邻增幅（相邻强化威力）在客户端已设为禁用掉落，卷轴与事件均不出；实战唯一同件增幅为强化增幅。本配方含特惠玲珑心与工具实付 9,580 金。',
        },
        blocks: [
          {
            title: '5 档远古外推律与禁用词条清单',
            source: '封顶 5 档，Build ' + HM_VERIFIED_BUILD + ' 核实',
            wide: true,
            columns: ['词条类型', '1–4 档', '5 档远古', '增幅与获取'],
            rows: [
              ['物品基础属性', '25%、50%、75%、100%', '125%', '单插玲珑心找复印哥 100% 复制第 2 颗（共 250%）。'],
              ['物品主动技能', '30%、55%、80%、105%', '130%', '镶在达贡、苍洋魔杖或欺诈师斗篷，拉满爆发与护盾。'],
              ['物品额外充能', '0、0、0、+1 次', '+2 次', '按网页和桌面工坊口径，每孔增幅后四舍五入：远古 +2 配 2 档增幅（15%），2.30 仍计 +2 次。'],
              ['强化增幅（全孔威力）', '0%、15%、25%、35%', '+45%', '唯一可用同件增幅：第 12–13 关超绝蛙必送 3 档 +25%，独立卷轴低权重可刷。'],
              ['相邻增幅（相邻强化威力）', '客户端禁用掉落', '无法获取', '客户端已关闭掉落且无事件产出，不可依赖。'],
              ['大招等级、舰队、精灵 +1 词条', '0、0、0、+1', '+2（增幅 +3）', '按 3–4 档跨度外推，整数经增幅向上取整，1 远古配 2 档增幅顶 3 传说。'],
              ['小技能等级、僚机、机枪 +2 词条', '0、0、+1、+2', '+3（增幅 +4）', '单颗远古 +3 级，军团单孔即达勇气之霎 100% 反击。'],
              ['冷却、魔耗、充能恢复', '8%–20% 或 10%–25%', '24% 或 30%（封顶 99%）', '按 3–4 档剩余比例等比递减并向上取整，优先级低于属性被动与核心伤害。'],
            ],
            footnote: '全模式仅 2 条词条禁用掉落：相邻增幅（相邻强化威力）与凯回音重斩攻击次数（共鸣打刀强化正常掉落）。复印哥前花 500 金抠杂孔确保必复制远古。',
          },
          {
            title: '四孔玲珑心 0.00 秒全局零冷却三套可用配方（无相邻增幅）',
            source: '20% 基础冷却满 400% 被动即 0.00 秒瞬发',
            wide: true,
            columns: ['路线', '四孔配置', '总加成', '消耗与造价'],
            rows: [
              ['路线一：双远古配超绝蛙（最省钱）', '双远古基础（125% + 125%）+ 稀有基础（75%）+ 超绝蛙稀有强化增幅（+25%）', '406.25%', '仅 1 自然传说，全包 9,580 金；超绝蛙用在玲珑心。'],
              ['路线二：双远古配双稀有纯属性', '双远古基础（125% + 125%）+ 双稀有基础（75% + 75%，或 1 传说加 1 罕见）', '400%', '仅 1 自然传说，全包 11,100 金，省出超绝蛙给主输出大件。'],
              ['路线三：无复印哥保底', '1 远古（125%）+ 2 自然传说（100% + 100%）+ 1 稀有基础（75% 或超绝蛙增幅）', '400% / 406.25%', '无复印哥仍零冷却；仅 1 远古 1 传说配稀有与超绝蛙则为 375%（总冷却缩减 95.25%）。'],
            ],
          },
          {
            title: '底层词条叠加与全局冷却载体',
            source: 'Build ' + HM_VERIFIED_BUILD + ' 核实',
            columns: ['载体或机制', '基础值与孔位', '叠加要点'],
            rows: [
              [gear('octarine_core'), '20% 冷却，4 孔（5,100 / 特惠 4,080 金）', '全英雄特惠可买；单源达 100% 即全技能与主动装备 0.00 秒瞬发（克莱拉牧杖无冷却缩减）。'],
              [gear('dc_spell_prism'), '20% 冷却，3 孔（5,400 金）', '吃属性被动，单颗远古压至 45% 冷却，与玲珑心、永久升级（5%）独立乘算。'],
              ['同件强化增幅', '放大同件其余孔', '两个工坊保留装备属性与主动强化的百分比小数，额外充能按每孔四舍五入。技能条数的取整单独建模；这些计算不验证服务端取整。'],
              ['数值与冷却叠加差异', '线性与乘算', '伤害、范围、持续、概率大多线性相加无硬顶；冷却、魔耗、充能独立乘算，全局冷却无 80% 封顶。'],
            ],
          },
        ],
      },
      {
        id: 'sustain-traps',
        groupKey: 'breakpoints-tech',
        shortTitle: '永续覆盖、质变表与硬顶避坑',
        tag: { text: '进阶攻略', tone: 'guide' },
        icon: sv('船长舵轮').icon,
        title: '全英雄质变奇点、永续覆盖与服务端硬上限',
        summary: '结合 5 档远古与增幅向上取整，多项质变仅需 1–2 颗远古即可达成；同步列出 Build ' + HM_VERIFIED_BUILD + ' 服务端硬上限。',
        keywords: '远古 昆卡 朗姆酒 戴泽 薄葬 暗影投影 20% 熊战士 怒意 8层 斧王 军团 玛尔斯 风行 裂魂人 沉重骰子 阿格隆 0.3秒 额外充能 纪念品性价比',
        callout: {
          label: 'Build ' + HM_VERIFIED_BUILD + ' 防坑提醒',
          verdict: '戴泽暗影投影本体减伤锁死 20%，堆等级无效；昆卡朗姆酒无限续杯仍生效且断杯必留 1 血',
          tone: 'damage',
          note: '本版变动：熊战士怒意基础上限按 1–4 级为 5、6、7、8 层；昆卡朗姆酒词条调为 3%、5%、7%、9%（远古 11%），无限续杯仍有效。',
        },
        blocks: [
          {
            title: '核心英雄与纪念品质变与永续表（含 5 档远古）',
            source: '按 1 远古加复印哥配额核验',
            wide: true,
            columns: ['英雄或纪念品', '质变门槛', '最省钱达成方案', '底层效果'],
            rows: [
              [hero('昆卡'), '幽灵船朗姆酒无限续杯', '船长舵轮加 1 远古大招等级（+2 级）压冷却至 8.89 秒覆盖 10 秒持续', '不断开船则延后伤害不扣血，断杯结算也必留 1 点生命。'],
              [hero('军团指挥官'), '勇气之霎 100% 必反击', '1 远古等级（+3 级）或传说配 2 档增幅压至 1 次门槛', '受击或普攻必反击，受 0.3 秒基础冷却限制（吃全局冷却缩减）。'],
              [hero('斧王'), '反击螺旋 100% 必转', '稀有等级配 2 档增幅取整 +2 级达 1 次门槛，不占传说远古', '0 次与 1 次效果相同，受 0.3 秒基础冷却限制。'],
              [hero('玛尔斯'), '护身甲盾正面 100% 物理免疫', '1 远古（+3）+ 1 稀有（+1）+ 2 档增幅取整共 +6 级', '仅 1 远古即正面扇形 100% 免疫物理普攻与物理首领技能。'],
              [hero('戴泽'), '薄葬 1 血永续（暗影投影避坑）', '1 远古 + 1 稀有 + 2 档增幅共 +6 级，裸冷却短于 8 秒', '暗影投影本体减伤硬锁 1 级 20%，堆等级不加减伤。'],
              [hero('风行者'), '集中火力减伤翻正', '单远古 +16%，双远古 +32% 变 +7% 净增伤（配稀有增幅 +40%）', '无 0% 截断，但受 700 攻速上限封顶，别堆溢出攻速。'],
              [hero('裂魂人'), '沉重骰子无限连锁重击', '叠重击率与骰子倍率，配位面转移护手新增 25% 触发率', '连锁无上限无冷却，本版新增 50% 重击吸血。'],
              [hero('神谕者'), '虚妄之诺全队永生', '四孔零冷却玲珑心（9,580 金）无限刷新全队免死', '续杯只刷时长不结算延后伤害。'],
              [hero('熊战士'), '怒意 8 层与神杖解绑', '基础上限 5/6/7/8 层，远古优先给太刀暴伤，配怒意层数与伤害', '本版已修复神杖吞激怒冷却词条，可放心出神杖。'],
              [[item('is-3'), sv('阿格隆的幸运胫骨')], '连发与 0.3 秒硬底', '远古额外充能 +2 次，配 2 档增幅在工坊仍计 +2；胫骨 3–5 档 7%/12%/17%', '幸运胫骨有 0.3 秒硬底；零冷却需走四孔玲珑心。'],
            ],
          },
          {
            title: '238 条纪念品强化单孔性价比分级',
            source: '按单孔相对提升与独立乘区评级',
            wide: true,
            columns: ['梯队', '代表纪念品', '投放策略'],
            rows: [
              ['T0 远古首选', [sv('霜燃颅骨'), sv('尤涅若的太刀'), sv('完人之锤'), sv('沉重骰子'), sv('奥尤社麦芽生啤'), sv('侧翼机枪')], '霜燃（远古 13 + 7.5% 智力）、太刀暴伤（远古每敏 +0.6%）、完人之锤（远古 +20% 纯伤）、骰子连锁、麦芽生啤免控及侧翼机枪、僚机、铁帆弯刀等整数词条。'],
              ['T1 高乘区主力', [sv('阿格隆的幸运胫骨'), sv('咒术兰华'), sv('无底食道'), sv('调谐核心'), sv('短管枪筒'), sv('位面转移护手')], '咒术兰华触发率、无底食道、本版大加强的位面转移护手攻速移速与短管枪筒爆头倍数。'],
              ['T2 稳健补强', [sv('超维视界披风'), sv('命运之轮'), sv('自动火炮'), sv('风暴束衣')], '单孔相对提升约 35%–80%，空位顺手镶嵌，不占远古名额。'],
              ['稀释陷阱', [sv('巢居之瓮'), sv('亡魂护符'), sv('怨血腺体'), sv('强盗之网')], '单孔增益低于 25%（如巢居继承 +4%、亡魂间隔 -10% 仅等效攻频 +11%、孤立魔耗与小范围）。'],
            ],
          },
        ],
      },

      // ==================== 第 5 章：团队配装与孔位红黑榜 ====================
      {
        id: 'socket-econ',
        groupKey: 'equip-roi',
        shortTitle: '38,000 金满强化评估与孔位学',
        tag: { text: '进阶攻略', tone: 'guide' },
        icon: gear('dc_princes_knife').icon,
        title: '38,000 金满强化可行性与孔位经济学',
        summary: '按客户端实价与公开预算口径核算：38,000 金内较可行的高满孔结构为 4 件高孔核心全满孔（20–25 孔），或 1 件满强化质变核配 3 件装。',
        keywords: '38000 满强化 4件装备 6件装备 预算 孔位 亲王短刀 8孔 血棘 7孔 玲珑心 远古 老滑头 复印哥',
        callout: {
          label: '38,000 金经济铁律',
          verdict: '6 大件满孔需 54,000–60,000 金以上会破产；4 件高孔核心满孔实付 34,785–37,470 金闭环',
          tone: 'gold',
          note: '单件质变核（四孔零冷却玲珑心全包 9,580 金）应优先拉满，其余 3 件逐孔补强，战力远胜 6 件空孔大件。',
        },
        blocks: [
          {
            title: '38,000 金四种配装路线账单',
            source: '满 −5% 降价、6 免费孔、不依赖老滑头',
            wide: true,
            columns: ['路线与孔位', '裸装与魔晶', '词条与工具刷新', '总账与可行性'],
            rows: [
              ['路线 A：4 高孔核心满孔（21–25 孔）', '19,800–21,800 金', '14,100–16,600 金', '35,570–37,470 金，可行，稳满双远古加 1–2 传说。'],
              ['路线 B：1 质变核加 3 件装（20 孔）', '18,200–19,545 金', '14,000–17,160 金', '34,785–36,705 金，可行，零冷却接管战斗。'],
              ['路线 C：5 大件满孔（27–29 孔）', '27,000–29,000 金', '常规 17,500–19,500 金', '常规超支 7,000–9,500 金，仅老滑头局可行。'],
              ['路线 D：6 大件满孔（33–34 孔）', '32,500–37,275 金', '至少 21,000–24,500 金', '54,000–60,000 金以上，缺口 1.6–2.3 万金不可行。'],
            ],
            footnote: '把超绝蛙强化增幅与双远古集中插进同一件高孔主核，用 1 枚增幅同时放大最贵词条。',
          },
          {
            title: '38,000 金满强化参考示例（莉娜，' + linaBuild.totalSockets + ' 孔全满，实付 ' + formatNumber(linaBuild.totalGold) + ' 金）',
            source: '按统一预算口径：1 传说升远古、复印哥复制、至多 2 自然传说、4 免费词条、零禁用词条，不依赖神杖池',
            wide: true,
            goChapter: 'relics-ceiling',
            goLabel: '前往极限输出一键导入全部 Top 10 配装',
            columns: ['栏位', '载体', '逐孔强化（共 ' + linaBuild.totalSockets + ' 孔）', '实付账单'],
            rows: [
              ['基建（26 级满树）', [hero('莉娜'), sv('隐燃之魂'), sv('碎裂之矢'), sv('霜燃颅骨'), gear('aghanims_shard')], '3 纪念品取自免费房；统一模型口径预留八折魔晶 1,120 金（不依赖神杖池词条）。', '特惠魔晶 1,120 金。'],
              ['栏位 1：零冷却核（4 孔）', [gear('octarine_core'), item('is-1'), item('is-5')], '双远古基础 125% + 稀有基础 75% + 超绝蛙强化增幅 +25%，共 406.25% 零冷却。', '特惠 4,080 + 2 卷轴 3,800 + 工具 1,700 = 9,580 金。'],
              ['栏位 2：输出仓（6 孔）', [gear('bloodstone'), item('is-1'), item('sa-121'), item('hs-174'), item('sa-45'), item('sa-120')], '稀有基础 + 传说碎裂之矢 + 传说神灭斩 + 3 免费稀有（神灭斩、霜燃、隐燃）。', '折后 3,650 + 1 卷轴 1,520 + 2 传说 2,280 = 7,450 金。'],
              ['栏位 3：破魔抗仓（5 孔）', [gear('devastator'), item('is-1'), item('hs-174')], '稀有加普通基础（+100% 令圣斧减魔抗翻倍至 -30%）+ 2 付费稀有神灭斩 + 1 免费稀有神灭斩。', '折后 4,995 + 2 卷轴 1,995 + 2 稀有 1,520 = 8,510 金。'],
              ['栏位 4：毒素炽魂仓（5 孔）', [gear('hydras_breath'), item('sa-45'), item('sa-44'), item('hs-174'), item('hs-171'), item('hs-172')], '稀有霜燃伤害与持续 + 罕见神灭斩、炽魂上限与攻速。', '5,900 + 2 稀有 3 罕见 2,945 = 8,845 金。'],
              ['总账（含刷新）', formatNumber(linaBuild.totalGold) + ' 金（余 ' + formatNumber(38000 - linaBuild.totalGold) + '）', '净裸装 18,625（装备折扣省 ' + formatNumber(linaBuild.discSave) + '）+ 魔晶 1,120 + 5 卷轴 7,315 + 9 散件词条 6,745 + 工具 1,700 + 刷新 1,200。', '全部词条为本版常规可掉落；可在第 6 章一键导入工坊（导入 4 件装、20 孔与 3 纪念品）。'],
            ],
            footnote: '预算更紧可选祈求者方案（全包 34,785 金，余 3,215 金），同样四孔零冷却且零禁用词条。以上账单为模型预算参考，不代表实战或全局最优。',
          },
          {
            title: '毕业装孔位阶梯（孔位数 = 底层基础散件数）',
            source: 'Build ' + HM_VERIFIED_BUILD + ' 新增 21 项吃强化字段',
            wide: true,
            columns: ['孔位档次', '高孔位装备底盘', '定位与版本红利'],
            rows: [
              ['唯一 8 孔', [gear('dc_princes_knife')], '4,700 金每孔最低，最适合超绝蛙配双远古。本版补齐 40% 减法伤（前两幕首领与精英生效，木偶王与阿哈利姆免疫，仅吃每秒 35 点烧灼）。'],
              ['7 孔顶级', [gear('boots_of_bearing'), gear('treads_of_ermacor'), gear('dc_trickster_cloak'), gear('bloodthorn'), gear('dc_arcanists_armor')], '宽容之靴（4,225 金全英雄特惠）与艾莫克之鞋（5,400 金）最省钱；欺诈师斗篷、血棘与秘术师铠甲攻防顶级。'],
              ['6 孔高性价比', [gear('ristuls_devotion'), gear('bloodstone'), gear('dc_trident'), gear('dc_vermillion_robe')], '瑞斯图尔的奉献（3,800 金）与血精石（4,700 金）光环全吃强化，最省钱双核。'],
              ['4–5 孔主力', [gear('octarine_core'), gear('devastator'), gear('hydras_breath'), gear('watchers_gaze'), gear('guardian_greaves'), gear('mage_slayer')], '玲珑心 4 孔单件零冷却；圣斧、怪蛇之息（本版毒伤吃强化）、守卫之眼与卫士胫甲为核心功能位。'],
              ['1 孔过渡', [gear('ambient_sorcery'), gear('bear_cloak'), gear('preserved_skull')], '光环不吃强化且仅 1 孔，决战期必换高孔底盘。'],
            ],
          },
        ],
      },
      {
        id: 'team-roi-tables',
        groupKey: 'equip-roi',
        shortTitle: '团队生存与输出红黑榜',
        tag: { text: '进阶攻略', tone: 'guide' },
        icon: gear('ristuls_devotion').icon,
        title: '4 人队团队生存与输出装备 S–C 性价比榜',
        summary: '结合售价、孔位、强化兼容性与终局木偶王（65 护甲 / 35% 魔抗）的模型输出排序。',
        keywords: '团队装备 性价比 生存 输出 瑞斯图尔的奉献 亲王短刀 法师克星 秘术师铠甲 血棘 血精石 圣斧 守卫之眼 木偶王 免疫',
        blocks: [
          {
            title: '团队生存装分级（S–C）',
            source: '4 人队有效生命与孔位成本',
            wide: true,
            columns: ['评级', '装备', '售价与孔位', '团队生存点评'],
            rows: [
              ['S 级必出', [gear('ristuls_devotion')], '3,800 金，6 孔', '全队护甲、双吸血与基础攻击光环全吃强化，终局有效，性价比第一。'],
              ['S 级终局防爆', [gear('dc_arcanists_armor'), gear('dc_trickster_cloak'), gear('black_king_bar')], '4,050–8,250 金，2–7 孔', '终局首领免疫法师克星，防法爆靠秘术师铠甲（1,200 码双抗与反伤盾）、欺诈师斗篷（双人 550 全伤盾不受真视影响）与黑皇杖。'],
              ['A 级前两幕防爆', [gear('dc_princes_knife'), gear('mage_slayer')], '4,700 金 8 孔 / 3,100 金 5 孔', '本版亲王短刀补齐 3 秒 40% 减法伤，对第 4/9 关六首领与精英生效且吃强化；但第 14/15 关木偶王与第 16 关阿哈利姆硬编码免疫该 40% 减法伤（仅吃每秒 35 点烧灼）。'],
              ['A 级强推', [gear('guardian_greaves'), gear('pipe'), gear('crimson_guard'), gear('wand_of_the_brine')], '3,725–5,500 金，3–5 孔', '卫士胫甲全队瞬奶驱散；烟斗与赤红甲可升级；苍洋魔杖 3 秒无敌克制穿魔免点名。'],
              ['B 级备选', [gear('dc_vermillion_robe'), gear('dc_force_boots'), gear('dc_boots_of_bearing'), gear('wind_waker')], '4,225–9,425 金，4–7 孔', '朱红长袍扎实偏贵；宽容之靴 7 孔免减速；原力鞋 8 秒驱散；风之杖略逊苍洋魔杖。'],
              ['C 级过渡', [gear('bear_cloak'), gear('vladmir'), gear('solar_crest')], '750–2,575 金，1–5 孔', '熊皮 1 孔不吃强化必换；祭品与炎阳纹章尽早合成高阶装。'],
            ],
          },
          {
            title: '团队输出装分级（S–C）',
            source: '木偶王模型 · 65 护甲 / 35% 魔抗',
            wide: true,
            columns: ['评级', '装备', '售价与孔位', '团队增伤点评'],
            rows: [
              ['S 级法核底座', [gear('devastator'), gear('bloodstone')], '5,975 金 5 孔 / 4,700 金 6 孔', '圣斧减 15% 魔抗吃强化（+100% 变 -30%）；血精石 1,200 码法伤易伤光环吃强化。'],
              ['S 级物理底座', [gear('bloodthorn'), gear('ristuls_devotion')], '6,250 金 7 孔 / 3,800 金 6 孔', '血棘 7 孔高暴击增伤（减法伤同样被终局首领免疫）；瑞斯图尔的奉献 6 孔加基础攻击与双吸血。'],
              ['A 级破甲易伤', [gear('watchers_gaze'), gear('assault'), gear('desolator'), gear('dc_grove_bow'), gear('veil_of_discord')], '1,700–5,975 金，3–4 孔', '木偶王 65 护甲近八成物理减伤，守卫之眼减甲吃强化（4 档 -16 甲）配强袭必出；林野长弓 2,000 金 3 孔 -20% 魔抗与圣斧乘算。'],
              ['B 级功能', [gear('dc_telescope'), gear('ethereal_blade')], '5,675 金 5 孔 / 5,200 金 2 孔', '望远镜全队 +150 攻距施法距；虚灵之刃仅 2 孔且阻断物理普攻，限纯法队。'],
              ['C 级慎占格', [gear('ambient_sorcery'), gear('preserved_skull')], '1,500–3,000 金，1 孔', '大后期 1 孔损失 5–6 词条位，仅辅助携带。'],
            ],
          },
        ],
      },

      // ==================== 第 6 章：纪念品联动与极限输出 ====================
      {
        id: 'relic-tiers-synergy',
        groupKey: 'relics-ceiling',
        shortTitle: '31 英雄纪念品评级与联动',
        tag: { text: '进阶攻略', tone: 'guide' },
        icon: sv('霜燃颅骨').icon,
        title: '全 31 英雄专属纪念品梯队、7 大黄金联动与冲突黑名单',
        summary: '结合 Build ' + HM_VERIFIED_BUILD + ' 的 18 项纪念品数值加强，核对全部 125 件英雄专属纪念品的抓位梯队、7 套独立乘区通用联动，以及会让核心机制失效的 4 对致命冲突。',
        keywords: '纪念品 31英雄 专属 T0 T1 霜燃颅骨 尤涅若的太刀 完人之锤 蛇发女妖宝石 斯莱瑞克之心 艾兹尤格镰刀 炘之烈焰 冲突',
        blocks: [
          {
            title: '7 套通用纪念品跨乘区黄金联动矩阵',
            source: '按图鉴物品池列出共同可用英雄',
            wide: true,
            columns: ['联动体系', '核心通用纪念品', '共同可用英雄', '乘区叠加逻辑'],
            rows: [
              ['无限霜燃核爆流', [sv('霜燃颅骨'), sv('蛇发女妖宝石')], sharedHeroes('霜燃颅骨', '蛇发女妖宝石'), '霜燃零冷却且无层数上限；蛇发女妖力量转智力抬高每层法伤，再吃圣斧与血精石乘区。'],
              ['太刀暴击纯伤流', [sv('尤涅若的太刀'), sv('完人之锤')], sharedHeroes('尤涅若的太刀', '完人之锤'), '太刀按敏捷叠高倍暴击，完人之锤转纯粹伤害绕过 65 护甲，且纯粹伤害仍可触发霜燃颅骨。'],
              ['幻象海太刀流血', [sv('阿兹瑞斯的长矛'), sv('尤涅若的太刀')], sharedHeroes('阿兹瑞斯的长矛', '尤涅若的太刀'), '长矛叠 18–24 幻象配太刀暴击与流血（注意木偶王聚光灯外会秒杀幻象，务必站圈内）。'],
              ['多重施法轰炸流', [sv('阿格隆的幸运胫骨'), sv('基恩信标')], sharedHeroes('阿格隆的幸运胫骨', '基恩信标'), '高频刷新翻倍施法，每 3 次施法空投导弹炮塔，同步叠满大魔导师法杖与青蛙铃铛。'],
              ['高蓝魔法盾永动', [sv('蛇发女妖宝石'), sv('闪电将军之帽')], sharedHeroes('蛇发女妖宝石', '闪电将军之帽'), '技能伤 15% 回蓝撑全伤魔法盾，每次施法后三攻附带 10% 最大魔法值范围伤害。'],
              ['过量治疗反爆流', [sv('全能之神的圆环'), sv('基本法则之线')], sharedHeroes('全能之神的圆环', '基本法则之线'), '治疗与回血 75% 转周围法伤，配基本法则之线全队共享回复二次触发。'],
              ['减益连锁清屏流', [sv('秘湮地狱锁链'), sv('王之钳')], sharedHeroes('秘湮地狱锁链', '王之钳'), '任意减益挂致命连接并触发亡语毒爆，怪海倒一只即可连锁清屏。'],
            ],
          },
          {
            title: '实战致命冲突黑名单（避免同时选取）',
            source: 'Build ' + HM_VERIFIED_BUILD + ' 纪念品配置',
            wide: true,
            columns: ['冲突组合', '失效原因（底层判定）', '避坑方案'],
            rows: [
              [[hero('玛西'), sv('斯莱瑞克之心'), sv('艾兹尤格镰刀')], '镰刀强制要求近战形态；变龙切换远程后镰刀分裂增伤 100% 失效。', '玛西二者只选其一。'],
              [[hero('虚无之灵'), sv('炘之烈焰')], '异化会打断位移；飞向残焰途中开异化直接删除残焰且不爆炸。', '优先以太回响，带炘之烈焰务必落地再开异化。'],
              [[hero('朗戈'), sv('巫师法杖')], '大招弹琴关闭施法广播，无法叠加巫师法杖伤害与范围。', '朗戈走节拍器加无底食道，不选巫师法杖。'],
              [[hero('矮人直升机'), '阿哈利姆魔晶与火箭弹幕词条'], '魔晶弹幕可吃火箭弹幕额外等级加成，但发射间隔固定 0.1 秒，不吃每秒火箭数与作用范围强化。', '魔晶流优先镶嵌火箭弹幕额外等级，不要浪费孔位在射速或范围词条上。'],
            ],
          },
          {
            title: '全 31 英雄 125 件专属纪念品强度分级总表',
            source: '输入英雄名可直接行级筛选，点击纪念品查看完整详情',
            wide: true,
            appendix: true,
            columns: ['英雄', 'T0 质变核心', 'T1 强力主轴', 'T2 稳健补强', 'T3 受限偏弱', '配装点评'],
            rows: exclusiveRosterRows,
          },
        ],
      },
      {
        id: 'budget-ceiling',
        groupKey: 'relics-ceiling',
        shortTitle: '38,000 金预算输出参考榜',
        tag: { text: '进阶攻略', tone: 'guide' },
        icon: sv('僚机徽章').icon,
        title: '38,000 金预算单英雄木桩输出 Top 10 与一键导入工坊',
        summary: '全部 10 套参考方案按统一木桩模型与客户端配置逐孔核验：装备均取自各英雄合法池且每套至多一双鞋，零禁用词条、零空档词条且不依赖未付费神杖池，全包预算不超 38,000 金（模型参考，非实战或全局最优）。',
        keywords: '38000 全包预算 远古 复印哥 零冷却 玲珑心 极限输出 榜单 导入工坊 矮人直升机 莉娜 祈求者 熊战士 琼英碧灵 天穹守望者 狙击手 电炎绝手 巨魔战将 凯 700攻速 30发 怪蛇之息 霜燃颅骨',
        callout: {
          label: '统一木桩模型下的 Top 10 参考结论',
          verdict: rankedBudgetBuilds[0].hero + '以 ' + formatNumber(rankedBudgetBuilds[0].dpsIdeal) + ' 理想每秒伤害居首，' +
            rankedBudgetBuilds[1].hero + '（' + formatNumber(rankedBudgetBuilds[1].dpsIdeal) + '）与' +
            rankedBudgetBuilds[2].hero + '（' + formatNumber(rankedBudgetBuilds[2].dpsIdeal) + '）凭单件零冷却玲珑心位列第二、第三',
          tone: 'damage',
          note: '引擎上限：全局攻速硬封顶 700（仅玛西怒拳与巨魔战将大招可突破，风行者不豁免），矮人直升机弹幕受帧率封顶每秒 30 发；本版怪蛇之息每秒 2.5% 最大生命毒素没有首领上限且吃属性强化。榜单仅对比单体木桩模型，不代表实战环境或全局最优。',
        },
        blocks: [
          {
            title: '38,000 金预算单英雄木桩输出 Top 10（木偶王 65 护甲 / 35% 魔抗）',
            source: '26 级满升级 · 150,000 生命、65 护甲、35% 魔抗的单体木桩',
            lead: '理想列按表中的孔位计算。保守列将玲珑心的复制词条降至 4 档、其他复制词条降至 3 档，至多保留一条自然传说。艾莫克之鞋只给所选属性加 30，另两项各加 12，再计装备强化倍率。',
            wide: true,
            columns: ['排名与英雄', '核心 3 纪念品', '4 件合法装', '全包总账、折扣与孔位', '保守 / 理想每秒伤害与导入'],
            rows: rankedBudgetBuilds.map((b, rankIdx) => {
              const hasErmacor = b.slots.some(([k]) => k === 'item_treads_of_ermacor');
              const ermacorTag = hasErmacor && HERO_ATTRIBUTES[b.chosenStat]
                ? ' · 艾莫克之鞋预设：' + HERO_ATTRIBUTES[b.chosenStat] : '';
              return [
                hero(b.hero),
                b.souvenirs.map(item),
                b.slots.map(([k]) => gear(k)),
                formatNumber(b.totalGold) + ' 金 · ' + b.totalSockets + ' 孔（余 ' + formatNumber(38000 - b.totalGold) + '，装备折扣省 ' + formatNumber(b.discSave) + ' 金' + ermacorTag + '）',
                [
                  '第 ' + (rankIdx + 1) + ' 名 · ' + formatNumber(b.dpsBase) + ' / ' + formatNumber(b.dpsIdeal) + ' 每秒伤害：' + b.note,
                  { importBuild: b.idx, label: '导入工坊' },
                ],
              ];
            }),
            footnote: '预算已扣除表内装备折扣，按强化降价 5%、特惠魔晶 1,120 金、升级工具 1,200 金、提取工具 500 金及刷新 1,200 金计。免费来源假定有超绝蛙的 3 档强化增幅、同件远古复制，以及开局、第 4/9 关和精英宝箱合计至多 4 枚普通至稀有词条。不拿表内装备折扣，有 ' +
              rankedBudgetBuilds.filter(b => b.totalGold + b.discSave > 38000).length +
              ' 套会超出预算。导入只带入英雄、满级树、装备、纪念品与孔位，不表示对局中已获得这些资源。',
          },
        ],
      },

      // ==================== 第 7 章：首领盲区与版本黑科技录 ====================
      {
        id: 'boss-blindspots',
        groupKey: 'boss-bugs',
        shortTitle: '9 大首领盲区与肉山红线',
        tag: { text: '隐藏机制', tone: 'mech' },
        icon: BOSSES[6]?.icon || UI_ICONS.cogs,
        title: '全 9 大首领机制盲区、反隐规则与后台大门 400 码死亡红线',
        summary: '机械首领并没有全图透视：部分首领会因卡树或隐身丢失目标，部分自带外圈安全环，终局首领则需要黑皇杖或幻象排雷。进入后台安全屋时必须远离门框 400 码以上，防止宇宙肉山隔门抓杀。',
        keywords: '首领 盲区 安全环 隐身 真视 宇宙肉山 400码 安全区 喷火陷阱 机械弥赛亚 尖牙怪 造物 艾斯瑞安 流浪复制品 元素模仿机 木偶王 阿哈利姆',
        callout: {
          label: '全模式最高危红线：安全屋门框抓杀',
          verdict: '严禁贴近后台大门 400 码以内停留，宇宙肉山隔门抓摔造成 100,000 点纯粹伤害并强剥后台无敌与多种免死效果',
          tone: 'damage',
          note: '安全区保护按英雄脚底中心点完全进入内缩保护盒判定，不按视觉门框判定。宇宙肉山停在门外 400 码处，其抓摔距离恰好 400 码，出手前会强行剥离后台无敌、薄葬、虚妄之诺、命运敕令与战斗专注，直接吞命秒杀，进门务必往屋内多走几步。',
        },
        blocks: [
          {
            title: '9 大首领盲区、反隐能力与合法规避全表',
            source: 'Build ' + HM_VERIFIED_BUILD + ' 首领资料，含难度 6+ 的阿哈利姆',
            wide: true,
            columns: ['首领与关卡', '反隐与唤醒条件', '索敌与技能范围', '规避要点'],
            rows: [
              ['机械弥赛亚（第 4 关）', '打掉 1 血唤醒；生命汲取吃视野隐身，幽冥爆轰无视隐身', '移速仅 100；1,400 码外免疫汲取与守卫换位', '卡单树视野或隐身拉断汲取；衰老波动每波 10 槽固定留 3 缺口；黑皇杖免疫全技能。'],
              ['尖牙怪 Mk2 ×2（第 4 关）', '双子仇恨联动；全技能无视隐身且穿黑皇杖', '贴身 300 码内不飞扑；顺劈扇形仅 80 度', '本版狂暴阈值下调至 30% 血；贴身绕背躲顺劈，或 500 码外诱飞扑后横移赚取 0.5 秒硬直输出窗，不要开黑皇杖硬吃。'],
              ['麦尔朗恩的造物（第 4 关）', '常驻唤醒；毁灭与仰泳无视隐身，全技能不穿黑皇杖', '1,250 码外免疫水中死寂、仰泳与锚击', '勘误：毁灭是朝每人发射 1 条宽 150 码的直线触手而非圆环，1.7 秒引导结束前横移一步即可无伤。'],
              ['艾斯瑞安构造体（第 9 关）', '移速为 0；迫近凝视与冰锥吃视野隐身；失温寒潮无视无敌与魔免', '600 码内不放冰锥；5 座高台可卡低地视野', '迫近凝视 4 秒结束瞬间开黑皇杖、吹风或分身躲开拉拽；硬吃寒潮后弱驱散解 80% 减速并借其 4 秒硬直反打。'],
              ['流浪复制品（第 9 关）', '无真视；全技能吃视野隐身，但顺劈和环绕盾穿黑皇杖', '500 码内免风暴之拳；250 码内圈为盾牌空洞', '全队隐身或绕内圈 8 棵树卡视野即可使其丢失目标发呆；开神之力量有 1 秒硬直，打爆一面盾即开缺口。'],
              ['元素模仿机（第 9 关）', '变体打击无视隐身幻象；核心三技能不穿黑皇杖（淘汰与猛禽之舞除外）', '海潮与波浪上限 2,000 码，变体打击 2,400 码', '四角高台拉 2,000 码以上躲海潮；力量波浪强制冲刺 1,200 码，侧步让其冲过头，波浪期间无敌不要交爆发。'],
              ['木偶王第一形态（第 14 关）', '自带真视宝石，隐身失效；全技能超远施法无外圈安全位', '驯兽长鞭落点前移 225 码，贴身绕背安全', '纯伤穿魔免的奇迹之轮可用幻象或召唤物撞毁开路；被钩出聚光灯开黑皇杖或吹风免死（圈外灼烧为魔法伤害）。'],
              ['木偶王安可形态（第 15 关，难度 4+）', '继承真视宝石；高难几乎无缝出招，聚光灯附 50% 减疗', '火球轨迹留 3.5 秒火海，奇迹之轮数量与频率翻倍', '黑皇杖留给满地火海或被钩出光圈保命；奇迹之轮用幻象顶掉或位移、吹风穿缝，避免硬扛。'],
              ['阿哈利姆（第 16 关，难度 6+）', '无真视但四大技能穿透隐身、迷雾与幻象直锁真身', '晶体臂最远 2,250 码且每臂空 2 格；光束追速仅 340–420', '纯伤碎片弹幕实际不穿魔免，黑皇杖可同时免疫碎片弹幕、光束与战矛（仅躲水晶普攻与 400 码震地）；水晶普攻锁最远英雄，远离石柱防钉墙。'],
            ],
          },
          {
            title: '现行地图机关周期与危险地形提示',
            source: '全图仅喷火陷阱在现行竞技场启用',
            wide: true,
            columns: ['机关或地形', '真实节奏与判定', '无伤通过方法'],
            rows: [
              ['喷火陷阱（单发标准周期）', '每次喷火造成 35% 最大生命纯粹伤害，穿透召唤物但受黑皇杖与吹风完全免疫；精确周期为 1.5 / 2.0 / 2.5 / 4.0 秒', '贴近喷口等火舌刚过立刻起步；黑皇杖、相位转移与吹风可 100% 免疫喷火伤害。'],
              ['喷火陷阱（三连喷与交替周期）', '三连喷为每 0.5 秒连喷 3 次后接 2.0 秒长空档；交替型为三连喷与单喷轮换、间隔均 2.0 秒', '不要听完第一喷就抢跑，等连续三喷结束后拥有整整 2.0 秒安全通过窗。'],
              ['狭窄桥梁与走廊图（坚守关与触手峡谷）', '双窄桥与线性通道横向躲避空间极窄，极易被击退怪卡死退路', '提前留推推棒、原力鞋或跳刀跨地形，优先清理一侧桥头打开回旋空间。'],
            ],
          },
        ],
      },
      {
        id: 'version-bug-log',
        groupKey: 'boss-bugs',
        shortTitle: 'Build ' + HM_VERIFIED_BUILD + ' 特性与已修录',
        tag: { text: '版本记录', tone: 'fixed' },
        icon: gear('dc_penta_edged_sword').icon,
        title: 'Build ' + HM_VERIFIED_BUILD + ' 装备穿戴特性、社区传闻与已修复 Bug 对照录',
        summary: '游戏热更频繁，旧攻略里流传的许多漏洞已在当前最新客户端修复。下面两张表严格区分当前生效的机制避坑与已修复的历史漏洞。',
        keywords: 'Bug 祈求者 魔鬼意志 亲王短刀 熊战士 激怒 额外充能 五锋长剑 回音战刃 鱼叉 邪异背包 巨人之戒 凯 魔晶 贝格至友',
        callout: {
          label: 'Build ' + HM_VERIFIED_BUILD + ' 最新热更状态',
          verdict: '祈求者元素球刷白字、魔鬼意志卖钱、凯魔晶罚站、贝格至友秒拆魔盒均已修复；木偶王与阿哈利姆免疫法师克星与亲王短刀减法伤',
          tone: 'time',
          note: '与此同时，商店丢地 0 金洗白板邪异、四孔玲珑心 0.00 秒冷却、额外充能配五锋长剑或回音战刃 0.1 秒清冷却，以及邪异装备塞背包照扣惩罚，在 Build ' + HM_VERIFIED_BUILD + ' 依然全部生效。',
        },
        blocks: [
          {
            title: 'Build ' + HM_VERIFIED_BUILD + ' 当前依然生效的机制与高危避坑',
            source: '本版配置与交互',
            wide: true,
            columns: ['机制与特性', '当前状态', '实战操作与避坑指南'],
            rows: [
              [[gear('dc_penta_edged_sword'), gear('echo_sabre'), gear('harpoon')], '生效中', '额外充能次数仅在主动施法扣层数，却每 0.1 秒清空装备主冷却，镶在五锋长剑、回音战刃、圣斧、绝刃、碎颅锤、林肯上可近乎无冷却连发；合成鱼叉后连击改走独立冷却即失效。'],
              ['额外充能装备放背包 100% 全速充能', '生效中', '带额外充能次数的装备拖入背包或丢地时按 100% 全速充能，切回主栏 0.1 秒内清冷却；分身（暴风双雄与暗影投影）出场自带满层充能。'],
              ['邪异装备拖进背包：正面关闭、负面 100% 照扣', '高危避坑', '把邪异装备塞进背包只会关闭正面属性，不会关闭邪异惩罚；不想吃惩罚必须丢地、放回储藏处或用丢地法洗掉。'],
              ['战斗中拔插或调换强化孔位清空被动层数', '高危避坑', '主栏动孔会重建装备被动，导致永世法衣法抗、血精石、复仇之斧狂暴、秘术师铠甲等运行期层数清零，务必脱战调孔。'],
              [[hero('贝格至友'), '大招额外等级卸下后吞噬等级保留'], '生效中', '卸下大招额外等级词条后，子技能吞噬已升上去的等级不会随大招降级回退。'],
              ['28 件大招上限 +1 纪念品替换不降已学大招', '生效中', '替换提供终极技能上限 +1 的纪念品后，已经点出的额外 1 级大招保留至局末。'],
              [[gear('dc_giants_ring'), '模型 +70% 放大'], '纯视觉效果', '巨人之戒体型放大纯属外观效果，不增大真实碰撞体积或受击框，且自带无视地形移动。'],
            ],
          },
          {
            title: 'Build ' + HM_VERIFIED_BUILD + ' 已由官方修复的历史 Bug 与首领硬免疫',
            source: '本版修正与首领免疫',
            wide: true,
            columns: ['历史套路或 Bug', 'Build ' + HM_VERIFIED_BUILD + ' 的状态', '对应修正或免疫条件'],
            rows: [
              [[gear('dc_princes_knife'), gear('mage_slayer'), gear('bloodthorn')], '终局首领硬免疫', '本版亲王短刀已补齐 3 秒 40% 降低技能伤害，三件装备对第 4/9 关六大首领与全部精英正常生效；但模式全局减益过滤器对第 14/15 关木偶王与第 16 关阿哈利姆硬编码免疫该 40% 减法伤（仅亲王短刀每秒 35 点烧灼生效）。'],
              [[hero('祈求者'), '冰、雷、火额外等级穿脱与动孔刷永久白字'], '已彻底修复', '本版已补齐三元素球降级回调：卸下或动孔降级时按级差全额退还永久三围并刷新三颗悬浮法球面板。'],
              [[gear('dc_devils_will'), '升级后按充能倍率卖出 31,875 金'], '已彻底修复', '本版已关闭魔鬼意志的充能售价倍率结算，击杀队长升级后再出售仅按常规固定价回收。'],
              [[hero('熊战士'), '出阿哈利姆神杖吞掉激怒冷却缩减词条'], '已彻底修复', '神杖对激怒冷却已改为百分比减算，现与激怒冷却缩减强化完全兼容叠加。'],
              [[hero('凯'), '影武长刀魔晶锁死木偶王移速与转身'], '已由首领免控拦截', '影武长刀魔晶减益已列入模式首领免控黑名单，命中携带绝对免控的首领（含木偶王）会触发抗性特效并直接免疫，无法再原地罚站。'],
              [[hero('贝格至友'), '癫狂一击秒拆木偶王 100 血魔盒'], '已硬编码拦截', '模式全局减益过滤器已禁止贝格至友癫狂被动挂在木偶王复活魔盒、阿哈利姆水晶与救援牢笼上，无法再一击秒拆魔盒。'],
              ['商店丢地补刷的白板配件有机会随机打折', '证伪（无折扣）', '补刷分支固定 0% 折扣；丢地洗邪异的收益在于同阶段 0 金洗净与免刷新费连买通用件。'],
            ],
          },
        ],
      },
    ];
  }

  const hmState = { cat: 'prob-truth', q: '', section: '' };
  function loadHiddenMechanicsCatalog() {
    if (!hmVerified) return [];
    try { return makeHiddenMechanicsCatalog(); }
    catch (e) {
      if (e instanceof MissingMechanicsData) return [];
      throw e;
    }
  }
  const HIDDEN_MECHANICS_CATALOG = loadHiddenMechanicsCatalog();

  function hmTokens(tokens) {
    return tokens.map(t => t.replace(/福图[娜哪]/g, '福尔图娜')
      .replace(/^第?(\d+(?:\.\d+)?)(关|档|秒|金)$/, (_, value, unit) =>
        formatNumber(value) + ' ' + unit));
  }

  function getHiddenMechanicsNavBadge() {
    return HIDDEN_MECHANICS_CATALOG.length ? HIDDEN_MECHANICS_GROUPS.length + ' 章' : '待核验';
  }

  function setHiddenMechanicsCategory(cat, query = '') {
    const q = query || '';
    const raw = typeof cat === 'string' ? cat.trim() : '';
    const isCurrentGroup = raw === 'all' || HIDDEN_MECHANICS_GROUPS.some(g => g.groupKey === raw);
    const isCurrentSection = !isCurrentGroup && HIDDEN_MECHANICS_CATALOG.some(s => s.id === raw);
    let target = raw;
    if (!isCurrentGroup && !isCurrentSection && Object.hasOwn(HM_LEGACY_TOPICS, raw)) {
      target = q ? 'all' : HM_LEGACY_TOPICS[raw];
    }
    const group = HIDDEN_MECHANICS_GROUPS.find(g => g.groupKey === target);
    const section = group ? null : HIDDEN_MECHANICS_CATALOG.find(s => s.id === target);
    hmState.section = section ? section.id : '';
    hmState.cat = group ? group.groupKey
      : section ? section.groupKey
      : (target === 'all' || q ? 'all' : (HIDDEN_MECHANICS_GROUPS[0] ? HIDDEN_MECHANICS_GROUPS[0].groupKey : 'prob-truth'));
    hmState.q = q;
  }

  function openHiddenMechanicsResult(cat, query) {
    setHiddenMechanicsCategory(cat, query);
    state.view = 'hidden-mechanics';
    state.q = '';
    state.item = '';
    state.equip = '';
    writeHash(true);
    renderApp();
    window.scrollTo({ top: 0, behavior: 'auto' });
  }

  function hmCellText(cell) {
    if (Array.isArray(cell)) return cell.map(entry => typeof entry === 'string' ? entry : (entry.label || entry.name || '')).join('、');
    if (cell && cell.candidates) return cell.candidates.map(h => h.name).join('、');
    return typeof cell === 'string' ? cell : (cell ? (cell.label || cell.name || '') : '');
  }

  function hmMatches(section, tokens) {
    if (!tokens.length) return section.blocks;
    const matches = text => tokens.every(t => text.includes(t));
    const chapter = HIDDEN_MECHANICS_GROUPS.find(g => g.groupKey === section.groupKey);
    const heading = [chapter.label, section.shortTitle, section.title, section.summary, section.keywords,
      ...Object.values(section.callout || {})].join(' ').toLowerCase();
    const direct = [];
    const blocks = [];
    for (const block of section.blocks) {
      const title = [block.title, block.lead, block.footnote, block.source,
        ...Object.values(block.callout || {}), ...(block.columns || [])].join(' ').toLowerCase();
      const context = heading + ' ' + title;
      const exact = [];
      const rows = [];
      for (const row of block.rows || []) {
        const text = row.map(hmCellText).join(' ').toLowerCase();
        if (matches(text)) exact.push(row);
        else if (tokens.some(t => text.includes(t)) && matches(context + ' ' + text)) rows.push(row);
      }
      if (matches(title)) direct.push(block);
      else if (exact.length) direct.push({ ...block, rows: exact });
      else if (rows.length) blocks.push({ ...block, rows });
      else if (matches(context) && tokens.some(t => title.includes(t))) blocks.push(block);
    }
    if (direct.length) return direct;
    return blocks.length ? blocks : (matches(heading) ? section.blocks : []);
  }

  function searchHiddenMechanics(tokens) {
    if (!tokens.length) return [];
    tokens = hmTokens(tokens);
    const results = [];
    for (const section of HIDDEN_MECHANICS_CATALOG) {
      const [block] = hmMatches(section, tokens);
      if (!block) continue;
      const hit = block.rows?.find(row => tokens.some(t => row.map(hmCellText).join(' ').toLowerCase().includes(t)));
      results.push({
        sectionId: section.id,
        sectionTitle: HIDDEN_MECHANICS_GROUPS.find(g => g.groupKey === section.groupKey).label + ' · ' + section.shortTitle,
        cardTitle: block.title,
        summary: hit ? hit.map(cell => cell && cell.candidates ? cell.candidates.length + ' 名共同英雄' : hmCellText(cell)).join(' · ') : block.lead || section.summary,
      });
    }
    return results;
  }

  function hmText(text, tokens) {
    const parts = String(text).split(/((?<!Build\s)(?<![A-Za-z0-9])[+−×-]?\d[\d,]*(?:\.\d+)?(?:%?\s*[–～/]\s*[+−-]?\d[\d,]*(?:\.\d+)?)*(?:%|°|\s*(?:万?金币?|折|秒|点(?:纯粹|物理|魔法|技能)?伤害|点生命|点魔法|码|关|阶|档|层|次|发|件|孔|倍|齿轮))?(?![A-Za-z0-9]))/g);
    return parts.map((part, index) => {
      const html = highlightText(part, tokens);
      if (!(index % 2)) return html;
      const tone = /金|齿轮/.test(part) ? 'gold'
        : /伤害/.test(part) || /(?:伤害|灼烧|承伤|减伤)[提高降低为增加： ]*$/.test(parts[index - 1]) ? 'damage'
        : /点生命/.test(part) ? 'health' : /秒|点魔法/.test(part) ? 'time' : 'value';
      return '<strong class="hm-num hm-num--' + tone + '">' + html + '</strong>';
    }).join('');
  }

  function renderHmCell(cell, tokens) {
    if (typeof cell === 'string') return hmText(cell, tokens);
    if (!cell) return '—';
    if (cell.track) return '<button type="button" class="hm-link hm-route-link" data-hm-track="' + esc(cell.track) + '">' +
      renderIconAsset(cell.icon, 'hm-icon', 'hm-icon', 24, 24) + '<span>' + highlightText(cell.name, tokens) + '</span></button>';
    if (cell.importBuild !== undefined) return '<button type="button" class="btn btn--primary btn--compact" data-hm-import-build="' +
      esc(String(cell.importBuild)) + '">' + esc(cell.label || '导入工坊') + '</button>';
    if (cell.candidates) {
      const count = cell.candidates.length;
      if (!count) return '没有共同英雄';
      if (count === 1) return renderHmCell(cell.candidates[0], tokens);
      const open = tokens.some(t => hmCellText(cell).toLowerCase().includes(t));
      return '<details class="hm-pool"' + (open ? ' open' : '') + '><summary>' + count + ' 名英雄</summary>' +
        renderHmCell(cell.candidates, tokens) + '</details>';
    }
    const entries = Array.isArray(cell) ? cell : [cell];
    return '<span class="hm-links">' + entries.map(entry => {
      if (typeof entry === 'string') return '<span>' + hmText(entry, tokens) + '</span>';
      if (entry.importBuild !== undefined) return '<button type="button" class="btn btn--primary btn--compact" data-hm-import-build="' +
        esc(String(entry.importBuild)) + '">' + esc(entry.label || '导入工坊') + '</button>';
      const isHero = heroByName.get(entry.name) === entry;
      const attr = isHero ? 'data-jump-hero' : entry.cat ? 'data-inspect' : 'data-inspect-equip';
      const key = isHero ? entry.name : entry.cat ? entry.id : entry.key;
      const icon = isHero && entries.length === 1 ? renderHeroAvatar(entry.name, 'hm-portrait', 40, 23)
        : !isHero && entry.icon ? renderIconAsset(entry.icon, 'hm-icon', 'hm-icon', 24, 24) : '';
      return '<button type="button" class="hm-link" ' + attr + '="' + esc(key) + '">' + icon +
        '<span>' + highlightText(entry.name, tokens) + '</span></button>';
    }).join('') + '</span>';
  }

  function renderHmCallout(callout, tokens) {
    if (!callout) return '';
    return '<div class="hm-formula">' +
      '<div><span class="hm-formula-label">' + highlightText(callout.label, tokens) + '</span>' +
      '<div class="hm-equation"><strong class="hm-num--' + (callout.tone || 'value') + '">' +
        highlightText(callout.verdict, tokens) + '</strong></div></div>' +
      (callout.note ? '<p>' + hmText(callout.note, tokens) + '</p>' : '') +
    '</div>';
  }

  function renderHiddenMechanicsBlockHtml(block, tokens) {
    if (block.growthTool && !tokens.length) return renderHmGrowthTool();
    const { columns, rows } = block;
    const label = highlightText(block.title, tokens);
    const stack = columns && columns.length >= 3 && !block.compact && (block.wide || columns.some(c => c.length > 6));
    const table = !columns ? '' :
      '<div class="hm-table-wrap"><table aria-label="' + esc(block.title) + '" class="hm-table hm-cols-' + columns.length +
        (stack ? ' hm-stack' : '') + (block.compact ? ' hm-compact' : '') + '">' +
        '<thead><tr>' + columns.map(col => '<th scope="col">' + highlightText(col, tokens) + '</th>').join('') + '</tr></thead>' +
        '<tbody>' + rows.map(row => '<tr>' + row.map((cell, i) => i === 0
          ? '<th scope="row">' + renderHmCell(cell, tokens) + '</th>'
          : '<td data-label="' + esc(columns[i]) + '"><span>' + renderHmCell(cell, tokens) + '</span></td>').join('') + '</tr>').join('') + '</tbody>' +
      '</table></div>';
    if (block.appendix) {
      return '<details class="hm-appendix hm-wide"' + (tokens.length ? ' open' : '') + '><summary>' +
        label + ' · ' + esc(block.source) + '</summary>' + table + '</details>';
    }
    const actions = block.goChapter
      ? '<div class="view-header-tools" style="margin-top:var(--space-sm)">' +
        '<button type="button" class="btn btn--primary btn--compact" data-hm-go="' + esc(block.goChapter) + '">' + esc(block.goLabel || '查看章节') + '</button></div>'
      : '';
    const footer = block.nav ? '<button type="button" class="hm-link" data-nav="' + esc(block.nav) + '">' + esc(block.navLabel) + '</button>' : '';
    return '<article class="hm-card' + (block.wide ? ' hm-wide' : '') + '">' +
      '<div class="hm-card-head"><h3>' + label + '</h3><span class="hm-source">' + highlightText(block.source, tokens) + '</span></div>' +
      renderHmCallout(block.callout, tokens) +
      (block.lead ? '<p>' + hmText(block.lead, tokens) + '</p>' : '') + table +
      (block.footnote ? '<p class="hm-footnote">' + hmText(block.footnote, tokens) + '</p>' : '') + actions + footer +
      '</article>';
  }

  function renderHmGrowthTool() {
    const { track: trackId, hero: name, level, depth: rawDepth } = hmGrowth;
    const track = hmTracks.find(t => t.id === trackId) || hmTracks[0];
    const h = heroByName.get(name) || DATA.heroes[0];
    if (!track || !track.nodes.length || !h) return '';
    const depth = Math.max(1, Math.min(track.nodes.length, Number(rawDepth) || 1));
    hmGrowth.depth = depth;
    const naked = heroPanelValues(h, level, null);
    const prev = hmProjection(h, level, { [track.id]: depth - 1 });
    const panel = hmProjection(h, level, { [track.id]: depth });
    const options = (values, current) => values.map(([v, label]) =>
      '<option value="' + esc(String(v)) + '"' + (v === current ? ' selected' : '') + '>' + esc(label) + '</option>').join('');
    const routeOptions = options(hmTracks.map(t => [t.id, t.name]), track.id);
    const heroOptions = options(DATA.heroes.map(x => [x.name, x.name]), h.name);
    const levelOptions = options(Array.from({ length: MAX_HERO_LEVEL }, (_, i) => [i + 1, i + 1 + ' 级']), level);
    const depthOptions = options(track.nodes.map((n, i) => [i + 1, '第 ' + (i + 1) + ' 阶']), depth);
    const nodes = track.nodes.map((node, i) => {
      const it = itemById.get(node.itemId);
      const desc = it.desc.replace(/。$/, '');
      const label = desc.includes(it.name) || it.name === '属性' ? '' : '<b>' + esc(it.name) + '</b>';
      return '<button type="button" data-hm-depth="' + (i + 1) + '" aria-pressed="' + (i + 1 === depth) + '">' +
        '<span class="hm-rank">' + (i + 1) + '</span>' + renderIconAsset(node.icon, 'hm-icon', 'hm-icon', 24, 24) +
        '<span class="hm-upgrade-desc">' + label + hmText(desc, []) + '</span>' +
        '<span class="hm-pts">' + node.cost + ' 点</span><span class="hm-pts">' + hmSpend(track, i + 1) + ' 点</span></button>';
    }).join('');
    const stats = ['str','agi','int','hp','mp','baseAttack','bonusAttack','attackPoints','interval','range','move','armorExact',
      'physical','magic','evasion','castRange','aoe','spellAmp','cooldown','lifesteal','spellLifesteal'];
    const statRows = stats.map(k => {
      const def = heroSheetRows.get(k);
      const cumulative = sheetCells(def, naked, panel);
      if (!cumulative.tone) return '';
      const delta = sheetCells(def, prev, panel);
      const label = def[1].split(' · ')[0] + (def[2] === '%' ? ' (%)' : k === 'interval' ? ' (秒)' : '');
      return '<tr><th scope="row">' + esc(label) + '</th><td>' + esc(delta.diff) + '</td><td>' + esc(cumulative.diff) + '</td></tr>';
    }).join('');
    const pointTotal = hmSpend(track, depth);
    const header = track.name + ' · 第 ' + depth + ' 阶';
    const costs = INTERMISSION.rewardRules.affixShop;
    const bonus = (type, d) => hmBonus(type, track.nodes.slice(0, d));
    const resources = [
      ['初始复活（次）', d => bonus('starting_life', d) + bonus('max_life_starting_life', d)],
      ['复活上限（次）', d => bonus('max_life_starting_life', d)],
      ['药水效果 (%)', d => bonus('potion_effectiveness', d)],
      ['初始金钱（金）', d => bonus('bonus_starting_gold', d)],
      ['免费刷新（次）', d => bonus('shop_free_reroll', d)],
      ['刷新降价 (%)', d => bonus('shop_reroll_cost', d)],
      ['限时优惠栏位', d => bonus('limited_time_offer_slot', d)],
      ['商品栏位', d => bonus('shop_item_slot', d)],
      ['折扣增量 (%)', d => bonus('shop_discount_amount', d)],
      ['罕见卷轴节省（金）', d => costs.costs[1] * costs.scrollPriceMult * bonus('augment_cost', d) / 100],
      ['每条生命节省（金）', d => costs.lifeMaxPrice * bonus('life_cost', d) / 100],
      ['额外打折几率 (%)', d => bonus('shop_discount_item', d)],
      ['运气（点）', d => bonus('luck_increase', d)],
      ['带强化的配件', d => bonus('augment_frequency', d)],
    ];
    const resourceRows = resources.map(([label, valueAt]) => {
      const total = valueAt(depth);
      const delta = total - valueAt(depth - 1);
      return total ? '<tr><th scope="row">' + label + '</th><td>' + (delta ? '+' + gearNumber(delta) : '—') +
        '</td><td>+' + gearNumber(total) + '</td></tr>' : '';
    }).join('');
    const rows = statRows + resourceRows;
    const note = {
      'track-1': '第一行只加英雄属性与开局随机强化品级，不影响后续商店的技能分桶权重。',
      'track-2': '每级生命与魔法按当前等级同步结算，复活次数单独计算。',
      'track-3': h.stats.attackType === '近战' ? '近战英雄获得一半攻击距离加成。' : '远程英雄获得全额攻击距离加成。',
      'track-4': '技能路线的 5% 冷却缩减可与玲珑心、法术棱镜独立叠乘。',
      'track-5': '战斗路线的护甲与直接魔抗均完整计入有效承伤。',
      'track-6': '免费刷新按整局计数，且不会推进单关付费刷新涨价次数。',
      'track-7': '额外生命在难度 4 起固定 800 金封顶，满折扣后仅需 680 金。',
      'track-8': '护身符满级提供 36 点运气并令传奇强化基础率翻倍，真实作用于 6 处商店与掉落系统。',
    }[track.id];
    return '<article id="hm-growth-tool" class="hm-card hm-wide" aria-label="永久升级逐阶收益对照">' +
      '<div class="hm-card-head"><h3>永久升级逐阶收益对照</h3><span class="hm-source">交互试算 · 不改写个人草稿</span></div>' +
      '<div class="hm-growth-controls">' +
        '<label>路线<select id="hm-route">' + routeOptions + '</select></label>' +
        '<label>阶数<select id="hm-depth">' + depthOptions + '</select></label>' +
        '<label>英雄<select id="hm-hero">' + heroOptions + '</select></label>' +
        '<label>等级<select id="hm-level">' + levelOptions + '</select></label>' +
        '<button type="button" class="hm-link" data-cat-nav="blessing">打开永久升级树</button></div>' +
      '<div class="hm-growth-grid">' +
        '<div class="hm-node-list"><div class="hm-node-head"><span>阶</span><span>本阶效果</span><span>消耗</span><span>累计</span></div>' + nodes + '</div>' +
        '<div class="hm-growth-result" aria-live="polite"><div class="hm-card-head"><h4>' + esc(header) +
          '</h4><span class="hm-points">累计 ' + pointTotal + ' 点</span></div>' +
          '<p>' + hmText(hmRouteGains(track, 0, depth), []) + '。</p>' +
          '<div class="hm-table-wrap"><table class="hm-table" aria-label="英雄与资源变化"><thead><tr><th>' +
            (statRows ? esc(name) + ' · ' + level + ' 级' : '资源') +
            '</th><th>较上阶</th><th>较未升级</th></tr></thead><tbody>' + rows + '</tbody></table></div>' +
          '<p class="hm-footnote">' + esc(note) + '</p></div></div></article>';
  }

  function renderHiddenMechanicsBody() {
    const root = document.getElementById('hm-sections-root');
    const tokens = hmTokens(parseQueryTokens(hmState.q));
    const chapterKey = hmState.cat;
    const parts = [];
    const outline = [];
    let total = 0;
    for (const [ci, chapter] of HIDDEN_MECHANICS_GROUPS.entries()) {
      if (chapterKey !== 'all' && chapterKey !== chapter.groupKey) continue;
      const sections = HIDDEN_MECHANICS_CATALOG.filter(s => s.groupKey === chapter.groupKey);
      const content = [];
      for (const [si, section] of sections.entries()) {
        const blocks = hmMatches(section, tokens);
        if (!blocks.length) continue;
        const id = esc(section.id);
        const icon = renderIconAsset(section.icon, 'hm-section-icon', 'hm-section-icon', 36, 36);
        const calloutText = Object.values(section.callout || {}).join(' ').toLowerCase();
        const callout = blocks === section.blocks || tokens.every(t => calloutText.includes(t)) ? section.callout : null;
        const number = (ci + 1) + '.' + (si + 1);
        const tagHtml = section.tag
          ? ' <span class="hm-tag hm-tag--' + esc(section.tag.tone) + '">' + esc(section.tag.text) + '</span>'
          : '';
        if (chapterKey !== 'all') outline.push('<button class="hm-link" type="button" data-hm-jump="' +
          id + '">' + number + ' ' + esc(section.shortTitle) + '</button>');
        content.push(
          '<section class="hm-section" id="hm-sec-' + id + '" aria-labelledby="hm-h-' + id + '">' +
            '<header class="hm-section-head">' + icon + '<div class="hm-heading"><div class="hm-headline">' +
            '<span class="hm-chapter">' + number + ' · ' + esc(chapter.label) + tagHtml + '</span>' +
            '<h2 id="hm-h-' + id + '" tabindex="-1">' + highlightText(section.title, tokens) + '</h2></div>' +
            '<p>' + hmText(section.summary, tokens) + '</p></div></header>' +
            '<div class="hm-body">' + renderHmCallout(callout, tokens) +
            '<div class="hm-blocks">' + blocks.map(b => renderHiddenMechanicsBlockHtml(b, tokens)).join('') + '</div></div>' +
          '</section>'
        );
        total++;
      }
      if (content.length) {
        parts.push('<article class="hm-reading" aria-label="' + esc(chapter.label) + '">' + content.join('') + '</article>');
      }
    }
    const status = document.getElementById('hm-filter-status');
    status.textContent = tokens.length ? '匹配 ' + total + ' 节' : '';
    status.hidden = !tokens.length;
    document.getElementById('hm-filter-clear').hidden = !hmState.q;
    document.getElementById('hm-select').value = chapterKey;
    const nav = document.getElementById('hm-outline');
    nav.innerHTML = outline.join('');
    nav.hidden = !outline.length;
    dom.viewRoot.querySelectorAll('[data-hm-cat]').forEach(btn => {
      btn.setAttribute('aria-pressed', String(btn.dataset.hmCat === chapterKey));
    });
    if (parts.length && !tokens.length && chapterKey !== 'all') {
      const i = HIDDEN_MECHANICS_GROUPS.findIndex(g => g.groupKey === chapterKey);
      const prev = HIDDEN_MECHANICS_GROUPS[i - 1], next = HIDDEN_MECHANICS_GROUPS[i + 1];
      const link = (g, label) => '<button type="button" class="hm-link" data-hm-go="' + g.groupKey + '">' + label + '</button>';
      parts.push('<nav class="hm-pagination" aria-label="相邻章节">' +
        (prev ? link(prev, '← ' + prev.label) : '<span></span>') +
        (next ? link(next, next.label + ' →') : link(HIDDEN_MECHANICS_GROUPS[0], '返回第一章 ↑')) + '</nav>');
    }
    root.innerHTML = parts.join('') || '<div class="empty-state"><h2>没有匹配的机制</h2>' +
      '<p>换个关键词，或清除筛选后阅读全部章节。</p><button type="button" class="btn" id="hm-reset-btn">清除筛选</button></div>';
  }

  function renderHiddenMechanicsView() {
    if (!HIDDEN_MECHANICS_CATALOG.length) {
      const mismatch = String(DATA && DATA.meta && DATA.meta.clientBuildId || '') !== HM_VERIFIED_BUILD;
      dom.viewRoot.innerHTML = '<div class="empty-state"><h2>本版机制资料需要重新核验</h2>' +
        '<p>' + (mismatch
          ? '当前图鉴版本与本页核验的客户端版本不一致。'
          : '当前图鉴缺少完整的升级效果、商店规则或专题引用的英雄、装备和词条，隐藏机制专题暂不启用。') +
        '普通图鉴检索与自组Build仍可正常使用。</p>' +
        '<div class="view-header-tools">' +
          '<button type="button" class="btn" data-nav="mechanics">查看机制与词缀</button>' +
          '<button type="button" class="btn btn--quiet" data-nav="builder">打开自组Build</button>' +
        '</div></div>';
      return;
    }
    const choices = [...HIDDEN_MECHANICS_GROUPS, { groupKey: 'all', label: '全部章节' }];
    const buttons = choices.map(g => '<button type="button" class="seg-btn" data-hm-cat="' +
      g.groupKey + '">' + esc(g.label) + '</button>').join('');
    const options = choices.map(g => '<option value="' + g.groupKey + '">' + esc(g.label) + '</option>').join('');

    dom.viewRoot.innerHTML =
      '<section class="view-header hm-header"><div class="view-header-top">' +
        '<div class="view-title-wrap"><h1>隐藏机制</h1><span class="view-subtitle">客户端配置与配装试算 · Steam Build ' + HM_VERIFIED_BUILD + '</span></div>' +
        '<div class="view-header-tools"><button type="button" class="btn btn--quiet" aria-expanded="false" aria-controls="hm-method" id="hm-method-btn">核验说明</button>' +
          '<button type="button" class="btn btn--quiet" data-nav="mechanics">机制与词缀</button>' +
          '<button type="button" class="btn btn--quiet" data-cat-nav="blessing">永久升级树</button></div>' +
      '</div>' +
      '<dl id="hm-method" hidden>' +
        '<div><dt>版本与依据</dt><dd>数值对应 Steam Build ' + HM_VERIFIED_BUILD + ' 的图鉴和客户端配置。商店实际抽样顺序、卷轴权重是否截断、首次解锁加成何时结束，仍需同版对局记录核对。</dd></div>' +
        '<div><dt>配装榜单</dt><dd>十套配装按同一木桩、折扣及强化来源试算，以理想输出排序。对局掉落、实际花费和输出会随局势变化。</dd></div>' +
        '<div><dt>工具箱联动</dt><dd>GSI 可同步英雄、金币、背包、魔晶和神杖。货架报价、刷新、过关和已镶条数需要手动记录；桌面端用这些输入比较候选权重，不显示真实出货率。</dd></div>' +
      '</dl></section>' +
      '<div class="hm-toolbar">' +
        '<nav class="hm-cat-groups" aria-label="机制章节">' + buttons + '</nav>' +
        '<div class="hm-filter-top">' +
          '<select id="hm-select" aria-label="选择机制章节">' + options + '</select>' +
          '<nav class="hm-outline" id="hm-outline" aria-label="本章目录"></nav>' +
          '<div class="hm-search-wrap"><input id="hm-filter-input" type="search" autocomplete="off" spellcheck="false" ' +
            'aria-label="页内筛选" placeholder="搜黑科技、英雄、装备、首领或已修复条目" value="' + esc(hmState.q) + '">' +
            '<button type="button" id="hm-filter-clear" aria-label="清空页内筛选">清空</button></div>' +
          '<button type="button" id="hm-top" class="btn btn--quiet" aria-label="返回顶部" title="返回顶部">↑</button>' +
          '<span id="hm-filter-status" aria-live="polite"></span>' +
        '</div>' +
      '</div>' +
      '<div class="hm-sections-root" id="hm-sections-root"></div>';

    const method = document.getElementById('hm-method');
    document.getElementById('hm-method-btn').onclick = e => {
      method.hidden = !method.hidden;
      e.currentTarget.setAttribute('aria-expanded', String(!method.hidden));
    };
    const input = document.getElementById('hm-filter-input');
    const root = document.getElementById('hm-sections-root');
    document.getElementById('hm-top').onclick = () => window.scrollTo({ top: 0, behavior: 'instant' });
    let returnTo = hmState.cat === 'all' ? HIDDEN_MECHANICS_GROUPS[0].groupKey : hmState.cat;
    function revealElement(element) {
      const bar = dom.viewRoot.querySelector('.hm-toolbar');
      const inset = parseFloat(getComputedStyle(bar).top) + bar.offsetHeight + 10;
      window.scrollBy({ top: element.getBoundingClientRect().top - inset, behavior: 'instant' });
    }
    function jump(id) {
      const section = document.getElementById('hm-sec-' + id);
      if (!section) return;
      section.querySelector('h2').focus({ preventScroll: true });
      revealElement(section);
    }
    function filter(cat, q) {
      setHiddenMechanicsCategory(cat, q);
      if (input.value !== hmState.q) input.value = hmState.q;
      writeHash(false);
      renderHiddenMechanicsBody();
      window.scrollTo({ top: 0, behavior: 'auto' });
    }
    function switchChapter(cat) {
      returnTo = cat;
      filter(cat, '');
    }
    const search = () => filter(input.value.trim() ? 'all' : returnTo, input.value);
    input.addEventListener('input', e => { if (!e.isComposing) search(); });
    input.addEventListener('compositionend', search);
    input.addEventListener('keydown', e => {
      if (e.key === 'Escape' && !e.isComposing && input.value) {
        e.preventDefault();
        filter(returnTo, '');
      }
    });
    document.getElementById('hm-filter-clear').onclick = () => {
      filter(returnTo, '');
      input.focus();
    };
    document.getElementById('hm-select').onchange = e => switchChapter(e.target.value);
    dom.viewRoot.querySelectorAll('[data-hm-cat]').forEach(btn => {
      btn.onclick = () => switchChapter(btn.dataset.hmCat);
    });
    document.getElementById('hm-outline').onclick = e => {
      const link = e.target.closest('[data-hm-jump]');
      if (!link) return;
      hmState.section = link.dataset.hmJump;
      writeHash(false);
      jump(hmState.section);
    };
    function updateGrowth(focus, reveal = false) {
      const tool = document.getElementById('hm-growth-tool');
      if (!tool) return;
      tool.outerHTML = renderHmGrowthTool();
      root.querySelector(focus)?.focus({ preventScroll: true });
      if (reveal) revealElement(document.getElementById('hm-growth-tool'));
    }
    root.addEventListener('change', e => {
      if (e.target.id === 'hm-route') hmGrowth.track = e.target.value;
      else if (e.target.id === 'hm-depth') hmGrowth.depth = Number(e.target.value);
      else if (e.target.id === 'hm-hero') hmGrowth.hero = e.target.value;
      else if (e.target.id === 'hm-level') hmGrowth.level = Number(e.target.value);
      else return;
      updateGrowth('#' + e.target.id);
    });
    root.addEventListener('click', async e => {
      const go = e.target.closest('[data-hm-go]');
      const track = e.target.closest('[data-hm-track]');
      const depth = e.target.closest('[data-hm-depth]');
      const importBtn = e.target.closest('[data-hm-import-build]');
      if (go) switchChapter(go.dataset.hmGo);
      else if (track) {
        hmGrowth.track = track.dataset.hmTrack;
        if (hmState.q) switchChapter('prob-truth');
        updateGrowth('#hm-route', true);
      } else if (depth) {
        hmGrowth.depth = Number(depth.dataset.hmDepth);
        const stacked = window.matchMedia('(max-width: 68rem)').matches;
        updateGrowth(stacked ? '#hm-depth' : '[data-hm-depth="' + hmGrowth.depth + '"]', stacked);
      } else if (importBtn) {
        const b = HM_BUDGET_BUILDS[Number(importBtn.dataset.hmImportBuild)];
        if (!b) return;
        const hadNonEmptyDraft = hasNonEmptyBuildDraft();
        if (hadNonEmptyDraft) {
          const dialog = document.createElement('dialog');
          dialog.className = 'app-dialog hm-import-dialog';
          dialog.setAttribute('aria-labelledby', 'hm-import-title');
          dialog.setAttribute('aria-describedby', 'hm-import-summary');
          dialog.innerHTML = '<div class="dialog-head"><h2 id="hm-import-title">替换当前草稿？</h2></div>' +
            '<form method="dialog" class="dialog-body"><p id="hm-import-summary"></p><div class="view-header-tools">' +
            '<button class="btn btn--quiet" value="keep" autofocus>保留草稿</button>' +
            '<button class="btn btn--primary" value="replace">替换并导入</button></div></form>';
          dialog.querySelector('p').textContent = '当前是' + buildState.hero + '的 ' + buildState.level +
            ' 级草稿。导入' + b.hero + '后，可在工坊恢复本次导入前的草稿；已保存的方案不会改变。';
          dom.viewRoot.append(dialog);
          const decision = new Promise(resolve => dialog.addEventListener('close', () => resolve(dialog.returnValue), { once: true }));
          dialog.showModal();
          const choice = await decision;
          dialog.remove();
          if (choice !== 'replace' || !root.isConnected) return;
        }
        pendingUndoBuildDraft = hadNonEmptyDraft ? snapshotBuildDraft() : null;
        let appliedErmacorStat = null;
        const mappedSlots = b.slots.map(([itemKey, rawSocks]) => {
          const ms = Math.max(1, getEquipSocketCount(itemKey) || rawSocks.length);
          const sockets = Array.from({ length: ms }, (_, idx) => {
            const pair = rawSocks[idx];
            if (!pair) return null;
            const it = itemById.get(pair[0]);
            const tier = it ? normalizeAffixTier(it, pair[1]) : Math.max(1, Math.min(MAX_AFFIX_TIER, pair[1]));
            return { id: pair[0], tier };
          });
          const chosenStat = normalizeChosenStat(itemKey, b.chosenStat);
          if (chosenStat) appliedErmacorStat = chosenStat;
          return chosenStat ? { itemKey, maxSockets: ms, sockets, chosenStat } : { itemKey, maxSockets: ms, sockets };
        });
        while (mappedSlots.length < MAX_BUILD_SLOTS) mappedSlots.push(null);
        Object.assign(buildState, createDefaultShowcaseBuild(), {
          hero: b.hero,
          level: 26,
          treeMode: 'full',
          buildName: b.hero + ' · ' + formatNumber(b.totalGold) + ' 金预算参考方案',
          activeBuildId: null,
          souvenirs: normalizeBuildSouvenirs(b.souvenirs),
          activeSlot: 0,
          targetSocket: null,
          showTotalsPane: false,
          showLibraryPane: false,
          slots: mappedSlots,
        });
        const statNote = appliedErmacorStat && HERO_ATTRIBUTES[appliedErmacorStat]
          ? '；艾莫克之鞋已预设切换为' + HERO_ATTRIBUTES[appliedErmacorStat] : '';
        buildNotice = '已导入' + b.hero + '的 4 件装备、' + b.totalSockets + ' 孔强化和 3 件纪念品' + statNote + '。';
        saveBuildState();
        state.view = 'builder';
        state.item = '';
        state.equip = '';
        writeHash(true);
        renderApp();
        window.scrollTo({ top: 0, behavior: 'auto' });
      } else if (e.target.id === 'hm-reset-btn') {
        filter(returnTo, '');
        input.focus();
      }
    });
    renderHiddenMechanicsBody();
    if (hmState.section) requestAnimationFrame(() => {
      if (root.isConnected) jump(hmState.section);
    });
  }
