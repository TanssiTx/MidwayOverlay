  'use strict';

  const BATCH_SIZE = 60;
  const MAX_BUILD_SLOTS = 6;
  const MAX_ITEM_SOCKETS = 8;
  const MAX_AFFIX_TIER = 5;
  const MAX_HERO_LEVEL = 30;
  const HERO_ATTRIBUTES = { str: '力量', agi: '敏捷', int: '智力' };
  const PINS_STORAGE_KEY = 'midway_of_madness_pins_v1';
  const TREE_STORAGE_KEY = 'midway_of_madness_tree_v1';
  const BUILD_STORAGE_KEY = 'midway_of_madness_build_v1';
  const SAVED_BUILDS_STORAGE_KEY = 'midway_of_madness_saved_builds_v1';
  const REPORTS_STORAGE_KEY = 'midway_of_madness_reports_v1';
  const SIDEBAR_STORAGE_KEY = 'midway_of_madness_sidebar_v1';
  const OWNED_ANTIQUES_STORAGE_KEY = 'midway_of_madness_antiques_v1';
  const ACH_STORAGE_KEY = 'midway_of_madness_ach_v1';
  const ICU_LUCKY_RAW = '{instance_cost, plural, =1{更多运气。} other{还要更多的运气。}}';
  const ICU_LUCKY_READABLE = '首次选取：更多运气；后续重复选取：还要更多的运气。';
  const PENDING_TAROT_TEXT = '该定义缺少完整效果文本，正常对局可遇性待核实。';
  const PENDING_TAROT_DISPLAY = '效果暂缺';

  const ACH_GROUP_LABELS = {
    challenge: '难度与通关',
    collection: '收集与养成',
    milestone: '对局里程碑',
  };

  const RARITY_TIERS = [
    { tier: 1, key: 'common', label: '普通' },
    { tier: 2, key: 'uncommon', label: '罕见' },
    { tier: 3, key: 'rare', label: '稀有' },
    { tier: 4, key: 'legendary', label: '传说' },
    { tier: 5, key: 'ancient', label: '远古' },
  ];

  const EQUIP_KIND_LABELS = {
    shop: '商店装备',
    antique_pool: '英雄池古董',
    antique_extra: '其他古董',
    component: '合成配件',
  };

  const dom = {
    viewRoot: document.getElementById('view-root'),
    globalSearch: document.getElementById('global-search'),
    searchClear: document.getElementById('search-clear-btn'),
    navViews: document.getElementById('nav-views'),
    navCategories: document.getElementById('nav-categories'),
    navHeroes: document.getElementById('nav-heroes'),
    navEquipCount: document.getElementById('nav-equip-count'),
    navAllCount: document.getElementById('nav-all-count'),
    navDetailsCount: document.getElementById('nav-details-count'),
    navAchCount: document.getElementById('nav-ach-count'),
    navMechCount: document.getElementById('nav-mech-count'),
    navHiddenCount: document.getElementById('nav-hidden-count'),
    navStagesCount: document.getElementById('nav-stages-count'),
    navBossesCount: document.getElementById('nav-bosses-count'),
    navBonusCount: document.getElementById('nav-bonus-count'),
    navIntermissionCount: document.getElementById('nav-intermission-count'),
    heroRailFilter: document.getElementById('hero-rail-filter'),
    workspace: document.getElementById('workspace'),
    sidebar: document.getElementById('sidebar'),
    sidebarBackdrop: document.getElementById('sidebar-backdrop'),
    sidebarToggleBtn: document.getElementById('sidebar-toggle-btn'),
    closeSidebarBtn: document.getElementById('close-sidebar-btn'),
    brandHome: document.getElementById('brand-home'),
    backTopBtn: document.getElementById('back-top-btn'),
    openCmdBtn: document.getElementById('open-cmd-btn'),
    cmdDialog: document.getElementById('cmd-dialog'),
    cmdInput: document.getElementById('cmd-input'),
    cmdResults: document.getElementById('cmd-results'),
    cmdStatus: document.getElementById('cmd-status'),
    cmdCloseBtn: document.getElementById('cmd-close-btn'),
    inspectorDialog: document.getElementById('inspector-dialog'),
    inspectorTitle: document.getElementById('inspector-title'),
    inspectorBody: document.getElementById('inspector-body'),
    inspectorBackBtn: document.getElementById('inspector-back-btn'),
    inspectorCopyBtn: document.getElementById('inspector-copy-btn'),
    inspectorPinBtn: document.getElementById('inspector-pin-btn'),
    inspectorCloseBtn: document.getElementById('inspector-close-btn'),
    openPinsBtn: document.getElementById('open-pins-btn'),
    topbarPinCount: document.getElementById('topbar-pin-count'),
    pinsDialog: document.getElementById('pins-dialog'),
    pinsBody: document.getElementById('pins-body'),
    pinsCopyBtn: document.getElementById('pins-copy-btn'),
    pinsClearBtn: document.getElementById('pins-clear-btn'),
    pinsCloseBtn: document.getElementById('pins-close-btn'),
    hoverPreview: document.getElementById('hover-preview'),
  };

  const ESC_MAP = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
  function esc(str) {
    return String(str == null ? '' : str).replace(/[&<>"']/g, (ch) => ESC_MAP[ch]);
  }

  function escapeRegex(s) {
    return s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  }

  function highlightText(raw, tokens) {
    const safe = esc(raw);
    if (!tokens || !tokens.length || !safe) return safe;
    const literalTokens = tokens.filter((t) => t.length >= 1 && /[a-z0-9\u4e00-\u9fff]/i.test(t));
    if (!literalTokens.length) return safe;
    try {
      const re = new RegExp('(' + literalTokens.map(escapeRegex).join('|') + ')', 'gi');
      return safe.replace(re, '<mark class="hl">$1</mark>');
    } catch {
      return safe;
    }
  }

  function parseQueryTokens(q) {
    // 将“难度4”和“难度 4”作为同一项查询，避免数字误匹配成就编号或内部键。
    return ((q || '').toLowerCase().match(/难度\s*\d+|\S+/g) || [])
      .map((t) => t.replace(/^难度\s*(?=\d)/, '难度 '));
  }

  function formatNumber(n) {
    return Number(n).toLocaleString('zh-CN');
  }

  function isNegativeClause(text) {
    const t = text.trim();
    if (/^-\d+%?\s*商店花费/.test(t)) return false;
    return /^(失去|承受|-|\+\d+%?\s*承受|下一关的敌人增加|下一关失去|你的下一家商店的价格上涨|死亡)/.test(t)
      || (/减少\s*\d+|损失/.test(t) && !/冷却时间减少|商店花费减少|受到的伤害减少/.test(t));
  }

  function isPositiveClause(text) {
    return /^(获得|\+|下一关获得|下一关受到的伤害减少|你的下一家商店拥有|如果下一关|-\d+%?\s*商店花费|冷却时间减少|作用范围增加)/.test(text.trim());
  }

  // Load embedded data
  let DATA;
  try {
    const rawEl = document.getElementById('codex-data');
    if (!rawEl || !rawEl.textContent) throw new Error('内嵌图鉴数据缺失。');
    DATA = JSON.parse(rawEl.textContent);
  } catch (err) {
    dom.viewRoot.innerHTML =
      '<div class="status-banner status-banner--error" role="alert">' +
      '<span>载入图鉴数据失败：' + esc(err && err.message ? err.message : String(err)) + '</span>' +
      '</div>';
    throw err;
  }

  // Asset rendering helpers
  const ASSETS = DATA.assets || {};
  const SVG_SYMS = DATA.svgSyms || {};
  const UI_ICONS = DATA.uiIcons || {};
  (function applyDarkCarnivalArtVariables() {
    const rootStyle = document.documentElement && document.documentElement.style;
    if (!rootStyle) return;
    const artVars = [
      ['--dc-art-backdrop', 'pveBackdrop'],
      ['--dc-art-gears', 'bottomGears'],
      ['--dc-art-fabric', 'fabricTex'],
      ['--dc-art-popup-border', 'popupBorder'],
      ['--dc-art-panel-border', 'panelBorder'],
      ['--dc-art-room-frame', 'roomFrame'],
      ['--dc-art-rope', 'ropeDivider'],
      ['--dc-art-souvenir-bg', 'souvenirBg'],
      ['--dc-art-emblem-cn', 'emblemCn'],
      ['--dc-art-curtain', 'curtain'],
      ['--dc-art-topbar-wood', 'topbarWood'],
      ['--dc-art-wood-panel', 'woodPanelLg'],
      ['--dc-art-inner-border', 'innerBorder'],
      ['--dc-art-nav-emblem', 'navEmblem'],
      ['--dc-art-screw', 'screw'],
      ['--dc-art-blessing-cog', 'blessingCog'],
      ['--dc-art-act-wood', 'actSwitchWood'],
      ['--dc-art-rope-v', 'subtitleRope'],
    ];
    for (const [cssVar, uiKey] of artVars) {
      const assetKey = UI_ICONS[uiKey];
      const uri = assetKey && ASSETS[assetKey];
      if (uri) rootStyle.setProperty(cssVar, 'url("' + uri + '")');
    }
  })();
  const SKILL_ICONS = DATA.skillIcons || {};
  const EQUIPMENT = DATA.equipment || [];
  const HERO_POOLS = DATA.heroPools || {};
  const AFFIX_TEMPLATES = DATA.affixTemplates || {};
  const MECHANICS = DATA.mechanics || {};
  const MAPS = DATA.maps || {};
  const ENEMY_UNITS = DATA.enemyUnits || {};
  const STAGES = DATA.stages || [];
  const STAGE_MECHANICS = DATA.stageMechanics || {};
  const BOSSES = DATA.bosses || [];
  const BONUS_ROUNDS = DATA.bonusRounds || [];
  const INTERMISSION = DATA.intermission || {};
  const REPORT_CATALOG = DATA.reportCatalog || {};

  // 配置和战报从 0 起算，游戏徽章从 1 起算。疯魔沿用同一名称，实际对局的编号继续递增。
  const ENDLESS_ASCENSION = 5;
  const difficultyNames = new Map((MECHANICS.ascensions || []).map((a) => [a.level, a.name]));
  function readAscension(value) {
    if (typeof value === 'string' && /^\d+$/.test(value.trim())) value = Number(value);
    return Number.isSafeInteger(value) && value >= 0 ? value : null;
  }
  function difficultyLabel(level, openEnded = false) {
    level = readAscension(level);
    if (level === null) return '';
    const name = difficultyNames.get(Math.min(level, ENDLESS_ASCENSION));
    return '难度 ' + (level + 1) + (openEnded ? '+' : '') + (name ? '（' + name + '）' : '');
  }

  if (dom.navEquipCount) dom.navEquipCount.textContent = String(EQUIPMENT.length);
  if (dom.navAllCount) dom.navAllCount.textContent = String((DATA.items || []).length);
  if (dom.navAchCount) dom.navAchCount.textContent = String((MECHANICS.achievements || []).length);
  if (dom.navDetailsCount && DATA.meta && DATA.meta.totalDetailRows) {
    dom.navDetailsCount.textContent = String(DATA.meta.totalDetailRows);
  }
  if (dom.navMechCount) dom.navMechCount.textContent = String((MECHANICS.elites || []).length) + ' 词缀';
  if (dom.navStagesCount) dom.navStagesCount.textContent = String(STAGES.filter((s) => !s.archived).length);
  if (dom.navBossesCount) dom.navBossesCount.textContent = String(BOSSES.filter((b) => !b.archived).length);
  if (dom.navBonusCount) dom.navBonusCount.textContent = String(BONUS_ROUNDS.filter((b) => !b.archived).length);
  if (dom.navIntermissionCount) {
    const nCnt = (INTERMISSION.airlockNpcs || []).length + (INTERMISSION.vipNpcs || []).length;
    dom.navIntermissionCount.textContent = String(nCnt);
  }

  const equipNameCounts = new Map();
  EQUIPMENT.forEach((eq) => {
    equipNameCounts.set(eq.name, (equipNameCounts.get(eq.name) || 0) + 1);
  });
  const EQUIP_VARIANT_LABELS = {
    item_dagon: '等级 1',
    item_dagon_2: '等级 2',
    item_dagon_3: '等级 3',
    item_dagon_4: '等级 4',
    item_dagon_5: '等级 5',
    item_necronomicon: '等级 1',
    item_necronomicon_2: '等级 2',
    item_necronomicon_3: '等级 3',
    item_dc_boots_of_bearing: '奇境主动版 · 英雄商店',
    item_boots_of_bearing: '原版 · 限时特惠线',
    item_dc_tranquil_boots: '奇境主动版（合成商店宽容之靴）',
    item_tranquil_boots: '原版被动（合成特惠宽容之靴）',
  };
  function equipmentVariantSubtitle(eq) {
    if (!eq) return '';
    if (EQUIP_VARIANT_LABELS[eq.key]) return EQUIP_VARIANT_LABELS[eq.key];
    if ((equipNameCounts.get(eq.name) || 0) > 1) {
      return (EQUIP_KIND_LABELS[eq.kind] || '') + (eq.cost ? ' · ' + formatNumber(eq.cost) + ' 金' : '');
    }
    return '';
  }
  function equipmentVariantOrder(eq) {
    const m = eq && eq.key ? eq.key.match(/_(\d+)$/) : null;
    if (m) return Number(m[1]);
    if (eq && eq.key && eq.key.startsWith('item_dc_')) return 0;
    return 1;
  }

  // Pre-index search fields and map/unit reverse lookups for Stages, Bosses, Bonus Rounds, and Intermission
  const mapUsages = new Map();
  const unitUsages = new Map();
  function addMapUsage(mapKey, rec) {
    if (!mapKey || !MAPS[mapKey]) return;
    if (!mapUsages.has(mapKey)) mapUsages.set(mapKey, []);
    mapUsages.get(mapKey).push(rec);
  }
  function addUnitUsage(unitKey, rec) {
    if (!unitKey || !ENEMY_UNITS[unitKey]) return;
    if (!unitUsages.has(unitKey)) unitUsages.set(unitKey, []);
    const arr = unitUsages.get(unitKey);
    if (!arr.some((x) => x.kind === rec.kind && x.key === rec.key)) arr.push(rec);
  }

  Object.values(ENEMY_UNITS).forEach((u) => {
    u._hay = [
      u.name,
      u.role,
      u.py || '',
      (u.abilities || []).map(enemySkillSearch).join(' '),
    ].join(' ').toLowerCase();
  });

  STAGES.forEach((s) => {
    const mNames = (s.maps || []).map((m) => {
      addMapUsage(m.key, { kind: 'stage', key: s.key, name: s.name, roundName: s.roundName, act: s.act, archived: s.archived });
      return MAPS[m.key] ? MAPS[m.key].name + ' ' + MAPS[m.key].theme : '';
    });
    const uNames = (s.featuredUnits || []).map((uk) => {
      addUnitUsage(uk, { kind: 'stage', key: s.key, name: s.name, roundName: s.roundName, act: s.act, archived: s.archived });
      return ENEMY_UNITS[uk] ? ENEMY_UNITS[uk]._hay : '';
    });
    s._hay = [s.name, s.roundName, s.faction, s.requiredAscension > 0 ? difficultyLabel(s.requiredAscension) : '',
      s.mechanics || '', s.py || '', mNames.join(' '), uNames.join(' ')].join(' ').toLowerCase();
  });

  BOSSES.forEach((b) => {
    if (b.mapKey) addMapUsage(b.mapKey, { kind: 'boss', key: b.key, name: b.name, roundName: b.roundName, act: b.act, archived: b.archived });
    if (b.unitKey) addUnitUsage(b.unitKey, { kind: 'boss', key: b.key, name: b.name + '（' + b.bossName + '）', roundName: b.roundName, act: b.act, archived: b.archived });
    (b.minions || []).forEach((m) => {
      addUnitUsage(m.unit, { kind: 'boss', key: b.key, name: b.name + '（' + b.bossName + '）', roundName: b.roundName, act: b.act, archived: b.archived });
    });
    const bu = ENEMY_UNITS[b.unitKey];
    const overrides = b.skillPhase ? b.skillPhase.skills : {};
    b._skills = (bu?.abilities || []).map(a => overrides[a.key] ? { ...a, ...overrides[a.key] } : a);
    const mName = MAPS[b.mapKey] ? MAPS[b.mapKey].name : '';
    b._hay = [
      b.name,
      b.bossName,
      b.roundName,
      b.faction,
      b.minAscension > 0 ? difficultyLabel(b.minAscension) : '',
      ...(b.entryRoute?.steps || []).map(s => s.title + ' ' + s.text),
      mName,
      (b.mechanics || []).join(' '),
      (b.morphForms || []).join(' '),
      Object.values(b.morphDamageTypes || {}).join(' '),
      bu ? [bu.name, bu.role, bu.py, ...b._skills.map(enemySkillSearch)].join(' ') : '',
      b.skillPhase ? (b.skillPhase.number === 2 ? '第二形态' : '第一形态') : '',
      b.py || '',
    ].join(' ').toLowerCase();
  });

  BONUS_ROUNDS.forEach((br) => {
    if (br.mapKey) addMapUsage(br.mapKey, { kind: 'bonus', key: br.key, name: br.name, roundName: br.roundName, act: br.act, archived: br.archived });
    const mName = MAPS[br.mapKey] ? MAPS[br.mapKey].name : '';
    br._hay = [
      br.name,
      br.en || '',
      br.roundName,
      br.objective || '',
      mName,
      (br.rules || []).join(' '),
      (br.skills || []).map((sk) => sk.name + ' ' + (sk.desc || '')).join(' '),
      br.py || '',
    ].join(' ').toLowerCase();
  });

  (INTERMISSION.airlockNpcs || []).forEach((n) => {
    n._hay = [n.name, n.role || '', n.categoryLabel || '', n.roundsText || '', n.note || '',
      n.minAscension > 0 ? difficultyLabel(n.minAscension) : '', (n.options || []).map((o) => o.title + ' ' + o.desc).join(' '), n.py || ''].join(' ').toLowerCase();
  });
  (INTERMISSION.vipNpcs || []).forEach((n) => {
    n._hay = [n.name, n.tagline || '', (n.options || []).map((o) => o.title + ' ' + o.desc).join(' '), n.py || ''].join(' ').toLowerCase();
  });

  function renderIconAsset(assetKey, imgClass, svgWrapClass, w, h) {
    if (!assetKey) return '';
    if (SVG_SYMS[assetKey]) {
      const sym = SVG_SYMS[assetKey];
      const svgEl = '<svg aria-hidden="true" width="' + w + '" height="' + h + '"><use href="#' + esc(sym) + '"/></svg>';
      return svgWrapClass ? '<span class="' + svgWrapClass + '">' + svgEl + '</span>' : svgEl;
    }
    const uri = ASSETS[assetKey];
    if (!uri) return '';
    return '<img class="' + imgClass + '" src="' + uri + '" width="' + w + '" height="' + h + '" alt="" decoding="async">';
  }

  function renderHeroAvatar(heroName, cls, w, h) {
    const hObj = heroByName.get(heroName);
    if (!hObj || !hObj.icon) return '';
    const uri = ASSETS[hObj.icon];
    if (!uri) return '';
    return '<img class="' + cls + '" src="' + uri + '" width="' + w + '" height="' + h + '" alt="" decoding="async">';
  }

  function renderSkillGroupIcons(heroName, skillName) {
    const keys = SKILL_ICONS[heroName + '||' + skillName] || [];
    return keys.map((k) => renderIconAsset(k, 'skill-group-icon', '', 28, 28)).join('');
  }

  function renderTierCog(tierNum) {
    const isAncient = tierNum === 5;
    const k = isAncient ? (UI_ICONS.tier5 || UI_ICONS.boostCog || UI_ICONS.tier4) : UI_ICONS['tier' + tierNum];
    if (!k || !ASSETS[k]) return '';
    return '<img class="tier-cog-icon' + (isAncient ? ' tier-cog-icon--ancient' : '') + '" src="' + ASSETS[k] + '" width="14" height="14" alt="" decoding="async">';
  }

  function renderBoostCog() {
    const k = UI_ICONS.boostCog || UI_ICONS.tier4;
    if (!k || !ASSETS[k]) return '';
    return '<img class="boost-cog-inline" src="' + ASSETS[k] + '" width="15" height="15" alt="已强化" decoding="async">';
  }

  function renderGoldSvg() {
    return '<svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path d="M12 7v10M9 10h6M9 14h6"/></svg>';
  }

  function renderEntryMedia(item, large) {
    if (item.icons && item.icons.length) {
      if (large) {
        return '<div class="entry-icon-pair">' + item.icons.map((k) => renderIconAsset(k, 'inspector-icon-lg', 'inspector-icon-lg--svg', 60, 60)).join('') + '</div>';
      }
      if (item.icons.length > 1) {
        return '<div class="entry-icon-pair">' + item.icons.map((k) => renderIconAsset(k, 'entry-icon', 'entry-icon--svg', 34, 34)).join('') + '</div>';
      }
      return renderIconAsset(item.icons[0], 'entry-icon', 'entry-icon--svg', 44, 44);
    }
    const key = item.icon;
    if (!key) return '';
    if (item.cat === 'antique') {
      return large
        ? renderIconAsset(key, 'inspector-icon-lg inspector-icon-lg--antique', 'inspector-icon-lg--svg', 72, 52)
        : renderIconAsset(key, 'entry-icon entry-icon--antique', 'entry-icon--svg', 52, 38);
    }
    if (item.cat === 'tarot') {
      return large
        ? renderIconAsset(key, 'inspector-icon-lg inspector-icon-lg--tarot', 'inspector-icon-lg--svg', 76, 128)
        : renderIconAsset(key, 'entry-icon entry-icon--tarot', 'entry-icon--svg', 44, 74);
    }
    return large
      ? renderIconAsset(key, 'inspector-icon-lg', 'inspector-icon-lg--svg', 60, 60)
      : renderIconAsset(key, 'entry-icon', 'entry-icon--svg', 44, 44);
  }

  function renderMiniItemIcon(item) {
    const key = (item.icons && item.icons[0]) || item.icon;
    if (!key) return '';
    return renderIconAsset(key, 'cmd-mini-icon', 'cmd-mini-svg', 26, 26);
  }

  // Indexed lookup tables
  const catById = new Map();
  DATA.categories.forEach((c) => catById.set(c.id, c));

  const heroByName = new Map();
  DATA.heroes.forEach((h) => heroByName.set(h.name, h));

  const equipByKey = new Map();
  EQUIPMENT.forEach((eq) => equipByKey.set(eq.key, eq));

  const ACHIEVEMENTS = MECHANICS.achievements || [];
  const achByKey = new Map();
  const ACHIEVEMENT_ANTIQUE_KEYS = new Set();
  const DISCOVER_ONE_ANTIQUE_KEYS = new Set();
  ACHIEVEMENTS.forEach((a) => {
    achByKey.set(a.key, a);
    if (a.key === 'discover_all_antiques' && Array.isArray(a.reqItems)) {
      a.reqItems.forEach((k) => ACHIEVEMENT_ANTIQUE_KEYS.add(k));
    }
    if (a.key === 'discover_an_antique' && Array.isArray(a.reqItems)) {
      a.reqItems.forEach((k) => DISCOVER_ONE_ANTIQUE_KEYS.add(k));
    }
  });

  function isAntiqueEquip(eq) {
    return Boolean(eq && (eq.kind === 'antique_pool' || eq.kind === 'antique_extra'));
  }

  const extraAntiqueGroups = {
    recipe: ['有有效配方', '材料和卷轴的来源因英雄和当局商店而异。'],
    disabled: ['已停用', '保留原有属性和效果供查阅，当前版本不能按旧配方合成。'],
    unconfirmed: ['未发现常规获取途径', '当前未查到合成配方或常规商店来源。配置标价不代表能直接购买。'],
  };

  function referencePrice(eq) {
    return eq.antiqueAvailability === 'disabled' || eq.antiqueAvailability === 'unconfirmed';
  }

  function equipmentGold(eq) {
    return eq.cost > 0 ? '<span class="dt-gold">' + (referencePrice(eq) ? '配置标价 ' : '') + renderGoldSvg() + formatNumber(eq.cost) + '</span>' : '';
  }

  function renderExtraGroups(rows, equipmentOf, cardHtml, gridClass) {
    return Object.entries(extraAntiqueGroups).map(([key, [label, hint]]) => {
      const group = rows.filter(row => equipmentOf(row).antiqueAvailability === key);
      if (!group.length) return '';
      return '<section class="ledger-group" data-antique-group="' + key + '"><div class="ledger-group-head"><h2 class="ledger-group-title">' + label +
        '</h2><span class="ledger-group-count">' + group.length + ' 件</span></div><p class="section-meta">' + hint +
        '</p><div class="' + gridClass + '">' + group.map(cardHtml).join('') + '</div></section>';
    }).join('');
  }

  function isEquippableInBuild(eq) {
    return Boolean(eq && (eq.kind !== 'component' || eq.isLto));
  }

  function formatHeroUnlockBadge(h) {
    const u = h && h.unlock;
    if (!u || !u.cogs) return '<span class="tag-static">免齿轮解锁</span>';
    if (u.chapter2) return '<span class="tag-static tag-static--gold">' + u.cogs + ' 齿轮 · 第2幕第2章</span>';
    return '<span class="tag-static">' + u.cogs + ' 齿轮解锁</span>';
  }

  const ALL_ANTIQUE_EQUIPS = EQUIPMENT.filter(isAntiqueEquip);

  function getAntiqueHeroAccess(eq) {
    if (!eq) {
      return { mode: 'no_recipe', direct: [], sub: [], targets: [], cross: [], lto: [], primary: [], own: [], heroes: [] };
    }
    if (eq._heroAccess) return eq._heroAccess;
    const direct = (eq.heroPools || []).slice();
    const sub = (eq.subHeroPools || []).slice();
    const targets = (eq.subTargets || []).map((k) => equipByKey.get(k)).filter(Boolean);
    const cross = (eq.crossPoolHeroes || []).slice();
    const lto = (eq.ltoHeroPools || []).slice();
    const primary = Array.from(new Set(direct.concat(sub))).sort((a, b) => a.localeCompare(b, 'zh-CN'));
    const own = Array.from(new Set(primary.concat(cross))).sort((a, b) => a.localeCompare(b, 'zh-CN'));
    const hasAny = direct.length > 0 || sub.length > 0 || cross.length > 0 || lto.length > 0;
    eq._heroAccess = {
      mode: hasAny ? 'layered' : 'no_recipe',
      direct,
      sub,
      targets,
      cross,
      lto,
      primary,
      own,
      heroes: own,
    };
    return eq._heroAccess;
  }

  function getSouvenirHeroAccess(item) {
    if (!item || item.cat !== 'souvenir_effect') {
      return { main: [], flex: [], all: [] };
    }
    if (item._svAccess) return item._svAccess;
    const main = (item.mainHeroes || (item.hero ? [item.hero] : [])).slice();
    const flex = (item.flexHeroes || []).slice();
    const all = Array.from(new Set(main.concat(flex))).sort((a, b) => a.localeCompare(b, 'zh-CN'));
    item._svAccess = { main, flex, all };
    return item._svAccess;
  }

  function isHeroInSouvenirPool(item, heroName) {
    if (!item || !heroName) return false;
    if (item.hero === heroName) return true;
    const acc = getSouvenirHeroAccess(item);
    return acc.all.includes(heroName);
  }

  function isHeroInSouvenirAffixPool(item, heroName) {
    if (!item || !heroName) return false;
    if (item.refHero === heroName) return true;
    if (item.ref) {
      const parent = itemById.get(item.ref);
      if (parent) return isHeroInSouvenirPool(parent, heroName);
    }
    return false;
  }

  function getEquipAllRecipeCompKeys(eq) {
    if (!eq || !eq.recipe) return [];
    const out = (eq.recipe.components || []).slice();
    if (Array.isArray(eq.recipe.altRoutes)) {
      eq.recipe.altRoutes.forEach((rt) => {
        rt.forEach((ck) => { if (!out.includes(ck)) out.push(ck); });
      });
    }
    return out;
  }

  // Pre-index equipment search haystacks (including available heroes, alt routes & pinyin)
  EQUIPMENT.forEach((eq) => {
    const access = getAntiqueHeroAccess(eq);
    const heroSearch = access.heroes.map((hn) => {
      const ho = heroByName.get(hn);
      return ho ? hn + ' ' + ho.py : hn;
    }).join(' ');
    const recNames = getEquipAllRecipeCompKeys(eq)
      .map((ck) => { const c = equipByKey.get(ck); return c ? c.name : ck; }).join(' ');
    const statLabels = (eq.stats || []).map((s) => s.label + ' ' + s.value).join(' ');
    const abilText = (eq.abilities || []).map((a) => a.heading + ' ' + a.body).join(' ');
    eq._hay = [
      eq.name,
      equipmentVariantSubtitle(eq),
      eq.en || '',
      eq.py || '',
      eq.key,
      EQUIP_KIND_LABELS[eq.kind] || '',
      eq.isLto ? '限时特惠 lto' : '',
      heroSearch,
      recNames,
      statLabels,
      abilText,
    ].join(' ').toLowerCase();
  });

  // Pre-index achievement search haystacks
  ACHIEVEMENTS.forEach((a) => {
    const reqNames = Array.isArray(a.reqItems)
      ? a.reqItems.map((k) => { const e = equipByKey.get(k); return e ? e.name : ''; }).join(' ')
      : '';
    a._hay = [
      '#' + a.id,
      a.key,
      a.desc,
      ACH_GROUP_LABELS[a.group] || '',
      difficultyLabel(a.ascension),
      a.chapter2 ? '第2幕第2章 第二幕第二章' : '',
      reqNames,
    ].join(' ').toLowerCase();
  });

  const leafDecompCache = new Map();
  function decomposeLeafComponents(eqKey, visited = new Set()) {
    if (!visited.size && leafDecompCache.has(eqKey)) return leafDecompCache.get(eqKey);
    const eq = equipByKey.get(eqKey);
    if (!eq || !eq.recipe || referencePrice(eq) || visited.has(eqKey)) return null;
    const expandRoute = (keys, seen) => {
      const leaves = [];
      for (const ck of (keys || [])) {
        if (String(ck).startsWith('item_recipe_')) continue;
        const sub = equipByKey.get(ck);
        if (!sub) continue;
        if (sub.recipe && !referencePrice(sub) && !seen.has(ck) && sub.recipe.components?.length) {
          const ns = new Set(seen); ns.add(ck);
          leaves.push(...expandRoute(sub.recipe.components, ns));
        } else leaves.push({ key: sub.key, name: sub.name, cost: sub.cost || 0, icon: sub.icon || '' });
      }
      return leaves;
    };
    const rootSeen = new Set(visited); rootSeen.add(eqKey);
    const primary = expandRoute(eq.recipe.components || [], rootSeen);
    const altDecomps = (Array.isArray(eq.recipe.altRoutes) ? eq.recipe.altRoutes : []).map(rt => expandRoute(rt, rootSeen)).filter(a => a.length > 0);
    const res = { count: primary.length, leaves: primary, altDecomps };
    if (!visited.size) leafDecompCache.set(eqKey, res);
    return res;
  }
  function getEquipSocketCount(eqKey) {
    if (!eqKey || String(eqKey).startsWith('item_recipe_')) return 0;
    const eq = equipByKey.get(eqKey);
    if (!eq || referencePrice(eq) || !eq.recipe?.components?.length) return 1;
    const d = decomposeLeafComponents(eqKey);
    return Math.max(1, Math.min(MAX_ITEM_SOCKETS, d && d.count > 0 ? d.count : 1));
  }
  const isMultiplicativeReductionLabel = l => /冷却缩减|魔耗降低|充能恢复/.test(String(l || ''));
  function formatAncientCellValue(label, t3Str, t4Str) {
    const s3 = String(t3Str ?? '').trim(), s4 = String(t4Str ?? '').trim();
    const m3 = /^([+-]?)(\d*\.?\d+)(%?)$/.exec(s3), m4 = /^([+-]?)(\d*\.?\d+)(%?)$/.exec(s4);
    if (!m3 || !m4) return '';
    const v3 = (m3[1] === '-' ? -1 : 1) * parseFloat(m3[2]), v4 = (m4[1] === '-' ? -1 : 1) * parseFloat(m4[2]);
    if (!Number.isFinite(v3) || !Number.isFinite(v4)) return '';
    const pre = m4[1] === '+' ? '+' : '', suf = m4[3] || m3[3] || '';
    if (isMultiplicativeReductionLabel(label) && m3[3] === '%' && m4[3] === '%' && v3 > 0 && v4 > v3 && v4 < 100) {
      const r = Math.max(0, Math.min(1, (100 - v4) / (100 - v3)));
      return pre + Math.min(99, Math.ceil(100 - (100 - v4) * r - 1e-6)) + '%';
    }
    let v5 = v4 + (v4 - v3);
    if ((v4 > 0 && v5 < 0) || (v4 < 0 && v5 > 0)) v5 = 0;
    let rd = Math.round(v5 * 100) / 100;
    if (Math.abs(rd) < 1e-9) rd = 0;
    return (rd > 0 ? pre : '') + rd + suf;
  }
  function getAffixRowTierString(row, tier) {
    if (!Array.isArray(row) || row.length < 2) return '';
    if (row.length <= 2) return row[1] || '';
    const t = Math.max(1, Math.min(MAX_AFFIX_TIER, parseInt(tier, 10) || 1));
    return t === 5 ? (row.length >= 5 ? formatAncientCellValue(row[0], row[3], row[4]) : (row[row.length - 1] || '')) : (row[t] || row[4] || row[1] || '');
  }
  function isAffixTierAllowed(item, tier) {
    if (!item || !Number.isInteger(tier) || tier < 1 || tier > MAX_AFFIX_TIER) return false;
    return item.cat === 'eldritch' ? tier === 1 : item.id === 'is-3' ? (tier === 4 || tier === 5) : item.id === 'is-5' ? tier >= 2 : true;
  }
  function normalizeAffixTier(item, tier) {
    const t = Math.max(1, Math.min(MAX_AFFIX_TIER, parseInt(tier, 10) || 4));
    return !item || item.cat === 'eldritch' ? 1 : item.id === 'is-3' ? (t >= 5 ? 5 : 4) : item.id === 'is-5' ? Math.max(2, t) : t;
  }

  const itemById = new Map();
  const itemsByCat = new Map();
  DATA.categories.forEach((c) => itemsByCat.set(c.id, []));

  const affixesBySouvenirId = new Map();
  const souvenirByName = new Map();
  const siblingsByHeroSkill = new Map();
  const souvenirsByHero = new Map();
  const affixesByHero = new Map();
  const detailRows = [];

  // Blessing tree index
  const rawBlessingTracks = Array.isArray(DATA.blessingsTree && DATA.blessingsTree.tracks)
    ? DATA.blessingsTree.tracks
    : [];
  const BLESSING_TREE = {
    ...(DATA.blessingsTree || {}),
    tracks: rawBlessingTracks
      .filter((tr) => tr && typeof tr.id === 'string')
      .map((tr) => ({ ...tr, nodes: Array.isArray(tr.nodes) ? tr.nodes.filter(Boolean) : [] })),
  };
  const blessingNodeByItemId = new Map();
  let TOTAL_TREE_COST = 0;
  BLESSING_TREE.tracks.forEach((tr) => {
    TOTAL_TREE_COST += Number(tr.totalCost) || 0;
    tr.nodes.forEach((n) => {
      if (n && n.itemId) blessingNodeByItemId.set(n.itemId, { ...n, trackId: tr.id, trackName: tr.name });
    });
  });
  const missingTreeNodeCount = Math.max(0, (catById.get('blessing')?.count || 0) - blessingNodeByItemId.size);

  DATA.items.forEach((item) => {
    itemById.set(item.id, item);
    const catList = itemsByCat.get(item.cat);
    if (catList) catList.push(item);
    if (item.cat === 'souvenir_effect') {
      souvenirByName.set(item.name, item);
      if (item.locName) souvenirByName.set(item.locName, item);
    }

    const catObj = catById.get(item.cat);
    const heroObj = item.hero ? heroByName.get(item.hero) : (item.refHero ? heroByName.get(item.refHero) : null);
    const bMeta = blessingNodeByItemId.get(item.id);
    const eqObj = item.equipKey ? equipByKey.get(item.equipKey) : null;
    const eqAccess = eqObj ? getAntiqueHeroAccess(eqObj) : null;
    const eqHeroText = eqAccess && eqAccess.heroes.length
      ? eqAccess.heroes.map((hn) => { const ho = heroByName.get(hn); return ho ? hn + ' ' + ho.py : hn; }).join(' ')
      : '';
    const svAccess = item.cat === 'souvenir_effect' ? getSouvenirHeroAccess(item) : null;
    const svHeroText = svAccess && svAccess.all.length
      ? svAccess.all.map((hn) => { const ho = heroByName.get(hn); return ho ? hn + ' ' + ho.py : hn; }).join(' ')
      : '';
    const recText = eqObj && eqObj.recipe
      ? getEquipAllRecipeCompKeys(eqObj).map((ck) => { const c = equipByKey.get(ck); return c ? c.name : ''; }).join(' ')
      : '';

    const attrText = item.attrs ? item.attrs.map((a) => a.join(' ')).join(' ') : '';
    const displayDesc = item.desc === ICU_LUCKY_RAW ? ICU_LUCKY_READABLE + ' ' + item.desc : (item.desc || '');
    item._hay = [
      item.name,
      item.locName || '',
      item.en || '',
      item.hero || '',
      item.refHero || '',
      heroObj ? heroObj.py : '',
      eqHeroText,
      svHeroText,
      item.target || '',
      displayDesc,
      item.other || '',
      item.src || '',
      attrText,
      recText,
      bMeta ? bMeta.trackName : '',
      catObj ? catObj.name + ' ' + catObj.en : '',
      item.py || '',
    ].join(' ').toLowerCase();

    if (item.cat === 'souvenir_affix' && item.ref) {
      if (!affixesBySouvenirId.has(item.ref)) affixesBySouvenirId.set(item.ref, []);
      affixesBySouvenirId.get(item.ref).push(item);
      if (item.refHero) {
        if (!affixesByHero.has(item.refHero)) affixesByHero.set(item.refHero, []);
        affixesByHero.get(item.refHero).push(item);
      }
    }

    if (item.cat === 'hero_skill' && item.hero && item.target) {
      const k = item.hero + '||' + item.target;
      if (!siblingsByHeroSkill.has(k)) siblingsByHeroSkill.set(k, []);
      siblingsByHeroSkill.get(k).push(item);
    }

    if (item.cat === 'souvenir_effect' && item.hero) {
      if (!souvenirsByHero.has(item.hero)) souvenirsByHero.set(item.hero, []);
      souvenirsByHero.get(item.hero).push(item);
    }

    if (item.attrs && item.attrs.length) {
      item.attrs.forEach((a, idx) => {
        const t1 = a[1] || '';
        const t2 = a[2] || '';
        const t3 = a[3] || '';
        const t4 = a[4] || '';
        const hasFour = a.length >= 5 && Boolean(t4 && t4.trim() !== '');
        const t5 = hasFour ? formatAncientCellValue(a[0], t3, t4) : '';
        const numTop = t5 ? parseFloat(t5) : (hasFour ? parseFloat(t4) : NaN);
        detailRows.push({
          idx: detailRows.length + 1,
          item,
          catId: item.cat,
          catName: catObj ? catObj.name : item.cat,
          hero: item.hero || item.refHero || '',
          target: item.target || '',
          attr: a[0],
          t1,
          t2,
          t3,
          t4,
          t5,
          hasTiers: Boolean(t2 || t3 || t4),
          sortNum: Number.isFinite(numTop) ? numTop : -Infinity,
          _hay: (
            item.name + ' ' + (item.en || '') + ' ' +
            (item.hero || '') + ' ' + (item.refHero || '') + ' ' +
            (heroObj ? heroObj.py : '') + ' ' +
            (item.target || '') + ' ' + a.join(' ') + ' ' +
            (catObj ? catObj.name + ' ' + catObj.en : '') + ' ' + (item.py || '')
          ).toLowerCase(),
          attrIndex: idx,
        });
      });
    }
  });
  if (dom.navDetailsCount) dom.navDetailsCount.textContent = String(detailRows.length);

  // Search the complete roster and pools once, independent of the currently visible chapter.
  DATA.heroes.forEach(h => {
    const p = HERO_POOLS[h.name] || {};
    const equipment = [...(p.shopItems || []), ...(p.antiques || []), ...(p.extraAntiques || []).map(x => x.key)];
    const souvenirs = [...(p.souvenirPool || []), ...(p.flexSouvenirPool || [])].map(id => itemById.get(id));
    h._rosterHay = [h.name, h.py, h.primaryAttr, h.attackType, ...h.skills,
      ...(p.baseAbilities || []).map(a => a.name), ...equipment.map(k => equipByKey.get(k)?.name),
      ...souvenirs.map(s => s?.locName || s?.name)].join(' ').toLowerCase();
  });

  // Saved pins (localStorage)
  let pinnedIds = new Set();
  let lastClearedPins = null;
  function loadPins() {
    try {
      const raw = localStorage.getItem(PINS_STORAGE_KEY);
      if (!raw) return;
      const arr = JSON.parse(raw);
      if (Array.isArray(arr)) pinnedIds = new Set(arr.filter((id) => itemById.has(id)));
    } catch { /* ignore */ }
  }
  function savePins() {
    try { localStorage.setItem(PINS_STORAGE_KEY, JSON.stringify(Array.from(pinnedIds))); } catch { /* ignore */ }
    updatePinCountBadge();
  }
  function updatePinCountBadge() {
    const n = pinnedIds.size;
    dom.topbarPinCount.textContent = String(n);
    dom.topbarPinCount.classList.toggle('has-pins', n > 0);
  }
  loadPins();
  updatePinCountBadge();

  // Antique ownership tracking (localStorage)
  let ownedAntiques = new Set();
  let lastClearedAntiques = null;
  function loadOwnedAntiques() {
    try {
      const raw = localStorage.getItem(OWNED_ANTIQUES_STORAGE_KEY);
      if (!raw) return;
      const arr = JSON.parse(raw);
      if (Array.isArray(arr)) {
        ownedAntiques = new Set(arr.filter((k) => isAntiqueEquip(equipByKey.get(k))));
      }
    } catch { /* ignore */ }
  }
  function saveOwnedAntiques() {
    try {
      localStorage.setItem(OWNED_ANTIQUES_STORAGE_KEY, JSON.stringify(Array.from(ownedAntiques)));
    } catch { /* ignore */ }
  }
  function isAntiqueOwned(eqKey) {
    return Boolean(eqKey && ownedAntiques.has(eqKey));
  }
  function getOwnedAntiqueCounts() {
    let totalOwned = 0;
    let achOwned = 0;
    let oneOwned = 0;
    let poolOwned = 0;
    let poolTotal = 0;
    ALL_ANTIQUE_EQUIPS.forEach((eq) => {
      const owned = ownedAntiques.has(eq.key);
      if (owned) totalOwned += 1;
      if (ACHIEVEMENT_ANTIQUE_KEYS.has(eq.key) && owned) achOwned += 1;
      if (DISCOVER_ONE_ANTIQUE_KEYS.has(eq.key) && owned) oneOwned += 1;
      if (eq.kind === 'antique_pool') {
        poolTotal += 1;
        if (owned) poolOwned += 1;
      }
    });
    return {
      totalOwned,
      totalAll: ALL_ANTIQUE_EQUIPS.length,
      achOwned,
      achTotal: ACHIEVEMENT_ANTIQUE_KEYS.size,
      oneOwned,
      oneTotal: DISCOVER_ONE_ANTIQUE_KEYS.size,
      poolOwned,
      poolTotal,
    };
  }
  loadOwnedAntiques();

  // Achievement completion tracking (localStorage)
  let completedAchievements = new Set();
  let lastClearedAchs = null;
  function loadCompletedAchievements() {
    try {
      const raw = localStorage.getItem(ACH_STORAGE_KEY);
      if (!raw) return;
      const arr = JSON.parse(raw);
      if (Array.isArray(arr)) {
        completedAchievements = new Set(arr.filter((k) => achByKey.has(k)));
      }
    } catch { /* ignore */ }
  }
  function updateAchNavBadge() {
    if (!dom.navAchCount) return;
    const done = completedAchievements.size;
    dom.navAchCount.textContent = done > 0 ? done + '/' + ACHIEVEMENTS.length : String(ACHIEVEMENTS.length);
  }
  function saveCompletedAchievements() {
    try {
      localStorage.setItem(ACH_STORAGE_KEY, JSON.stringify(Array.from(completedAchievements)));
    } catch { /* ignore */ }
    updateAchNavBadge();
  }
  loadCompletedAchievements();
  updateAchNavBadge();

  // Blessing tree unlocked depth per track
  let treeDepth = {};
  const firstBlessingNode = BLESSING_TREE.tracks
    .flatMap((tr) => tr.nodes)
    .find((n) => n && n.itemId);
  let activeBlessingItemId = firstBlessingNode ? firstBlessingNode.itemId : 'bl-1';
  function loadTreeDepth() {
    BLESSING_TREE.tracks.forEach((tr) => { treeDepth[tr.id] = 0; });
    try {
      const raw = localStorage.getItem(TREE_STORAGE_KEY);
      if (!raw) return;
      const obj = JSON.parse(raw);
      if (obj && typeof obj === 'object') {
        BLESSING_TREE.tracks.forEach((tr) => {
          const v = parseInt(obj[tr.id], 10);
          if (v >= 0 && v <= tr.nodes.length) treeDepth[tr.id] = v;
        });
      }
    } catch { /* ignore */ }
  }
  function saveTreeDepth() {
    try { localStorage.setItem(TREE_STORAGE_KEY, JSON.stringify(treeDepth)); } catch { /* ignore */ }
  }
  loadTreeDepth();

  // ==================== BUILD WORKSHOP STATE ====================

  function heroLevel(value) {
    const n = Number(value);
    return Number.isInteger(n) ? Math.max(1, Math.min(MAX_HERO_LEVEL, n)) : 1;
  }

  function createDefaultShowcaseBuild() {
    return {
      hero: heroByName.has('森海飞霞') ? '森海飞霞' : (DATA.heroes[0] ? DATA.heroes[0].name : ''),
      level: 1,
      activeSlot: 0,
      targetSocket: null,
      libMode: 'affix',           // affix | equip | souvenir
      mobilePane: 'tooltip',      // tooltip | sockets | library
      showTotalsPane: false,
      showLibraryPane: false,
      libraryHero: '',
      buildName: '',
      activeBuildId: null,
      pickerTab: 'hero_shop',     // hero_shop | hero_antique | all_shop | all_antique
      pickerQuery: '',
      paletteTab: 'item_socket',  // item_socket | hero_skill | souvenir_affix | event | eldritch
      paletteTier: 4,             // 1..5
      paletteQuery: '',
      souvenirTab: 'hero_main',   // hero_main | hero_flex | all
      souvenirQuery: '',
      onlySelectedSouvenirAffixes: false,
      souvenirs: [],
      treeMode: 'off',            // off | custom | full
      slots: [
        {
          itemKey: equipByKey.has('item_greater_crit') ? 'item_greater_crit' : (EQUIPMENT[0] ? EQUIPMENT[0].key : ''),
          maxSockets: 3,
          sockets: [
            { id: 'is-1', tier: 4 },
            { id: 'is-1', tier: 4 },
            { id: 'is-5', tier: 3 },
          ],
        },
        null,
        null,
        null,
        null,
        null,
      ],
    };
  }

  let buildState = createDefaultShowcaseBuild();
  let buildNotice = '';
  let pendingUndoBuildDraft = null;
  let savedBuilds = [];

  function normalizeChosenStat(itemKey, value) {
    if (itemKey !== 'item_treads_of_ermacor') return null;
    return value === 'str' || value === 'agi' || value === 'int' ? value : null;
  }

  function hasNonEmptyBuildDraft() {
    return buildState.hero !== createDefaultShowcaseBuild().hero || heroLevel(buildState.level) !== 1 ||
      !!(buildState.buildName || buildState.activeBuildId) || buildState.slots.some(Boolean) ||
      (Array.isArray(buildState.souvenirs) && buildState.souvenirs.length > 0) ||
      normalizeTreeMode(buildState.treeMode) !== 'off';
  }

  function snapshotBuildDraft() {
    const slots = cloneBuildSlots(buildState.slots, true);
    while (slots.length < MAX_BUILD_SLOTS) slots.push(null);
    return {
      hero: buildState.hero,
      level: heroLevel(buildState.level),
      activeSlot: buildState.activeSlot,
      buildName: buildState.buildName || '',
      activeBuildId: buildState.activeBuildId || null,
      souvenirs: normalizeBuildSouvenirs(buildState.souvenirs),
      treeMode: normalizeTreeMode(buildState.treeMode),
      slots,
    };
  }

  function restoreBuildDraft(snap) {
    if (!snap) return false;
    const slots = cloneBuildSlots(snap.slots, true);
    while (slots.length < MAX_BUILD_SLOTS) slots.push(null);
    Object.assign(buildState, createDefaultShowcaseBuild(), {
      hero: heroByName.has(snap.hero) ? snap.hero : buildState.hero,
      level: heroLevel(snap.level),
      activeSlot: typeof snap.activeSlot === 'number' && snap.activeSlot >= 0 && snap.activeSlot < MAX_BUILD_SLOTS ? snap.activeSlot : 0,
      buildName: snap.buildName || '',
      activeBuildId: snap.activeBuildId || null,
      souvenirs: normalizeBuildSouvenirs(snap.souvenirs),
      treeMode: normalizeTreeMode(snap.treeMode),
      targetSocket: null,
      showTotalsPane: false,
      showLibraryPane: false,
      slots,
    });
    pendingUndoBuildDraft = null;
    buildNotice = '已恢复导入前的自组Build草稿。';
    saveBuildState();
    return true;
  }

  function loadSavedBuilds() {
    try {
      const raw = localStorage.getItem(SAVED_BUILDS_STORAGE_KEY);
      if (!raw) return;
      const arr = JSON.parse(raw);
      if (!Array.isArray(arr)) return;
      savedBuilds = arr.filter((b) => b && typeof b.id === 'string' && typeof b.name === 'string' && Array.isArray(b.slots));
    } catch { /* ignore */ }
  }
  function persistSavedBuilds() {
    try {
      localStorage.setItem(SAVED_BUILDS_STORAGE_KEY, JSON.stringify(savedBuilds.slice(0, 40)));
    } catch { /* ignore */ }
  }
  function cloneBuildSlots(slots, padToReal) {
    return (slots || []).slice(0, MAX_BUILD_SLOTS).map((sl) => {
      if (!sl || !sl.itemKey || !equipByKey.has(sl.itemKey)) return null;
      const realSockets = getEquipSocketCount(sl.itemKey) || 1;
      const rawMs = Math.max(1, Math.min(MAX_ITEM_SOCKETS, parseInt(sl.maxSockets, 10) || realSockets));
      const ms = padToReal ? Math.max(rawMs, realSockets) : rawMs;
      const socks = [];
      for (let i = 0; i < ms; i++) {
        const s = Array.isArray(sl.sockets) ? sl.sockets[i] : null;
        if (s && s.id && itemById.has(s.id)) {
          const it = itemById.get(s.id);
          socks.push({ id: s.id, tier: normalizeAffixTier(it, s.tier) });
        } else {
          socks.push(null);
        }
      }
      const chosenStat = normalizeChosenStat(sl.itemKey, sl.chosenStat);
      return chosenStat
        ? { itemKey: sl.itemKey, maxSockets: ms, sockets: socks, chosenStat }
        : { itemKey: sl.itemKey, maxSockets: ms, sockets: socks };
    });
  }
  function normalizeBuildSouvenirs(list) {
    if (!Array.isArray(list)) return [];
    const seen = new Set();
    const out = [];
    for (const id of list) {
      if (typeof id !== 'string' || seen.has(id)) continue;
      const it = itemById.get(id);
      if (it && it.cat === 'souvenir_effect') {
        seen.add(id);
        out.push(id);
        if (out.length >= 12) break;
      }
    }
    return out;
  }
  function normalizeTreeMode(mode) {
    return mode === 'custom' || mode === 'full' ? mode : 'off';
  }
  function saveCurrentToLibrary(customName) {
    const rawName = (customName != null ? customName : buildState.buildName || '').trim();
    const firstSlot = buildState.slots.find(Boolean);
    const firstEq = firstSlot ? equipByKey.get(firstSlot.itemKey) : null;
    const name = rawName || (buildState.hero + (firstEq ? ' · ' + firstEq.name : ' Build'));
    const snapshot = {
      id: buildState.activeBuildId && savedBuilds.some((b) => b.id === buildState.activeBuildId)
        ? buildState.activeBuildId
        : ('b-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2, 6)),
      name: name.slice(0, 48),
      hero: buildState.hero,
      level: buildState.level,
      slots: cloneBuildSlots(buildState.slots),
      souvenirs: normalizeBuildSouvenirs(buildState.souvenirs),
      treeMode: normalizeTreeMode(buildState.treeMode),
      updatedAt: Date.now(),
    };
    const idx = savedBuilds.findIndex((b) => b.id === snapshot.id);
    if (idx >= 0) savedBuilds[idx] = snapshot;
    else savedBuilds.unshift(snapshot);
    buildState.activeBuildId = snapshot.id;
    buildState.buildName = snapshot.name;
    persistSavedBuilds();
    saveBuildState();
    buildNotice = '已保存Build：' + snapshot.name + '。';
  }
  loadSavedBuilds();

  function loadBuildState() {
    try {
      const raw = localStorage.getItem(BUILD_STORAGE_KEY);
      if (!raw) return;
      const obj = JSON.parse(raw);
      if (!obj || typeof obj !== 'object') return;
      if (obj.hero && heroByName.has(obj.hero)) buildState.hero = obj.hero;
      buildState.level = heroLevel(obj.level);
      if (Array.isArray(obj.slots) && obj.slots.length === MAX_BUILD_SLOTS) {
        buildState.slots = obj.slots.map((sl) => {
          if (!sl || !sl.itemKey || !equipByKey.has(sl.itemKey)) return null;
          const ms = getEquipSocketCount(sl.itemKey) || 1;
          const socks = [];
          for (let i = 0; i < ms; i++) {
            const s = Array.isArray(sl.sockets) ? sl.sockets[i] : null;
            if (s && s.id && itemById.has(s.id)) {
              socks.push({ id: s.id, tier: normalizeAffixTier(itemById.get(s.id), s.tier) });
            } else {
              socks.push(null);
            }
          }
          const chosenStat = normalizeChosenStat(sl.itemKey, sl.chosenStat);
          return chosenStat
            ? { itemKey: sl.itemKey, maxSockets: ms, sockets: socks, chosenStat }
            : { itemKey: sl.itemKey, maxSockets: ms, sockets: socks };
        });
      }
      if (typeof obj.activeSlot === 'number' && obj.activeSlot >= 0 && obj.activeSlot < MAX_BUILD_SLOTS) {
        buildState.activeSlot = obj.activeSlot;
      }
      buildState.souvenirs = normalizeBuildSouvenirs(obj.souvenirs);
      buildState.treeMode = normalizeTreeMode(obj.treeMode);
    } catch { /* ignore */ }
  }
  function saveBuildState() {
    try {
      localStorage.setItem(BUILD_STORAGE_KEY, JSON.stringify({
        hero: buildState.hero,
        level: buildState.level,
        activeSlot: buildState.activeSlot,
        slots: buildState.slots,
        souvenirs: normalizeBuildSouvenirs(buildState.souvenirs),
        treeMode: normalizeTreeMode(buildState.treeMode),
      }));
    } catch { /* ignore */ }
  }
  loadBuildState();

  function getEquippedCount() {
    return buildState.slots.filter(Boolean).length;
  }

  function equipItemToBuild(eqKey, replaceCurrent) {
    if (!equipByKey.has(eqKey)) return false;
    const realSockets = getEquipSocketCount(eqKey) || 1;
    const makeSlot = () => ({ itemKey: eqKey, maxSockets: realSockets, sockets: Array(realSockets).fill(null) });
    if (replaceCurrent) {
      const existing = buildState.slots[buildState.activeSlot];
      let dropped = 0;
      if (existing) {
        const prevSockets = Array.isArray(existing.sockets) ? existing.sockets : [];
        if (prevSockets.length > realSockets) {
          dropped = prevSockets.slice(realSockets).filter(Boolean).length;
        }
        const nextSockets = Array.from({ length: realSockets }, (_, i) => prevSockets[i] || null);
        existing.itemKey = eqKey;
        existing.maxSockets = realSockets;
        existing.sockets = nextSockets;
        const keptChosen = normalizeChosenStat(eqKey, existing.chosenStat);
        if (keptChosen) existing.chosenStat = keptChosen;
        else delete existing.chosenStat;
      } else {
        buildState.slots[buildState.activeSlot] = makeSlot();
      }
      buildState.showTotalsPane = false;
      buildState.targetSocket = null;
      buildNotice = dropped > 0
        ? '新装备默认 ' + realSockets + ' 孔，超出孔位的 ' + dropped + ' 枚强化已自动卸下。'
        : '';
      saveBuildState();
      return true;
    }
    const emptyIdx = buildState.slots.findIndex((s) => s === null);
    if (emptyIdx === -1) {
      buildNotice = '装备栏已满（6/6），可先移除装备或点击“替换”。';
      return false;
    }
    buildState.slots[emptyIdx] = makeSlot();
    buildState.activeSlot = emptyIdx;
    buildState.targetSocket = 0;
    buildState.libMode = 'affix';
    buildState.showTotalsPane = false;
    buildNotice = '';
    saveBuildState();
    return true;
  }

  function removeBuildSlot(slotIdx) {
    if (slotIdx < 0 || slotIdx >= MAX_BUILD_SLOTS) return;
    buildState.slots[slotIdx] = null;
    if (buildState.activeSlot === slotIdx) {
      const nextFilled = buildState.slots.findIndex(Boolean);
      buildState.activeSlot = nextFilled >= 0 ? nextFilled : slotIdx;
      buildState.targetSocket = null;
    }
    buildNotice = '';
    saveBuildState();
  }

  function socketAffixIntoSlot(slotIdx, socketIdx, affixId, tier) {
    const sl = buildState.slots[slotIdx];
    if (!sl || !itemById.has(affixId)) return false;
    const item = itemById.get(affixId);
    const effTier = normalizeAffixTier(item, tier);

    let targetIdx = socketIdx;
    if (targetIdx == null || targetIdx < 0) {
      if (buildState.targetSocket != null && buildState.targetSocket >= 0 && buildState.targetSocket < sl.sockets.length) {
        targetIdx = buildState.targetSocket;
      } else {
        targetIdx = sl.sockets.findIndex((s) => s === null);
      }
      if (targetIdx === -1) {
        buildNotice = '当前装备的 ' + sl.maxSockets + ' 个默认镶孔已满，请先卸下或替换已有词条。';
        return false;
      }
    }
    sl.sockets[targetIdx] = { id: affixId, tier: effTier };
    const nextEmpty = sl.sockets.findIndex((s) => s === null);
    buildState.targetSocket = nextEmpty >= 0 ? nextEmpty : null;
    buildNotice = '';
    saveBuildState();
    return true;
  }

  function swapOrMoveSocket(slotIdx, fromIdx, toIdx) {
    const sl = buildState.slots[slotIdx];
    if (!sl || fromIdx === toIdx) return;
    if (fromIdx < 0 || fromIdx >= sl.sockets.length || toIdx < 0 || toIdx >= sl.sockets.length) return;
    const tmp = sl.sockets[toIdx];
    sl.sockets[toIdx] = sl.sockets[fromIdx];
    sl.sockets[fromIdx] = tmp;
    saveBuildState();
  }

  // ==================== EXACT DOTA 2 AUGMENT SCALING MATH ====================

  function isSupportAffix(id) {
    return id === 'is-4' || id === 'is-5';
  }

  function getItemAffixBaseValue(id, tier) {
    const tpl = AFFIX_TEMPLATES[id];
    if (!tpl || !Array.isArray(tpl.values)) return 0;
    const t = Math.max(1, Math.min(MAX_AFFIX_TIER, tier || 1));
    if (t <= tpl.values.length) return Number(tpl.values[t - 1] || 0);
    if (t === 5 && tpl.values.length >= 4) {
      const v3 = Number(tpl.values[2] || 0);
      const v4 = Number(tpl.values[3] || 0);
      return v4 + (v4 - v3);
    }
    return Number(tpl.values[tpl.values.length - 1] || 0);
  }

  // 充能按每孔计整次，强化百分比保留两位小数。装备实际乘算仍使用未舍入值。
  function socketDisplayValue(id, value) {
    return id === 'is-3' ? Math.round(value) : value;
  }

  function formatSmartNumber(num, rawOriginal) {
    if (!Number.isFinite(num)) return String(rawOriginal);
    const s = String(rawOriginal).trim();
    const isIntSource = /^-?\d+$/.test(s);
    if (isIntSource) {
      return String(Math.round(num));
    }
    const rounded1 = Math.round(num * 10) / 10;
    if (Math.abs(rounded1 - Math.round(rounded1)) < 1e-6) {
      return String(Math.round(rounded1));
    }
    const rounded2 = Math.round(num * 100) / 100;
    return String(rounded2);
  }

  function scaleNumberString(rawVal, mult) {
    const str = String(rawVal == null ? '' : rawVal).trim();
    if (!str) return '';
    const parts = str.split(/\s+/);
    const out = parts.map((p) => {
      const m = /^([+-]?)(\d*\.?\d+)(%?)$/.exec(p);
      if (!m) return p;
      const sign = m[1];
      const base = parseFloat(m[2]);
      const suf = m[3];
      if (!Number.isFinite(base)) return p;
      const scaled = base * mult;
      return sign + formatSmartNumber(scaled, m[2]) + suf;
    });
    return out.join(' / ');
  }

  // 冷却时间、属性值等直接显示的数字沿用客户端原串（如“30.000000”），显示前整理成页面统一的写法。
  function plainNumber(rawVal) {
    return scaleNumberString(rawVal, 1);
  }

  function computeSlotCalc(slot) {
    if (!slot || !slot.sockets) {
      return { totalStatPct: 0, totalActivePct: 0, extraCharges: 0, socketDetails: [] };
    }
    const socks = slot.sockets;
    const details = socks.map(() => ({ ampPct: 0, ampMult: 1, boosted: false, effVal: 0, baseVal: 0 }));

    // Step 1: For every non-support socket i, sum amplification from is-5 (all other) & is-4 (adjacent i±1)
    for (let i = 0; i < socks.length; i++) {
      const s = socks[i];
      if (!s) continue;
      if (isSupportAffix(s.id)) {
        const bv = getItemAffixBaseValue(s.id, s.tier);
        details[i] = { ampPct: 0, ampMult: 1, boosted: false, baseVal: bv, effVal: bv };
        continue;
      }
      let ampPct = 0;
      for (let j = 0; j < socks.length; j++) {
        if (j === i || !socks[j]) continue;
        const sup = socks[j];
        if (sup.id === 'is-5') {
          ampPct += getItemAffixBaseValue('is-5', sup.tier);
        } else if (sup.id === 'is-4' && Math.abs(j - i) === 1) {
          ampPct += getItemAffixBaseValue('is-4', sup.tier);
        }
      }
      const ampMult = 1 + ampPct / 100;
      const bv = AFFIX_TEMPLATES[s.id] ? getItemAffixBaseValue(s.id, s.tier) : 0;
      const ev = bv * ampMult;
      details[i] = {
        ampPct,
        ampMult,
        boosted: ampPct > 0,
        baseVal: bv,
        effVal: ev,
      };
    }

    // Step 2: Aggregate item stat bonus, item active bonus, extra charges
    let totalStatPct = 0;
    let totalActivePct = 0;
    let extraCharges = 0;
    for (let i = 0; i < socks.length; i++) {
      const s = socks[i];
      if (!s) continue;
      if (s.id === 'is-1') totalStatPct += details[i].effVal;
      else if (s.id === 'is-2') totalActivePct += details[i].effVal;
      else if (s.id === 'is-3') extraCharges += socketDisplayValue(s.id, details[i].effVal);
    }

    return {
      totalStatPct,
      totalActivePct,
      extraCharges,
      socketDetails: details,
    };
  }

  // ==================== DOTA 2 IN-GAME TOOLTIP & CARD RENDERERS ====================

  function resolveTooltipTemplate(htmlStr, eq, calc) {
    if (!htmlStr) return '';
    const values = eq.values || {};
    const statPct = calc ? calc.totalStatPct : 0;
    const activePct = calc ? calc.totalActivePct : 0;

    let out = htmlStr.replace(/%([a-zA-Z0-9_]+)%(%%)?/g, (full, rawKey, pctMark, offset, whole) => {
      const vk = rawKey.toLowerCase();
      const vmeta = values[vk];
      if (!vmeta || !vmeta.value) {
        return pctMark ? full.replace(/%%$/, '%') : full;
      }
      const mult = 1 + (vmeta.scaleStat ? statPct / 100 : 0) + (vmeta.scaleActive ? activePct / 100 : 0);
      const isBoosted = mult > 1.0001;
      const before = whole.slice(Math.max(0, offset - 6), offset);
      const stripMinus = /(减速|降低|减少)$/.test(before);
      let baseStr = vmeta.value;
      if (stripMinus && baseStr.startsWith('-')) baseStr = baseStr.slice(1);
      const disp = scaleNumberString(baseStr, mult) + (pctMark ? '%' : '');
      if (isBoosted) {
        const origDisp = scaleNumberString(baseStr, 1) + (pctMark ? '%' : '');
        return '<span class="dt-var is-boosted" title="基础 ' + esc(origDisp) + ' × ' + mult.toFixed(2) + '">' + esc(disp) + renderBoostCog() + '</span>';
      }
      return '<span class="dt-var">' + esc(disp) + '</span>';
    });

    out = out.replace(/%%/g, '%');
    return out;
  }

  function renderDotaItemTooltip(eq, calc, opts) {
    if (!eq) return '';
    const showAddBtn = opts && opts.showAddBtn;
    const showRecipe = opts && opts.showRecipe;
    const statPct = calc ? calc.totalStatPct : 0;
    const activePct = calc ? calc.totalActivePct : 0;
    const extraCharges = calc ? calc.extraCharges : 0;

    const statsHtml = (eq.stats || []).map((st) => {
      const mult = 1 + (st.scaleStat ? statPct / 100 : 0) + (st.scaleActive ? activePct / 100 : 0);
      const isBoosted = mult > 1.0001;
      const dispVal = scaleNumberString(st.value, mult) + (st.isPct ? '%' : '');
      const baseDisp = scaleNumberString(st.value, 1) + (st.isPct ? '%' : '');
      return (
        '<div class="dt-stat-line">' +
          '<span>' + esc(st.prefix || '+') + '</span>' +
          '<span class="dt-stat-num' + (isBoosted ? ' is-boosted' : '') + '">' +
            esc(dispVal) + (isBoosted ? renderBoostCog() : '') +
          '</span>' +
          '<span>' + st.label + '</span>' +
          (isBoosted ? '<span class="dt-base-hint">（基础 ' + esc(baseDisp) + '）</span>' : '') +
        '</div>'
      );
    }).join('');

    const abilHtml = (eq.abilities || []).map((sec) => {
      const bodyResolved = resolveTooltipTemplate(sec.body, eq, calc);
      if (!sec.heading) {
        return '<div class="dt-box"><div class="dt-box-body">' + bodyResolved + '</div></div>';
      }
      const boxCls = sec.kind === 'active' ? 'dt-box dt-box--active' : 'dt-box dt-box--passive';
      const chargeHtml = sec.kind === 'active' && extraCharges > 0
        ? '<span class="dt-charge-badge">充能 +' + extraCharges + renderBoostCog() + '</span>'
        : '';
      return (
        '<div class="' + boxCls + '">' +
          '<div class="dt-box-head">' +
            '<span>' + esc(sec.heading) + '</span>' +
            chargeHtml +
          '</div>' +
          '<div class="dt-box-body">' + bodyResolved + '</div>' +
        '</div>'
      );
    }).join('');

    const notesHtml = (eq.notes || []).map((nt) => (
      '<div class="dt-note-box">' + resolveTooltipTemplate(nt, eq, calc) + '</div>'
    )).join('');

    const cdIcon = UI_ICONS.cooldown && ASSETS[UI_ICONS.cooldown]
      ? '<img src="' + ASSETS[UI_ICONS.cooldown] + '" width="14" height="14" alt="" decoding="async">'
      : '';

    const full6 = getEquippedCount() >= MAX_BUILD_SLOTS;
    const eqSub = equipmentVariantSubtitle(eq);
    const antiqueBadgeHtml = isAntiqueEquip(eq) && UI_ICONS.antiqueBadge && ASSETS[UI_ICONS.antiqueBadge]
      ? '<img class="dc-inline-badge" src="' + ASSETS[UI_ICONS.antiqueBadge] + '" width="14" height="14" alt="" decoding="async">'
      : '';
    const enSubHtml = eq.en && eq.en.toLowerCase() !== eq.name.toLowerCase()
      ? '<small class="dt-en-name">' + esc(eq.en) + '</small>'
      : '';

    return (
      '<div class="dota-tooltip">' +
        '<div class="dt-header">' +
          renderIconAsset(eq.icon, 'dt-icon', '', 60, 44) +
          '<div class="dt-head-main">' +
            '<div class="dt-title">' + esc(eq.name) + (eqSub ? ' <span class="equip-variant-badge">' + esc(eqSub) + '</span>' : '') + enSubHtml + '</div>' +
            '<div class="dt-head-meta">' +
              equipmentGold(eq) +
              '<span class="dt-kind-chip">' + antiqueBadgeHtml + esc(EQUIP_KIND_LABELS[eq.kind] || '') + '</span>' +
              (eq.isLto ? '<span class="tag-static tag-static--gold">限时特惠</span>' : '') +
              (isAntiqueEquip(eq)
                ? (() => {
                    const acc = getAntiqueHeroAccess(eq);
                    return acc.own.length ? '<span>' + acc.own.length + ' 名英雄可合</span>' : '<span>无合成配方</span>';
                  })()
                : (eq.heroPools && eq.heroPools.length ? '<span>' + eq.heroPools.length + ' 名英雄物品池</span>' : '')) +
            '</div>' +
          '</div>' +
          (showAddBtn
            ? '<button type="button" class="btn btn--quiet" data-equip-to-build="' + esc(eq.key) + '"' + (full6 ? ' title="6 个装备位已满，请在Build中选择要替换的装备"' : '') + '>' + (full6 ? '在Build中替换' : '加入Build') + '</button>'
            : '') +
        '</div>' +
        '<div class="dt-body">' +
          '<div class="dt-behavior-row">' +
            '<span>技能：' + esc(eq.behavior || '被动') + '</span>' +
            ((eq.cd || eq.mana)
              ? '<span class="dt-costs">' +
                  (eq.cd ? '<span class="dt-cd">' + cdIcon + esc(eq.cd) + ' 秒</span>' : '') +
                  (eq.mana ? '<span class="dt-mana"><span class="dt-mana-pip" aria-hidden="true"></span>' + esc(eq.mana) + '</span>' : '') +
                '</span>'
              : '') +
          '</div>' +
          (statsHtml ? '<div class="dt-stats-list">' + statsHtml + '</div>' : '') +
          abilHtml +
          notesHtml +
          (eq.lore ? '<div class="dt-lore">' + esc(eq.lore) + '</div>' : '') +
          (showRecipe && eq.recipe ? renderInlineRecipeHtml(eq.key) : '') +
        '</div>' +
      '</div>'
    );
  }

  function renderRecipeRouteChips(comps, scrollCost) {
    const chips = (comps || []).map((ck) => {
      const c = equipByKey.get(ck);
      if (!c) return '<span class="tag-static">' + esc(ck) + '</span>';
      return (
        '<button type="button" class="recipe-inline-chip" data-inspect-equip="' + esc(c.key) + '" title="查看组件详情与配方">' +
          renderIconAsset(c.icon, '', '', 22, 16) +
          '<span>' + esc(c.name) + '</span>' +
          (c.cost > 0 ? '<span class="recipe-node-cost">' + c.cost + '</span>' : '') +
        '</button>'
      );
    });
    if (scrollCost > 0) {
      chips.push(
        '<span class="recipe-inline-chip">' +
          renderIconAsset(UI_ICONS.recipe, '', '', 22, 16) +
          '<span>卷轴</span>' +
          '<span class="recipe-node-cost">' + scrollCost + '</span>' +
        '</span>'
      );
    }
    return chips.join('<span aria-hidden="true">+</span>');
  }

  function renderInlineRecipeHtml(eqKey) {
    const eq = equipByKey.get(eqKey);
    if (!eq || !eq.recipe) return '';
    const comps = eq.recipe.components || [];
    const scrollCost = eq.recipe.scrollCost || 0;
    const altRoutes = Array.isArray(eq.recipe.altRoutes) ? eq.recipe.altRoutes : [];
    const altHtml = altRoutes.map((rt) => (
      '<div class="recipe-inline-bar recipe-alt-row">' +
        '<span>或：</span>' +
        renderRecipeRouteChips(rt, scrollCost) +
      '</div>'
    )).join('');
    return (
      '<div class="recipe-inline-bar">' +
        '<span>合成配方：</span>' +
        renderRecipeRouteChips(comps, scrollCost) +
      '</div>' +
      altHtml
    );
  }

  function renderRecipeTreeHtml(eqKey) {
    const eq = equipByKey.get(eqKey);
    if (!eq || !eq.recipe) return '';
    const comps = eq.recipe.components || [];
    const scrollCost = eq.recipe.scrollCost || 0;
    const altRoutes = Array.isArray(eq.recipe.altRoutes) ? eq.recipe.altRoutes : [];

    const branchCols = comps.map((ck) => {
      const c = equipByKey.get(ck);
      if (!c) return '';
      let subHtml = '';
      if (c.recipe && c.recipe.components && c.recipe.components.length) {
        const subItems = c.recipe.components.map((sck) => {
          const sc = equipByKey.get(sck);
          if (!sc) return '';
          return (
            '<button type="button" class="recipe-inline-chip" data-inspect-equip="' + esc(sc.key) + '">' +
              renderIconAsset(sc.icon, '', '', 22, 16) +
              '<span>' + esc(sc.name) + '</span>' +
              (sc.cost > 0 ? '<span class="recipe-node-cost">' + sc.cost + '</span>' : '') +
            '</button>'
          );
        });
        if (c.recipe.scrollCost > 0) {
          subItems.push(
            '<span class="recipe-inline-chip">' +
              renderIconAsset(UI_ICONS.recipe, '', '', 22, 16) +
              '<span>卷轴 ' + c.recipe.scrollCost + '</span>' +
            '</span>'
          );
        }
        subHtml = '<div class="recipe-sub-row">' + subItems.join('') + '</div>';
      }
      return (
        '<div class="recipe-branch-col">' +
          '<button type="button" class="recipe-node-btn" data-inspect-equip="' + esc(c.key) + '">' +
            renderIconAsset(c.icon, '', '', 36, 26) +
            '<span class="recipe-node-info">' +
              '<span>' + esc(c.name) + '</span>' +
              (c.cost > 0 ? '<span class="recipe-node-cost">' + formatNumber(c.cost) + '</span>' : '') +
            '</span>' +
          '</button>' +
          subHtml +
        '</div>'
      );
    }).join('');

    const scrollCol = scrollCost > 0
      ? '<div class="recipe-branch-col">' +
          '<div class="recipe-node-btn">' +
            renderIconAsset(UI_ICONS.recipe, '', '', 36, 26) +
            '<span class="recipe-node-info">' +
              '<span>合成卷轴</span>' +
              '<span class="recipe-node-cost">' + formatNumber(scrollCost) + '</span>' +
            '</span>' +
          '</div>' +
        '</div>'
      : '';

    const altBlock = altRoutes.length
      ? '<div class="recipe-alt-block">' +
          '<div class="recipe-alt-title">其他可选合成路线（共 ' + (altRoutes.length + 1) + ' 种配方）</div>' +
          altRoutes.map((rt, idx) => (
            '<div class="recipe-inline-bar">' +
              '<span>路线 ' + (idx + 2) + '：</span>' +
              renderRecipeRouteChips(rt, scrollCost) +
            '</div>'
          )).join('') +
        '</div>'
      : '';

    return (
      '<div class="recipe-tree">' +
        '<div class="recipe-root-node">' +
          '<div class="recipe-node-btn is-root">' +
            renderIconAsset(eq.icon, '', '', 36, 26) +
            '<span class="recipe-node-info">' +
              '<span>' + esc(eq.name) + '</span>' +
              (eq.cost > 0 ? '<span class="recipe-node-cost">总价 ' + formatNumber(eq.cost) + '</span>' : '') +
            '</span>' +
          '</div>' +
        '</div>' +
        '<div class="recipe-branch-row">' + branchCols + scrollCol + '</div>' +
        altBlock +
      '</div>'
    );
  }

  function getRarityForSocket(item, tier) {
    if (item.cat === 'eldritch') return { key: 'eldritch', label: '邪异' };
    const idx = Math.max(0, Math.min(RARITY_TIERS.length - 1, (tier || 1) - 1));
    return RARITY_TIERS[idx];
  }

  function renderAugmentCardHtml(sock, sockIdx, slotCalc, opts) {
    const item = itemById.get(sock.id);
    if (!item) return '';
    const detail = (slotCalc && slotCalc.socketDetails && slotCalc.socketDetails[sockIdx]) || { ampPct: 0, ampMult: 1, boosted: false };
    const editable = opts && opts.editable;
    const totalSockets = (opts && opts.totalSockets) || 1;
    const rar = getRarityForSocket(item, sock.tier);

    // Build exact Dota 2 effect lines (matching user screenshot!)
    const lines = [];
    const tpl = AFFIX_TEMPLATES[item.id];
    if (tpl) {
      const bv = getItemAffixBaseValue(item.id, sock.tier);
      const ev = bv * detail.ampMult;
      const disp = '+' + gearNumber(socketDisplayValue(item.id, ev)) + tpl.unit;
      lines.push(
        '<span>' + esc(tpl.statLabel) + ' ' +
          '<span class="aug-effect-val' + (detail.boosted ? ' is-boosted' : '') + '">' +
            esc(disp) + (detail.boosted ? renderBoostCog() : '') +
          '</span>' +
        '</span>'
      );
    } else if (item.attrs && item.attrs.length) {
      item.attrs.slice(0, 3).forEach((a) => {
        const rawV = getAffixRowTierString(a, sock.tier);
        const scaledV = detail.boosted ? scaleNumberString(rawV, detail.ampMult) : rawV;
        lines.push(
          '<span>' + esc(a[0]) + '：' +
            '<span class="aug-effect-val' + (detail.boosted ? ' is-boosted' : '') + '">' +
              esc(scaledV) + (detail.boosted ? renderBoostCog() : '') +
            '</span>' +
          '</span>'
        );
      });
    } else if (item.desc) {
      lines.push('<span>' + esc(item.desc.slice(0, 60)) + '</span>');
    }

    const iconKey = (item.icons && item.icons[0]) || item.icon;
    const hasTierSwitch = editable && item.cat !== 'eldritch' && (
      Boolean(tpl) || (item.attrs && item.attrs.some((a) => a.length > 2))
    );

    const cardTitle = item.cat === 'hero_skill' && item.target
      ? item.target + ' · ' + item.name
      : (item.cat === 'souvenir_affix' && item.target ? item.target + ' - ' + item.name : item.name);

    return (
      '<div class="aug-card aug-card--' + rar.key + '">' +
        '<div class="aug-card-head">' +
          '<span class="aug-card-title-wrap">' +
            '<span class="aug-card-title">' + esc(cardTitle.replace(' · ', ' - ')) + '</span>' +
          '</span>' +
          (editable
            ? '<span class="aug-card-tools">' +
                '<button type="button" class="aug-mini-btn" data-sock-move="' + sockIdx + ':-1" title="上移"' + (sockIdx === 0 ? ' disabled' : '') + ' aria-label="上移镶孔">↑</button>' +
                '<button type="button" class="aug-mini-btn" data-sock-move="' + sockIdx + ':1" title="下移"' + (sockIdx === totalSockets - 1 ? ' disabled' : '') + ' aria-label="下移镶孔">↓</button>' +
                '<button type="button" class="aug-mini-btn" data-sock-dup="' + sockIdx + '" title="复制"' + ' aria-label="复制强化">复</button>' +
                '<button type="button" class="aug-mini-btn" data-sock-remove="' + sockIdx + '" title="卸下"' + ' aria-label="卸下强化">×</button>' +
              '</span>'
            : '') +
        '</div>' +
        '<div class="aug-card-body">' +
          '<div class="aug-card-effects">' + lines.join('') + '</div>' +
          renderIconAsset(iconKey, 'aug-card-icon', 'aug-card-icon', 44, 44) +
        '</div>' +
        (hasTierSwitch
          ? '<div class="aug-tier-switcher" role="group" aria-label="切换强化品质">' +
              RARITY_TIERS.map((rt) => {
                const disabled = !isAffixTierAllowed(item, rt.tier);
                return (
                  '<button type="button" class="aug-tier-pill" data-sock-tier="' + sockIdx + ':' + rt.tier + '"' +
                    ' aria-pressed="' + (sock.tier === rt.tier ? 'true' : 'false') + '"' +
                    (disabled ? ' disabled' : '') + '>' +
                    rt.label +
                  '</button>'
                );
              }).join('') +
            '</div>'
          : '') +
        '<div class="aug-rarity-bar">' + esc(rar.label) + '</div>' +
      '</div>'
    );
  }

  // Application state
  const state = {
    view: 'overview',
    rosterFilter: '',
    cat: 'hero_skill',
    allCat: 'all',
    hero: '',
    heroSection: 'all', // all | stats | pools | base | skills | souvenirs
    heroPreviewLevel: 1,
    skill: '',
    scope: 'all',
    tier: 0,
    group: true,
    blessingView: 'tree',
    tarotMode: 'all',
    antiqueOwned: 'all', // all | unowned | owned
    antiqueScope: 'all', // all | ach | pool | extra
    achStatus: 'all',    // all | todo | done
    achGroup: 'all',     // all | challenge | collection | milestone
    onlyTiers: false,
    detailSort: 'default',
    equipTab: 'all',
    equipHero: '',
    equipSort: 'default',
    stageAct: 'all',
    stageFaction: 'all',
    stageArchived: false,
    stageMode: 'list', // list | route
    stageAsc: 0,       // 0..5 (难度 1 小丑 .. 难度 6+ 疯魔)
    bossAct: 'all',
    bossArchived: false,
    bonusAct: 'all',
    bonusArchived: false,
    interTab: 'flow',
    plazaHero: '',
    q: '',
    item: '',
    equip: '',
  };

  let inspectorHistory = [];
  let inspectorExtra = null; // { kind: 'map' | 'unit', key: string }
  let inspectorTierPreview = 4;
  let currentRenderList = [];
  let renderedCount = 0;
  let listObserver = null;
  let cmdListItems = [];
  let cmdActiveIndex = 0;
  let searchDebounce = null;
  let copyTimer = null;

  function parseHash() {
    const h = (window.location.hash || '').replace(/^#/, '');
    const params = new URLSearchParams(h);
    const v = params.get('view') || 'overview';
    state.view = ['updates', 'overview', 'report', 'plaza', 'overlay-guide', 'builder', 'equipment', 'hero', 'all', 'details', 'cat', 'achievements', 'mechanics', 'hidden-mechanics', 'stages', 'bosses', 'bonus', 'intermission'].includes(v) ? v : 'overview';
    if (state.view === 'hidden-mechanics') setHiddenMechanicsCategory(params.get('hmcat'), params.get('hmq'));
    // Old #view=heroes&q= links searched the hero roster, not the whole guide.
    state.rosterFilter = state.view === 'overview' ? (params.get('roster') || (v === 'heroes' ? params.get('q') : '') || '') : '';
    const cat = params.get('cat');
    if (cat && catById.has(cat)) state.cat = cat;
    const allCat = params.get('allCat');
    state.allCat = allCat && (allCat === 'all' || catById.has(allCat)) ? allCat : 'all';
    const hero = params.get('hero') || '';
    state.hero = hero && heroByName.has(hero) ? hero : '';
    if (state.view === 'hero' && !state.hero && DATA.heroes.length) state.hero = DATA.heroes[0].name;
    const hs = params.get('hsec') || 'all';
    state.heroSection = ['all', 'stats', 'pools', 'base', 'skills', 'souvenirs'].includes(hs) ? hs : 'all';
    state.heroPreviewLevel = heroLevel(params.get('hlv'));
    state.skill = params.get('skill') || '';
    const scope = params.get('scope');
    state.scope = ['all', 'generic', 'hero'].includes(scope) ? scope : 'all';
    const tier = parseInt(params.get('tier') || '0', 10);
    state.tier = tier >= 1 && tier <= MAX_AFFIX_TIER ? tier : 0;
    state.group = params.get('group') !== '0';
    state.blessingView = params.get('bview') === 'list' ? 'list' : 'tree';
    const tm = params.get('tarot');
    state.tarotMode = ['all', 'known', 'pending'].includes(tm) ? tm : 'all';
    const ao = params.get('owned');
    state.antiqueOwned = ['all', 'unowned', 'owned'].includes(ao) ? ao : 'all';
    const as = params.get('ascope');
    state.antiqueScope = ['all', 'ach', 'pool', 'extra'].includes(as) ? as : 'all';
    const ast = params.get('astat');
    state.achStatus = ['all', 'todo', 'done'].includes(ast) ? ast : 'all';
    const ag = params.get('agroup');
    state.achGroup = ['all', 'challenge', 'collection', 'milestone'].includes(ag) ? ag : 'all';
    state.onlyTiers = params.get('onlyTiers') === '1';
    const ds = params.get('sort');
    state.detailSort = ['default', 'attr', 't4desc'].includes(ds) ? ds : 'default';
    const etab = params.get('etab');
    state.equipTab = ['all', 'shop', 'lto', 'antique_pool', 'antique_extra', 'component'].includes(etab) ? etab : 'all';
    const eh = params.get('ehero') || '';
    state.equipHero = eh && heroByName.has(eh) ? eh : '';
    const esort = params.get('esort');
    state.equipSort = ['default', 'cost_asc', 'cost_desc', 'leaves_desc', 'heroes_desc'].includes(esort) ? esort : 'default';
    const sa = params.get('sact') || 'all';
    state.stageAct = ['all', '1', '2', '3'].includes(sa) ? sa : 'all';
    const sf = params.get('sfac') || 'all';
    state.stageFaction = ['all', '小丑', '青蛙', '宇宙', '坚守'].includes(sf) ? sf : 'all';
    state.stageArchived = params.get('sarch') === '1';
    state.stageMode = params.get('smode') === 'route' ? 'route' : 'list';
    const sasc = parseInt(params.get('sasc') || '0', 10);
    state.stageAsc = Number.isInteger(sasc) && sasc >= 0 && sasc <= ENDLESS_ASCENSION ? sasc : 0;
    const ba = params.get('bact') || 'all';
    state.bossAct = ['all', '1', '2', '3'].includes(ba) ? ba : 'all';
    state.bossArchived = params.get('barch') === '1';
    const bna = params.get('bnact') || 'all';
    state.bonusAct = ['all', '1', '2'].includes(bna) ? bna : 'all';
    state.bonusArchived = params.get('bnarch') === '1';
    const itab = params.get('itab') || 'flow';
    state.interTab = ['flow', 'npcs', 'vips', 'schedule', 'all'].includes(itab) ? itab : 'flow';
    state.plazaHero = params.get('phero') || '';
    state.q = v === 'heroes' ? '' : (params.get('q') || '');
    const it = params.get('item') || '';
    state.item = it && itemById.has(it) ? it : '';
    const eq = params.get('equip') || '';
    state.equip = eq && equipByKey.has(eq) ? eq : '';
    if (v === 'heroes') writeHash(false);
  }

  function writeHash(pushHistory) {
    const params = new URLSearchParams();
    if (state.view !== 'overview' || state.rosterFilter.trim()) params.set('view', state.view);
    if (state.view === 'overview' && state.rosterFilter.trim()) params.set('roster', state.rosterFilter.trim());
    if (state.view === 'cat') params.set('cat', state.cat);
    if ((state.view === 'all' || state.view === 'details') && state.allCat !== 'all') params.set('allCat', state.allCat);
    if (state.hero && (state.view === 'hero' || state.view === 'details' || (state.view === 'cat' && ['hero_skill', 'souvenir_effect', 'souvenir_affix', 'antique'].includes(state.cat)))) {
      params.set('hero', state.hero);
    }
    if (state.view === 'hero' && state.heroSection !== 'all') params.set('hsec', state.heroSection);
    if (state.view === 'hero' && state.heroPreviewLevel !== 1) params.set('hlv', state.heroPreviewLevel);
    if (state.skill && state.view === 'cat' && state.cat === 'hero_skill') params.set('skill', state.skill);
    if (state.scope !== 'all' && state.view === 'cat' && ['souvenir_effect', 'souvenir_affix'].includes(state.cat)) params.set('scope', state.scope);
    if (state.tier > 0) params.set('tier', String(state.tier));
    if (!state.group && state.view === 'cat' && state.cat === 'hero_skill') params.set('group', '0');
    if (state.blessingView === 'list' && state.view === 'cat' && state.cat === 'blessing') params.set('bview', 'list');
    if (state.tarotMode !== 'all' && state.view === 'cat' && state.cat === 'tarot') params.set('tarot', state.tarotMode);
    if (state.antiqueOwned !== 'all' && ((state.view === 'cat' && state.cat === 'antique') || (state.view === 'equipment' && (state.equipTab === 'antique_pool' || state.equipTab === 'antique_extra')))) {
      params.set('owned', state.antiqueOwned);
    }
    if (state.antiqueScope !== 'all' && state.view === 'cat' && state.cat === 'antique') params.set('ascope', state.antiqueScope);
    if (state.achStatus !== 'all' && state.view === 'achievements') params.set('astat', state.achStatus);
    if (state.achGroup !== 'all' && state.view === 'achievements') params.set('agroup', state.achGroup);
    if (state.onlyTiers && state.view === 'details') params.set('onlyTiers', '1');
    if (state.detailSort !== 'default' && state.view === 'details') params.set('sort', state.detailSort);
    if (state.view === 'equipment' && state.equipTab !== 'all') params.set('etab', state.equipTab);
    if (state.view === 'equipment' && state.equipHero) params.set('ehero', state.equipHero);
    if (state.view === 'equipment' && state.equipSort !== 'default') params.set('esort', state.equipSort);
    if (state.view === 'stages') {
      if (state.stageAct !== 'all') params.set('sact', state.stageAct);
      if (state.stageFaction !== 'all') params.set('sfac', state.stageFaction);
      if (state.stageArchived) params.set('sarch', '1');
      if (state.stageMode === 'route') params.set('smode', 'route');
      if (state.stageAsc > 0) params.set('sasc', String(state.stageAsc));
    }
    if (state.view === 'bosses') {
      if (state.bossAct !== 'all') params.set('bact', state.bossAct);
      if (state.bossArchived) params.set('barch', '1');
    }
    if (state.view === 'bonus') {
      if (state.bonusAct !== 'all') params.set('bnact', state.bonusAct);
      if (state.bonusArchived) params.set('bnarch', '1');
    }
    if (state.view === 'intermission' && state.interTab !== 'flow') params.set('itab', state.interTab);
    if (state.view === 'hidden-mechanics') {
      const defaultHmCat = typeof HIDDEN_MECHANICS_GROUPS !== 'undefined' && HIDDEN_MECHANICS_GROUPS.length ? HIDDEN_MECHANICS_GROUPS[0].groupKey : 'prob-truth';
      if (hmState.section || hmState.cat !== defaultHmCat || hmState.q.trim()) params.set('hmcat', hmState.section || hmState.cat);
      if (hmState.q.trim()) params.set('hmq', hmState.q.trim());
    }
    if (state.view === 'plaza' && state.plazaHero) params.set('phero', state.plazaHero);
    if (state.q.trim()) params.set('q', state.q.trim());
    if (state.item) params.set('item', state.item);
    if (state.equip) params.set('equip', state.equip);

    const nextHash = params.toString() ? '#' + params.toString() : '#view=overview';
    if (window.location.hash !== nextHash) {
      if (pushHistory) history.pushState(null, '', nextHash);
      else history.replaceState(null, '', nextHash);
    }
  }

  // Sidebar
  function buildSidebar() {
    document.getElementById('nav-overview-count').textContent = DATA.heroes.length;
    const blessingCat = catById.get('blessing');
    document.getElementById('nav-blessing-count').textContent = blessingCat ? blessingCat.count : 0;
    dom.navCategories.insertAdjacentHTML('beforeend', DATA.categories.filter(c => c.id !== 'blessing').map((c) => (
      '<li>' +
        '<button type="button" class="nav-item-btn" data-cat-nav="' + esc(c.id) + '">' +
          '<span class="nav-item-main">' + esc(c.name) + '</span>' +
          '<span class="nav-item-count">' + c.count + '</span>' +
        '</button>' +
      '</li>'
    )).join(''));

    renderHeroRail('');
  }

  function renderHeroRail(filterText) {
    const tokens = parseQueryTokens(filterText);
    const list = DATA.heroes.filter((h) => {
      if (!tokens.length) return true;
      const hay = (h.name + ' ' + h.py + ' ' + (h.primaryAttr || '')).toLowerCase();
      return tokens.every((t) => hay.includes(t));
    });

    if (!list.length) {
      dom.navHeroes.innerHTML = '<li class="nav-section-title">无匹配英雄</li>';
      return;
    }

    dom.navHeroes.innerHTML = list.map((h) => {
      const active = state.view === 'hero' && state.hero === h.name;
      return (
        '<li>' +
          '<button type="button" class="nav-item-btn" data-hero-nav="' + esc(h.name) + '"' + (active ? ' aria-current="page"' : '') + '>' +
            '<span class="nav-hero-left">' +
              renderHeroAvatar(h.name, 'hero-avatar-xs', 28, 16) +
              '<span class="nav-item-main">' + esc(h.name) + '</span>' +
            '</span>' +
            '<span class="nav-item-count">' + (h.skillCount + h.souvenirCount) + '</span>' +
          '</button>' +
        '</li>'
      );
    }).join('');
  }

  function syncNavCurrent() {
    dom.sidebar.querySelectorAll('[data-nav]').forEach((btn) => {
      const isCur = state.view === btn.getAttribute('data-nav');
      if (isCur) btn.setAttribute('aria-current', 'page');
      else btn.removeAttribute('aria-current');
    });
    dom.sidebar.querySelectorAll('[data-cat-nav]').forEach((btn) => {
      const isCur = state.view === 'cat' && state.cat === btn.getAttribute('data-cat-nav');
      if (isCur) btn.setAttribute('aria-current', 'page');
      else btn.removeAttribute('aria-current');
    });
    dom.navHeroes.querySelectorAll('[data-hero-nav]').forEach((btn) => {
      const isCur = state.view === 'hero' && state.hero === btn.getAttribute('data-hero-nav');
      if (isCur) btn.setAttribute('aria-current', 'page');
      else btn.removeAttribute('aria-current');
    });
    if (dom.globalSearch.value !== state.q) dom.globalSearch.value = state.q;
    dom.searchClear.hidden = !state.q;
  }

  // Collapsible sidebar (desktop collapse + mobile drawer)
  let sidebarCollapsed = false;
  try {
    sidebarCollapsed = localStorage.getItem(SIDEBAR_STORAGE_KEY) === '1';
  } catch { /* ignore */ }

  function isDesktopLayout() {
    return window.matchMedia('(min-width: 60.0625rem)').matches;
  }

  function applySidebarState() {
    const desktop = isDesktopLayout();
    if (dom.workspace) {
      dom.workspace.classList.toggle('is-sidebar-collapsed', sidebarCollapsed);
    }
    const mobileOpen = dom.sidebar.classList.contains('is-open');
    const expanded = desktop ? !sidebarCollapsed : mobileOpen;
    if (dom.sidebar) {
      dom.sidebar.inert = desktop ? sidebarCollapsed : !mobileOpen;
    }
    if (dom.sidebarToggleBtn) {
      dom.sidebarToggleBtn.setAttribute('aria-expanded', expanded ? 'true' : 'false');
      dom.sidebarToggleBtn.title = expanded ? '收起导航栏' : '展开导航栏';
    }
  }

  function openMobileSidebar() {
    dom.sidebar.classList.add('is-open');
    dom.sidebarBackdrop.hidden = false;
    applySidebarState();
    if (dom.closeSidebarBtn) dom.closeSidebarBtn.focus();
  }

  function closeMobileSidebar(restoreFocus) {
    const wasOpen = dom.sidebar.classList.contains('is-open');
    dom.sidebar.classList.remove('is-open');
    dom.sidebarBackdrop.hidden = true;
    applySidebarState();
    if (restoreFocus && wasOpen && dom.sidebarToggleBtn) {
      dom.sidebarToggleBtn.focus();
    }
  }

  function toggleSidebar() {
    if (isDesktopLayout()) {
      sidebarCollapsed = !sidebarCollapsed;
      try { localStorage.setItem(SIDEBAR_STORAGE_KEY, sidebarCollapsed ? '1' : '0'); } catch { /* ignore */ }
      applySidebarState();
    } else if (dom.sidebar.classList.contains('is-open')) {
      closeMobileSidebar(true);
    } else {
      openMobileSidebar();
    }
  }

  function handleCloseSidebarClick() {
    if (isDesktopLayout()) {
      sidebarCollapsed = true;
      try { localStorage.setItem(SIDEBAR_STORAGE_KEY, '1'); } catch { /* ignore */ }
      applySidebarState();
      if (dom.sidebarToggleBtn) dom.sidebarToggleBtn.focus();
    } else {
      closeMobileSidebar(true);
    }
  }

  // Descriptions
  function renderDescriptionHtml(item, tokens) {
    if (!item.desc) return '';
    const text = item.desc === ICU_LUCKY_RAW
      ? ICU_LUCKY_READABLE
      : (item.desc === PENDING_TAROT_TEXT ? PENDING_TAROT_DISPLAY : item.desc);

    if ((item.cat === 'tarot' || item.cat === 'event') && text.includes(' · ')) {
      const parts = text.split(/\s*·\s*/).filter(Boolean);
      return (
        '<div class="effect-split">' +
          parts.map((part) => {
            let cls = 'effect-line';
            let tag = '';
            if (isNegativeClause(part)) {
              cls += ' effect-line--neg';
              tag = '<span class="effect-sign">代价</span>';
            } else if (isPositiveClause(part)) {
              cls += ' effect-line--pos';
              tag = '<span class="effect-sign">收益</span>';
            }
            return '<span class="' + cls + '">' + tag + '<span>' + highlightText(part, tokens) + '</span></span>';
          }).join('') +
        '</div>'
      );
    }

    return '<p class="ledger-desc">' + highlightText(text, tokens) + '</p>';
  }

  // Attributes
  function renderAttributesHtml(item, tokens, tierFocus, showAll) {
    const attrs = item.attrs;
    if (!attrs || !attrs.length) return '';

    const hasTiered = attrs.some((a) => a.length > 2);
    if (hasTiered) {
      const rowsHtml = attrs.map((a) => {
        const vals = [a[1] || '', a[2] || '', a[3] || '', a[4] || '', a.length >= 5 ? formatAncientCellValue(a[0], a[3], a[4]) : ''];
        return (
          '<div class="tier-row">' +
            '<span class="tier-attr-name">' + highlightText(a[0], tokens) + '</span>' +
            vals.map((v, i) => {
              const tNum = i + 1;
              let cls = 'tier-val';
              if (v === '0' || v === '') cls += ' is-zero';
              else if (v.startsWith('-')) cls += ' is-neg';
              if (tierFocus === tNum) cls += ' is-focus';
              else if (tierFocus > 0) cls += ' is-dim';
              return '<span class="' + cls + '">' + esc(v || '-') + '</span>';
            }).join('') +
          '</div>'
        );
      }).join('');

      return (
        '<div class="tier-header-legend" aria-hidden="true">' +
          '<span>属性</span>' +
          '<span class="tier-th-inner">' + renderTierCog(1) + '普通</span>' +
          '<span class="tier-th-inner">' + renderTierCog(2) + '罕见</span>' +
          '<span class="tier-th-inner">' + renderTierCog(3) + '稀有</span>' +
          '<span class="tier-th-inner">' + renderTierCog(4) + '传说</span>' +
          '<span class="tier-th-inner">' + renderTierCog(5) + '远古</span>' +
        '</div>' +
        '<div class="tier-matrix">' + rowsHtml + '</div>'
      );
    }

    const limit = showAll ? attrs.length : 5;
    const shown = attrs.slice(0, limit);
    const extra = attrs.length - shown.length;

    return (
      '<div class="scalar-list">' +
        shown.map((a) => {
          const val = a[1] || '';
          const neg = val.startsWith('-') || item.cat === 'eldritch';
          return (
            '<span class="scalar-item">' +
              '<span class="scalar-key">' + highlightText(a[0], tokens) + '</span>' +
              '<span class="scalar-val' + (neg && val.startsWith('-') ? ' is-neg' : '') + '">' + esc(val) + '</span>' +
            '</span>'
          );
        }).join('') +
        (extra > 0
          ? '<button type="button" class="jump-chip" data-inspect="' + esc(item.id) + '">其余 ' + extra + ' 项参数</button>'
          : '') +
      '</div>'
    );
  }

  // Antique ownership & hero-availability render helpers
  function renderOwnedToggleButton(eqKey, extraCls) {
    const owned = isAntiqueOwned(eqKey);
    return (
      '<button type="button" class="btn btn--quiet owned-btn' + (extraCls ? ' ' + extraCls : '') + '" data-toggle-owned="' + esc(eqKey) + '" aria-pressed="' + (owned ? 'true' : 'false') + '" title="' + (owned ? '点击标记为未获取' : '点击标记为已获取') + '">' +
        '<span class="owned-dot" aria-hidden="true"></span>' +
        '<span>' + (owned ? '已获取' : '未获取') + '</span>' +
      '</button>'
    );
  }

  function renderAntiqueInspectorStatusBar(eq) {
    if (!isAntiqueEquip(eq)) return '';
    const inAch = ACHIEVEMENT_ANTIQUE_KEYS.has(eq.key);
    const counts = getOwnedAntiqueCounts();
    return (
      '<div class="inspector-status-bar">' +
        '<div class="inspector-status-info">' +
          (inAch
            ? '<span class="tag-static tag-static--gold">打造所有古董成就（' + counts.achOwned + ' / ' + counts.achTotal + '）</span>'
            : '<span class="tag-static">古董收集状态</span>') +
        '</div>' +
        renderOwnedToggleButton(eq.key, '') +
      '</div>'
    );
  }

  function renderHeroChipList(heroes, tokens, inInspector) {
    const attrName = inInspector ? 'data-inspector-jump-hero' : 'data-jump-hero';
    return (
      '<div class="ledger-chips">' +
        heroes.map((hn) => (
          '<button type="button" class="jump-chip jump-chip--hero" ' + attrName + '="' + esc(hn) + '" title="查看' + esc(hn) + '专题">' +
            renderHeroAvatar(hn, 'hero-avatar-chip', 22, 13) +
            '<span>' + (tokens && tokens.length ? highlightText(hn, tokens) : esc(hn)) + '</span>' +
          '</button>'
        )).join('') +
      '</div>'
    );
  }

  function renderAntiqueHeroLayersHtml(eq, tokens, inInspector) {
    if (referencePrice(eq)) return '<p class="section-meta">' + extraAntiqueGroups[eq.antiqueAvailability][1] + '</p>';
    const access = getAntiqueHeroAccess(eq);
    if (access.mode === 'no_recipe') {
      return '<div class="pool-tier-group"><span class="tag-static">无合成配方（未加入英雄古董池）</span></div>';
    }
    const zeroScroll = Boolean(eq.recipe && eq.recipe.scrollCost === 0);
    const equipAttr = inInspector ? 'data-inspector-jump-equip' : 'data-inspect-equip';
    const blocks = [];

    if (access.direct.length) {
      blocks.push(
        '<div class="pool-tier-group">' +
          '<div class="antique-heroes-head">' +
            '<span class="pool-tier-label">古董池直出（' + access.direct.length + ' / ' + DATA.heroes.length + ' 名）</span>' +
          '</div>' +
          renderHeroChipList(access.direct, tokens, inInspector) +
        '</div>'
      );
    }

    if (access.sub.length) {
      const targetChips = access.targets.map((tEq) => (
        '<button type="button" class="recipe-inline-chip" ' + equipAttr + '="' + esc(tEq.key) + '">' +
          renderIconAsset(tEq.icon, '', '', 22, 16) +
          '<span>用于合成：' + esc(tEq.name) + '</span>' +
        '</button>'
      )).join('');
      blocks.push(
        '<div class="pool-tier-group">' +
          '<div class="antique-heroes-head">' +
            '<span class="pool-tier-label">前置必经合成（' + access.sub.length + ' 名）</span>' +
            targetChips +
          '</div>' +
          renderHeroChipList(access.sub, tokens, inInspector) +
        '</div>'
      );
    }

    if (access.cross.length) {
      blocks.push(
        '<div class="pool-tier-group">' +
          '<div class="antique-heroes-head">' +
            '<span class="pool-tier-label">跨池材料可合成（' + access.cross.length + ' 名）</span>' +
            (zeroScroll ? '<span class="tag-static tag-static--gold">0 卷轴</span>' : '') +
          '</div>' +
          renderHeroChipList(access.cross, tokens, inInspector) +
        '</div>'
      );
    }

    if (access.lto.length) {
      if (inInspector) {
        blocks.push(
          '<div class="pool-tier-group">' +
            '<div class="antique-heroes-head">' +
              '<span class="pool-tier-label">借助限时特惠可合成（' + access.lto.length + ' 名）</span>' +
            '</div>' +
            renderHeroChipList(access.lto, tokens, true) +
          '</div>'
        );
      } else {
        blocks.push(
          '<div class="pool-tier-group">' +
            '<div class="antique-heroes-head">' +
              '<span class="pool-tier-label">另有 ' + access.lto.length + ' 名英雄借助限时特惠可合成</span>' +
              '<button type="button" class="jump-chip" data-inspect-equip="' + esc(eq.key) + '">查看名单</button>' +
            '</div>' +
          '</div>'
        );
      }
    }

    return blocks.join('');
  }

  function renderAntiqueHeroBlockHtml(eq) {
    if (!eq || !isAntiqueEquip(eq)) return '';
    const access = getAntiqueHeroAccess(eq);
    const totalTitle = referencePrice(eq) ? extraAntiqueGroups[eq.antiqueAvailability][0] : access.mode === 'no_recipe'
      ? '可用英雄'
      : '可用英雄（自身物品池共 ' + access.own.length + ' / ' + DATA.heroes.length + ' 名）';
    return (
      '<div class="inspector-block">' +
        '<h3 class="inspector-block-title">' + totalTitle + '</h3>' +
        renderAntiqueHeroLayersHtml(eq, [], true) +
      '</div>'
    );
  }

  function renderAntiqueInlineHeroes(item, eqObj, tokens) {
    if (item.cat !== 'antique' || !eqObj) return '';
    return '<div class="antique-heroes-foot">' + renderAntiqueHeroLayersHtml(eqObj, tokens, false) + '</div>';
  }

  function renderSouvenirHeroLayersHtml(item, tokens, inInspector) {
    if (!item || item.cat !== 'souvenir_effect' || item.hero) return '';
    const acc = getSouvenirHeroAccess(item);
    if (!acc.all.length) return '';
    if (!acc.main.length && acc.flex.length === DATA.heroes.length) {
      return (
        '<div class="pool-tier-group">' +
          '<div class="antique-heroes-head">' +
            '<span class="pool-tier-label">可刷新英雄</span>' +
            '<span class="tag-static tag-static--dc">全部 ' + DATA.heroes.length + ' 名英雄（弹性池）</span>' +
          '</div>' +
        '</div>'
      );
    }
    const blocks = [];
    if (acc.main.length) {
      blocks.push(
        '<div class="pool-tier-group">' +
          '<div class="antique-heroes-head">' +
            '<span class="pool-tier-label">核心纪念品池（' + acc.main.length + ' 名）</span>' +
          '</div>' +
          renderHeroChipList(acc.main, tokens, inInspector) +
        '</div>'
      );
    }
    if (acc.flex.length) {
      blocks.push(
        '<div class="pool-tier-group">' +
          '<div class="antique-heroes-head">' +
            '<span class="pool-tier-label">弹性纪念品池（' + acc.flex.length + ' 名）</span>' +
          '</div>' +
          renderHeroChipList(acc.flex, tokens, inInspector) +
        '</div>'
      );
    }
    return blocks.join('');
  }

  function renderSouvenirHeroBlockHtml(item) {
    if (!item || item.cat !== 'souvenir_effect' || item.hero) return '';
    const acc = getSouvenirHeroAccess(item);
    if (!acc.all.length) return '';
    return (
      '<div class="inspector-block">' +
        '<h3 class="inspector-block-title">可刷新英雄池（共 ' + acc.all.length + ' / ' + DATA.heroes.length + ' 名）</h3>' +
        renderSouvenirHeroLayersHtml(item, [], true) +
      '</div>'
    );
  }

  function renderAntiqueEquipCard(item, tokens) {
    const eq = item.equipKey ? equipByKey.get(item.equipKey) : null;
    if (!eq) return renderLedgerRow(item, tokens, {});
    const pinned = pinnedIds.has(item.id);
    const selected = state.item === item.id;
    const inAch = ACHIEVEMENT_ANTIQUE_KEYS.has(eq.key);
    const full6 = getEquippedCount() >= MAX_BUILD_SLOTS;

    const statsHtml = (eq.stats || []).map((st) => {
      const numDisp = (st.prefix || '+') + ' ' + plainNumber(st.value) + (st.isPct ? '%' : '');
      return (
        '<div class="dt-stat-line">' +
          '<span class="dt-stat-num">' + esc(numDisp) + '</span>' +
          '<span>' + st.label + '</span>' +
        '</div>'
      );
    }).join('');

    const abilHtml = (eq.abilities || []).map((ab) => {
      const boxCls = ab.kind === 'active' ? 'dt-box dt-box--active' : (ab.kind === 'passive' ? 'dt-box dt-box--passive' : 'dt-box');
      return (
        '<div class="' + boxCls + '">' +
          (ab.heading
            ? '<div class="dt-box-head"><span>' + esc(ab.heading) + '</span></div>'
            : '') +
          '<div class="dt-box-body">' + resolveTooltipTemplate(ab.body, eq, null) + '</div>' +
        '</div>'
      );
    }).join('');

    const notesHtml = (eq.notes || []).map((nt) => (
      '<div class="dt-note-box">' + resolveTooltipTemplate(nt, eq, null) + '</div>'
    )).join('');

    const cdIcon = UI_ICONS.cooldown && ASSETS[UI_ICONS.cooldown]
      ? '<img src="' + ASSETS[UI_ICONS.cooldown] + '" width="14" height="14" alt="" decoding="async">'
      : '';

    const heroesFootHtml =
      '<div class="antique-heroes-foot">' +
        renderAntiqueHeroLayersHtml(eq, tokens, false) +
      '</div>';

    return (
      '<article class="dota-tooltip antique-tooltip' + (selected ? ' is-selected' : '') + '" data-item-id="' + esc(item.id) + '">' +
        '<div class="dt-header">' +
          renderIconAsset(eq.icon, 'dt-icon', '', 60, 44) +
          '<div class="dt-head-main">' +
            '<div class="dt-title-row">' +
              '<span class="ledger-seq">#' + item.seq + '</span>' +
              '<button type="button" class="antique-title-btn" data-inspect="' + esc(item.id) + '">' +
                highlightText(eq.name, tokens) +
              '</button>' +
              (inAch ? '<span class="tag-static tag-static--gold">打造古董成就</span>' : '') +
            '</div>' +
            '<div class="dt-head-meta">' +
              equipmentGold(eq) +
              '<span>' + esc(EQUIP_KIND_LABELS[eq.kind] || '') + '</span>' +
              (eq.isLto ? '<span class="tag-static tag-static--gold">限时特惠</span>' : '') +
              (eq.buildsInto && eq.buildsInto.length ? '<span>可向上合成 ' + eq.buildsInto.length + ' 件</span>' : '') +
            '</div>' +
          '</div>' +
          '<div class="antique-card-actions">' +
            renderOwnedToggleButton(eq.key, 'btn--compact') +
            '<button type="button" class="btn btn--quiet btn--compact" data-inspect="' + esc(item.id) + '">详情</button>' +
            '<button type="button" class="btn btn--quiet btn--compact" data-equip-to-build="' + esc(eq.key) + '"' + (full6 ? ' title="6 个装备位已满，请在Build中选择要替换的装备"' : '') + '>加入Build</button>' +
            '<button type="button" class="btn btn--quiet btn--compact pin-btn" data-pin="' + esc(item.id) + '" aria-pressed="' + (pinned ? 'true' : 'false') + '">' +
              (pinned ? '已收藏' : '收藏') +
            '</button>' +
          '</div>' +
        '</div>' +
        '<div class="dt-body">' +
          '<div class="dt-behavior-row">' +
            '<span>技能：' + esc(eq.behavior || '被动') + '</span>' +
            ((eq.cd || eq.mana)
              ? '<span class="dt-costs">' +
                  (eq.cd ? '<span class="dt-cd">' + cdIcon + esc(eq.cd) + ' 秒</span>' : '') +
                  (eq.mana ? '<span class="dt-mana"><span class="dt-mana-pip" aria-hidden="true"></span>' + esc(eq.mana) + '</span>' : '') +
                '</span>'
              : '') +
          '</div>' +
          (statsHtml ? '<div class="dt-stats-list">' + statsHtml + '</div>' : '') +
          abilHtml +
          notesHtml +
          (eq.lore ? '<div class="dt-lore">' + esc(eq.lore) + '</div>' : '') +
          (eq.recipe ? renderInlineRecipeHtml(eq.key) : '') +
          heroesFootHtml +
        '</div>' +
      '</article>'
    );
  }

  function toggleAntiqueOwned(eqKey) {
    if (!isAntiqueEquip(equipByKey.get(eqKey))) return;
    if (ownedAntiques.has(eqKey)) ownedAntiques.delete(eqKey);
    else ownedAntiques.add(eqKey);
    lastClearedAntiques = null;
    saveOwnedAntiques();
    renderApp();
  }

  function toggleAchievementDone(achKey) {
    if (!achByKey.has(achKey)) return;
    if (completedAchievements.has(achKey)) completedAchievements.delete(achKey);
    else completedAchievements.add(achKey);
    lastClearedAchs = null;
    saveCompletedAchievements();
    renderApp();
  }

  // Ledger row
  function renderLedgerRow(item, tokens, opts) {
    const showCatBadge = opts && opts.showCatBadge;
    const hideHeroChip = opts && opts.hideHeroChip;
    const hideTargetChip = opts && opts.hideTargetChip;
    const catObj = catById.get(item.cat);
    const pinned = pinnedIds.has(item.id);
    const selected = state.item === item.id;
    const bMeta = blessingNodeByItemId.get(item.id);
    const eqObj = item.equipKey ? equipByKey.get(item.equipKey) : null;
    const isAnt = item.cat === 'antique' && isAntiqueEquip(eqObj);

    const chips = [];
    if (showCatBadge && catObj) {
      chips.push('<button type="button" class="jump-chip" data-jump-cat="' + esc(catObj.id) + '">' + esc(catObj.name) + '</button>');
    }
    const heroName = item.hero || item.refHero || '';
    if (heroName && !hideHeroChip) {
      chips.push(
        '<button type="button" class="jump-chip jump-chip--hero" data-jump-hero="' + esc(heroName) + '" title="查看英雄专题">' +
          renderHeroAvatar(heroName, 'hero-avatar-chip', 22, 13) +
          '<span>' + highlightText(heroName, tokens) + '</span>' +
        '</button>'
      );
    } else if (item.cat === 'souvenir_effect' && !item.hero) {
      const svAcc = getSouvenirHeroAccess(item);
      chips.push('<span class="tag-static">通用纪念品（' + svAcc.all.length + ' 英雄可刷）</span>');
    }

    if (bMeta) {
      chips.push('<span class="tag-static">分支：' + esc(bMeta.trackName) + '</span>');
      chips.push('<span class="tag-static">消耗 ' + bMeta.cost + ' 点</span>');
    }

    if (eqObj) {
      if (eqObj.cost > 0) {
        chips.push('<span class="tag-static">' + (referencePrice(eqObj) ? '配置标价 ' : '总价 ') + formatNumber(eqObj.cost) + ' 金</span>');
      }
      if (isAnt && ACHIEVEMENT_ANTIQUE_KEYS.has(eqObj.key)) {
        chips.push('<span class="tag-static tag-static--gold">打造古董成就</span>');
      }
      if (eqObj.heroPools && eqObj.heroPools.length) {
        chips.push('<span class="tag-static">' + eqObj.heroPools.length + ' 名英雄古董池</span>');
      }
    }

    if (item.target && !hideTargetChip) {
      if (item.cat === 'souvenir_affix' && item.ref) {
        chips.push(
          '<button type="button" class="jump-chip jump-chip--souvenir" data-inspect="' + esc(item.ref) + '" title="跳转至对应纪念品">' +
            '纪念品：' + highlightText(item.target, tokens) +
          '</button>'
        );
        if (item.refSkillHero && item.refSkillName) {
          chips.push(
            '<button type="button" class="jump-chip" data-filter-skill="' + esc(item.refSkillHero) + '||' + esc(item.refSkillName) + '" title="同时影响该英雄技能，点击跳转">' +
              '技能：' + esc(item.refSkillHero) + ' - ' + esc(item.refSkillName) +
            '</button>'
          );
        }
      } else if (item.cat === 'hero_skill' && item.hero) {
        chips.push(
          '<button type="button" class="jump-chip" data-filter-skill="' + esc(item.hero) + '||' + esc(item.target) + '" title="按此技能筛选">' +
            highlightText(item.target, tokens) +
          '</button>'
        );
        if (item.pool === 'Scepter') {
          chips.push('<span class="tag-static tag-static--gold">神杖池</span>');
        }
      } else if (!bMeta && item.cat !== 'tarot' && (!showCatBadge || !catObj || item.target !== catObj.name)) {
        chips.push('<span class="tag-static">' + highlightText(item.target, tokens) + '</span>');
      }
    }

    if (item.cat === 'souvenir_effect') {
      const linked = affixesBySouvenirId.get(item.id) || [];
      if (linked.length) {
        chips.push('<button type="button" class="jump-chip" data-inspect="' + esc(item.id) + '">关联 ' + linked.length + ' 条镶嵌词条</button>');
      }
    }

    if (item.cat === 'tarot') {
      if (item.desc === PENDING_TAROT_TEXT) {
        chips.push('<span class="tag-static">效果暂缺</span>');
      } else {
        chips.push(item.permanent
          ? '<span class="tag-static tag-static--gold">本局持续</span>'
          : '<span class="tag-static">下一关 / 单次生效</span>');
      }
      if (item.artStatus === 'temp') {
        chips.push('<span class="tag-static">临时贴图</span>');
      } else if (item.artStatus === 'missing') {
        chips.push('<span class="tag-static">无配置牌面</span>');
      }
    }

    if (item.cat === 'eldritch' && item.perRarity) {
      chips.push('<span class="tag-static">每升 1 档稀有度 ' + esc(item.perRarity + (item.unit || '')) + '</span>');
    }

    if (item.dropDisabled) {
      chips.push('<span class="faction-pill faction-pill--warn">常规掉落已禁用</span>');
    }

    const seenChipText = new Set();
    const uniqueChips = chips.filter((chipHtml) => {
      const plain = chipHtml.replace(/<[^>]+>/g, '').trim();
      if (!plain || seenChipText.has(plain)) return false;
      seenChipText.add(plain);
      return true;
    });

    const compactConflictText = (() => {
      if (!item.conflictNote) return '';
      const m = item.conflictNote.match(/游戏内选项说明写(「[^」]+」)/);
      if (!m) return item.conflictNote;
      return opts && opts.inEventCat
        ? '游戏内原文：' + m[1]
        : '游戏内原文：' + m[1] + '（本页按配置显示）';
    })();

    const extraNoteHtml = (compactConflictText ? '<p class="inline-cal-note is-warn">' + esc(compactConflictText) + '</p>' : '')
      + (item.calNote ? '<p class="inline-cal-note">' + esc(item.calNote) + '</p>' : '');

    const displayTitle = item.locName ? item.locName + '（' + item.name + '）' : item.name;
    const svHeroesHtml = item.cat === 'souvenir_effect' && !item.hero && !hideHeroChip
      ? '<div class="souvenir-hero-block">' + renderSouvenirHeroLayersHtml(item, tokens, false) + '</div>'
      : '';

    return (
      '<article class="ledger-row' + (selected ? ' is-selected' : '') + '" data-item-id="' + esc(item.id) + '">' +
        '<div class="entry-media">' + renderEntryMedia(item, false) + '</div>' +
        '<div class="ledger-body">' +
          '<div class="ledger-head">' +
            '<span class="ledger-seq">#' + item.seq + '</span>' +
            '<button type="button" class="ledger-title-btn" data-inspect="' + esc(item.id) + '">' +
              highlightText(displayTitle, tokens) +
            '</button>' +
          '</div>' +
          (uniqueChips.length ? '<div class="ledger-chips">' + uniqueChips.join('') + '</div>' : '') +
          (isAnt ? renderAntiqueInlineHeroes(item, eqObj, tokens) : '') +
          renderDescriptionHtml(item, tokens) +
          extraNoteHtml +
          (eqObj && eqObj.recipe ? renderInlineRecipeHtml(eqObj.key) : '') +
          renderAttributesHtml(item, tokens, state.tier, false) +
          svHeroesHtml +
        '</div>' +
        '<div class="ledger-actions">' +
          (isAnt ? renderOwnedToggleButton(eqObj.key, '') : '') +
          '<button type="button" class="btn btn--quiet" data-inspect="' + esc(item.id) + '">详情</button>' +
          (eqObj
            ? '<button type="button" class="btn btn--quiet" data-equip-to-build="' + esc(eqObj.key) + '">加入Build</button>'
            : '') +
          '<button type="button" class="btn btn--quiet pin-btn" data-pin="' + esc(item.id) + '" aria-pressed="' + (pinned ? 'true' : 'false') + '">' +
            (pinned ? '已收藏' : '收藏') +
          '</button>' +
        '</div>' +
      '</article>'
    );
  }

  function renderTierFocusControl() {
    const opts = [
      [0, '全部品质'],
      [1, '普通'],
      [2, '罕见'],
      [3, '稀有'],
      [4, '传说'],
      [5, '远古'],
    ];
    return (
      '<div class="filter-group">' +
        '<span class="filter-label">档位高亮</span>' +
        '<div class="seg-group" role="group" aria-label="高亮指定档位列">' +
          opts.map(([val, label]) => (
            '<button type="button" class="seg-btn" data-set-tier="' + val + '" aria-pressed="' + (state.tier === val ? 'true' : 'false') + '">' +
              (val > 0 ? '<span class="tier-th-inner">' + renderTierCog(val) + label + '</span>' : label) +
            '</button>'
          )).join('') +
        '</div>' +
      '</div>'
    );
  }

  function renderEmptyState(title, desc, actionLabel, actionAttr) {
    const widenBtn = state.q && state.q.trim() && state.view !== 'all'
      ? '<button type="button" class="btn btn--primary" data-widen-search="1">全站搜索“' + esc(state.q.trim()) + '”</button>'
      : '';
    return (
      '<div class="empty-state" role="status">' +
        '<h2 class="empty-state-title">' + esc(title) + '</h2>' +
        '<p class="empty-state-desc">' + esc(desc) + '</p>' +
        ((widenBtn || actionLabel)
          ? '<div class="view-header-tools">' +
              widenBtn +
              (actionLabel ? '<button type="button" class="btn" ' + actionAttr + '>' + esc(actionLabel) + '</button>' : '') +
            '</div>'
          : '') +
      '</div>'
    );
  }

  function clearChunkObserver() {
    if (listObserver) {
      listObserver.disconnect();
      listObserver = null;
    }
  }

  function mountChunkedList(containerEl, footerEl, list, renderFn) {
    clearChunkObserver();
    currentRenderList = list;
    renderedCount = 0;

    function appendBatch(count) {
      const end = Math.min(renderedCount + count, currentRenderList.length);
      if (end <= renderedCount) return;
      const fragHtml = [];
      for (let i = renderedCount; i < end; i++) {
        fragHtml.push(renderFn(currentRenderList[i], i));
      }
      containerEl.insertAdjacentHTML('beforeend', fragHtml.join(''));
      renderedCount = end;
      updateFooter();
    }

    function updateFooter() {
      const remain = currentRenderList.length - renderedCount;
      if (remain <= 0) {
        footerEl.innerHTML = '<span class="section-meta">已显示全部 ' + formatNumber(currentRenderList.length) + ' 条</span>';
        clearChunkObserver();
        return;
      }
      footerEl.innerHTML =
        '<div class="view-header-tools">' +
          '<button type="button" class="btn btn--quiet" id="load-next-batch-btn">已显示 ' + formatNumber(renderedCount) + ' / ' + formatNumber(currentRenderList.length) + ' 条，再加载 ' + Math.min(BATCH_SIZE, remain) + ' 条</button>' +
          '<button type="button" class="btn btn--quiet" id="load-all-batch-btn">显示剩余全部（' + formatNumber(remain) + ' 条）</button>' +
        '</div>';

      const nextBtn = document.getElementById('load-next-batch-btn');
      const allBtn = document.getElementById('load-all-batch-btn');
      if (nextBtn) nextBtn.addEventListener('click', () => appendBatch(BATCH_SIZE));
      if (allBtn) allBtn.addEventListener('click', () => appendBatch(currentRenderList.length));
    }

    appendBatch(BATCH_SIZE);

    if (currentRenderList.length > renderedCount && 'IntersectionObserver' in window) {
      listObserver = new IntersectionObserver((entries) => {
        if (entries.some((e) => e.isIntersecting)) appendBatch(BATCH_SIZE);
      }, { rootMargin: '280px 0px' });
      listObserver.observe(footerEl);
    }
  }

  function filterItems(sourceList, tokens) {
    if (!tokens.length) return sourceList;
    return sourceList.filter((item) => tokens.every((t) => item._hay.includes(t)));
  }

  // ==================== VIEWS ====================

  // ==================== MATCH REPORT VIEW (#view=report) & VBKV DECODER ====================

  const RC_HEROES = REPORT_CATALOG.heroes || {};
  const RC_ITEMS = REPORT_CATALOG.items || {};
  const RC_ENTRIES = REPORT_CATALOG.entries || {};
  const CDR_EQUIPMENT_RATES = {
    item_octarine_core: { name: '玲珑心', pct: 20 },
    item_dc_spell_prism: { name: '法术棱镜', pct: 20 },
    item_dc_quickening_charm: { name: '加速护符', pct: 12 },
    item_preserved_skull: { name: '坚韧之颅（光环）', pct: 10 },
    item_longclaws_amulet: { name: '长爪护符', pct: 8 },
  };
  const REPORT_RANK_LABELS = { 1: '普通', 2: '罕见', 3: '稀有', 4: '传说', 5: '远古' };
  const REPORT_RARITY_KEYS = { 1: 'common', 2: 'uncommon', 3: 'rare', 4: 'legendary', 5: 'ancient' };

  let crc32Table = null;
  function getCrc32Table() {
    if (crc32Table) return crc32Table;
    crc32Table = new Uint32Array(256);
    for (let i = 0; i < 256; i++) {
      let c = i;
      for (let b = 0; b < 8; b++) {
        c = (c & 1) ? (0xedb88320 ^ (c >>> 1)) : (c >>> 1);
      }
      crc32Table[i] = c >>> 0;
    }
    return crc32Table;
  }

  function computeCrc32(bytes) {
    const tbl = getCrc32Table();
    let crc = 0xffffffff;
    for (let i = 0; i < bytes.length; i++) {
      crc = tbl[(crc ^ bytes[i]) & 0xff] ^ (crc >>> 8);
    }
    return (~crc) >>> 0;
  }

  function decodeVbkvBase64(b64) {
    if (!b64 || typeof b64 !== 'string') throw new Error('活动表 Base64 为空。');
    if (/\s/.test(b64)) throw new Error('活动表 Base64 包含空白字符。');
    const bin = atob(b64);
    if (bin.length < 9 || bin.length > 2 * 1024 * 1024) throw new Error('VBKV 长度无效。');
    const bytes = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
    if (bytes[0] !== 0x56 || bytes[1] !== 0x42 || bytes[2] !== 0x4b || bytes[3] !== 0x56) {
      throw new Error('活动表缺少 VBKV 文件头。');
    }
    const dv = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    const expectedCrc = dv.getUint32(4, true);
    const payload = bytes.subarray(8);
    if (computeCrc32(payload) !== expectedCrc) {
      throw new Error('活动表 CRC32 校验失败，未导入。');
    }
    const utf8 = new TextDecoder('utf-8', { fatal: true });
    let off = 0;
    function readString() {
      let end = off;
      while (end < payload.length && payload[end] !== 0) end++;
      if (end >= payload.length) throw new Error('VBKV 字符串未结束。');
      const s = utf8.decode(payload.subarray(off, end));
      off = end + 1;
      return s;
    }
    function readObject(depth) {
      if (depth > 48) throw new Error('VBKV 嵌套过深。');
      const obj = {};
      while (true) {
        if (off >= payload.length) throw new Error('VBKV 对象被截断。');
        const type = payload[off++];
        if (type === 11) return obj;
        const key = readString();
        if (type === 0) {
          obj[key] = readObject(depth + 1);
        } else if (type === 1) {
          obj[key] = readString();
        } else if (type === 2) {
          if (off + 4 > payload.length) throw new Error('VBKV Int32 截断。');
          obj[key] = dv.getInt32(8 + off, true);
          off += 4;
        } else if (type === 3) {
          if (off + 4 > payload.length) throw new Error('VBKV Float32 截断。');
          const f = dv.getFloat32(8 + off, true);
          if (!Number.isFinite(f)) throw new Error('VBKV 含非有限数值。');
          obj[key] = f;
          off += 4;
        } else if (type === 7) {
          if (off + 8 > payload.length) throw new Error('VBKV UInt64 截断。');
          const lo = dv.getUint32(8 + off, true);
          const hi = dv.getUint32(8 + off + 4, true);
          obj[key] = hi * 4294967296 + lo;
          off += 8;
        } else {
          throw new Error('暂不支持的 VBKV 字段类型：' + type);
        }
      }
    }
    const root = readObject(0);
    if (off !== payload.length) throw new Error('VBKV 对象结束后仍有多余字节。');
    return root;
  }

  function indexedObjectRows(parentObj, key) {
    const sub = parentObj && parentObj[key];
    if (!sub || typeof sub !== 'object' || Array.isArray(sub)) return [];
    return Object.keys(sub)
      .filter((k) => /^\d+$/.test(k))
      .map((k) => ({ index: parseInt(k, 10), row: sub[k] }))
      .sort((a, b) => a.index - b.index);
  }

  function toFlag(v) {
    if (v === true || v === 1) return true;
    if (v === false || v === 0) return false;
    return null;
  }

  function resolveCodexEquip(rawKey) {
    if (!rawKey) return null;
    const k = String(rawKey).toLowerCase();
    if (equipByKey.has(k)) return equipByKey.get(k);
    if (k.startsWith('item_') && !k.startsWith('item_dc_')) {
      const dc = 'item_dc_' + k.slice(5);
      if (equipByKey.has(dc)) return equipByKey.get(dc);
    }
    if (k.startsWith('item_dc_')) {
      const base = 'item_' + k.slice(8);
      if (equipByKey.has(base)) return equipByKey.get(base);
    }
    return null;
  }

  function rcLookup(key) {
    if (!key) return null;
    return RC_ENTRIES[String(key).toLowerCase()] || null;
  }

  function rcName(key, fallback) {
    if (!key) return fallback || '';
    const k = String(key).toLowerCase();
    const eq = resolveCodexEquip(k);
    if (eq) return eq.name;
    const ent = RC_ENTRIES[k];
    if (ent && ent.n) return ent.n;
    if (ENEMY_UNITS[k] && ENEMY_UNITS[k].name) return ENEMY_UNITS[k].name;
    const heroMatch = Object.values(RC_HEROES).find((h) => h.k && h.k.toLowerCase() === k);
    if (heroMatch) return heroMatch.n;
    return fallback || key;
  }

  function rcIconKey(key) {
    if (!key) return '';
    const k = String(key).toLowerCase();
    const eq = resolveCodexEquip(k);
    if (eq && eq.icon) return eq.icon;
    const ent = RC_ENTRIES[k];
    if (ent && ent.ic) return ent.ic;
    if (SKILL_ICONS[k]) return SKILL_ICONS[k];
    return '';
  }

  function normalizeMatchReport(raw, sourceLabel) {
    if (!raw || typeof raw !== 'object') throw new Error('战报 JSON 格式无效。');
    const matchId = raw.match_id != null ? String(raw.match_id) : '';
    if (!matchId || !/^\d+$/.test(matchId)) throw new Error('战报缺少有效的比赛号（match_id）。');

    // Case 1: Pre-extracted settlement.json format
    if (raw.event && (raw.event.event_name === 'dark_carnival' || raw.guide_format === 'midway-build-basic-v1' && raw.coverage === 'basic') && Array.isArray(raw.players)) {
      if (!raw.players.length) throw new Error('战报 JSON 缺少玩家列表。');
      const portable = ['midway-settlement-v1','midway-build-basic-v1'].includes(raw.guide_format);
      const basic = portable && raw.coverage === 'basic';
      const sources = list => {
        if (!portable || list == null) return [];
        if (!Array.isArray(list)) throw Error('战报文件的统计来源列表无效。');
        return list.map(x => {
          if (!x || !Number.isFinite(x.value) || x.value < 0) throw Error('战报文件的统计来源缺少有效数值。');
          return {unitKey:String(x.unit || ''), abilityKey:String(x.ability || ''), isHero:toFlag(x.is_hero), value:x.value};
        });
      };
      const players = raw.players.map((p) => {
        const items = (p.items || []).map((it, idx) => ({
          recordIndex: it.list_order != null ? Number(it.list_order) : idx + 1,
          key: it.name || '',
          itemId: portable && it.item_id != null ? Number(it.item_id) : null,
          slot: it.slot != null ? Number(it.slot) : -1,
          level: it.level != null ? Number(it.level) : null,
          isSouvenir: Boolean(it.souvenir),
          affixesKnown: it.affixes_known ?? Array.isArray(it.affixes),
          affixes: Array.isArray(it.affixes) ? it.affixes.map((a, aIdx) => ({
            entryNumber: a.entry_number != null ? Number(a.entry_number) : aIdx + 1,
            key: a.name || '',
            level: a.level != null ? Number(a.level) : null,
            bonusPct: a.bonus_pct != null ? Number(a.bonus_pct) : null,
            socketIndex: a.socket_index ?? null,
            eldritchKey: a.eldritch_affix || '',
          })) : [],
        }));
        return {
          slot: Number(p.player_slot),
          heroId: Number(p.hero_id || 0),
          level: p.level != null ? Number(p.level) : null,
          heroDamage: p.hero_damage != null ? Number(p.hero_damage) : null,
          unitDamage: p.unit_damage != null ? Number(p.unit_damage) : null,
          bossDamage: p.boss_damage != null ? Number(p.boss_damage) : null,
          healing: p.healing != null ? Number(p.healing) : null,
          damageTaken: p.damage_taken != null ? Number(p.damage_taken) : null,
          creepKills: p.creep_kills != null ? Number(p.creep_kills) : null,
          captainKills: p.captain_kills != null ? Number(p.captain_kills) : null,
          eliteKills: p.elite_kills != null ? Number(p.elite_kills) : null,
          deaths: p.deaths != null ? Number(p.deaths) : null,
          cogs: p.tickets_earned != null ? Number(p.tickets_earned) : null,
          blessingPoints: p.active_blessing_points != null ? Number(p.active_blessing_points) : null,
          hasScepter: toFlag(p.has_scepter),
          hasShard: toFlag(p.has_shard),
          abilities: (p.abilities || []).map((ab) => ({ key: ab.name || '', level: ab.level != null ? Number(ab.level) : null })),
          items,
          damageSources: sources(p.damage_sources),
          healingSources: sources(p.healing_sources),
          bossSources: sources(p.boss_sources),
        };
      }).sort((a, b) => a.slot - b.slot);

      const rounds = (raw.rounds || []).map((r) => {
        const pGold = {};
        if (r.player_gold && typeof r.player_gold === 'object') {
          Object.keys(r.player_gold).forEach((k) => { pGold[k] = Number(r.player_gold[k] || 0); });
        }
        const rewards = [];
        if (r.objective_rewards && typeof r.objective_rewards === 'object') {
          Object.keys(r.objective_rewards).forEach((ps) => {
            const rw = r.objective_rewards[ps] || {};
            const itemRws = indexedObjectRows(rw, 'item').map((x) => ({ key: x.row.name || '', level: x.row.level != null ? Number(x.row.level) : null }));
            const augRws = indexedObjectRows(rw, 'augment').map((x) => ({ key: x.row.name || '', level: x.row.level != null ? Number(x.row.level) : null }));
            rewards.push({
              playerSlot: parseInt(ps, 10),
              option: rw.option || '',
              gold: rw.gold_reward != null ? Number(rw.gold_reward) : 0,
              items: itemRws,
              augments: augRws,
            });
          });
        }
        return {
          number: Number(r.round),
          encounterKey: r.encounter_name || '',
          stars: r.stars_earned != null ? Number(r.stars_earned) : null,
          maxStars: r.max_stars != null ? Number(r.max_stars) : null,
          teamGold: r.gold_earned != null ? Number(r.gold_earned) : null,
          objective: r.objective != null ? Number(r.objective) : 0,
          objectiveResult: r.objective_result != null ? Number(r.objective_result) : 0,
          npcKey: r.objective_event_npc || '',
          playerGold: pGold,
          rewards,
        };
      }).sort((a, b) => a.number - b.number);

      return {
        matchId,
        sourceLabel: sourceLabel || '本地结算 JSON',
        coverage: basic ? 'basic' : 'detailed',
        isConfirmedMidway:raw.guide_format!=='midway-build-basic-v1',
        metadataVersion:raw.metadata_version??null,eventId:raw.event_id??null,replayBuild:raw.replay_build??null,providerPatch:raw.provider_patch??null,
        detailNotice: basic ? '此文件仅含基础战绩，没有活动结算明细。' : '',
        won: toFlag(raw.event.won_game),
        durationSeconds: raw.event.game_time != null ? Number(raw.event.game_time) : null,
        ascensionLevel: readAscension(raw.event.ascension_level),
        startedAt: raw.start_time != null ? Number(raw.start_time) : null,
        roundsPlayed: rounds.length,
        players,
        rounds,
        accolades: (raw.accolades || []).map((a) => ({ playerSlot: Number(a.player_id), key: a.accolade || '' })),
      };
    }

    // Case 2: OpenDota ?meta=1 JSON (with optional VBKV event_game_custom_table)
    if (!Array.isArray(raw.players) || !raw.players.length) {
      throw new Error('战报 JSON 缺少玩家列表。');
    }
    const rosterBySlot = new Map();
    let sawCarnival = false;
    let agreedWon = null;
    let allWonAgree = true;
    const basicPlayers = raw.players.map((p) => {
      const slot = Number(p.player_slot);
      if (p.item_neutral === 12422) sawCarnival = true;
      const cw = p.custom_game && toFlag(p.custom_game.winner);
      if (cw == null) allWonAgree = false;
      else if (agreedWon == null) agreedWon = cw;
      else if (agreedWon !== cw) allWonAgree = false;
      const items = [];
      for (let i = 0; i < 9; i++) {
        const numId = p[i < 6 ? 'item_' + i : 'backpack_' + (i - 6)];
        if (numId > 0 && numId !== 12422) {
          items.push({
            recordIndex: i + 1,
            key: RC_ITEMS[String(numId)] || '',
            itemId: Number(numId),
            slot: i,
            level: null,
            isSouvenir: false,
            affixes: [],
          });
        }
      }
      const pl = {
        slot,
        heroId: Number(p.hero_id || 0),
        level: p.level != null ? Number(p.level) : null,
        heroDamage: null,
        unitDamage: null,
        bossDamage: null,
        healing: null,
        damageTaken: null,
        creepKills: null,
        captainKills: null,
        eliteKills: null,
        deaths: p.deaths != null ? Number(p.deaths) : null,
        cogs: null,
        blessingPoints: null,
        hasScepter: p.aghanims_scepter ? true : (items.some((x) => x.itemId === 108) ? true : null),
        hasShard: p.aghanims_shard ? true : null,
        abilities: [],
        items,
        damageSources: [],
        healingSources: [],
        bossSources: [],
      };
      rosterBySlot.set(slot, pl);
      return pl;
    }).sort((a, b) => a.slot - b.slot);

    const metaWrap = raw.metadata && typeof raw.metadata === 'object' ? raw.metadata : null;
    const metaFile = metaWrap && metaWrap.data && typeof metaWrap.data === 'object' ? metaWrap.data : null;
    const metaInner = metaFile && metaFile.metadata && typeof metaFile.metadata === 'object' ? metaFile.metadata : null;
    const b64 = metaInner && typeof metaInner.event_game_custom_table === 'string' ? metaInner.event_game_custom_table : '';

    if (!b64) {
      if ((raw.game_mode != null && raw.game_mode !== 19) || (raw.lobby_type != null && raw.lobby_type !== 12)) {
        throw new Error('这是其他模式的战绩，不属于迷乱奇境。');
      }
      const errMsg = metaWrap && metaWrap.error === 'no gcdata'
        ? 'OpenDota 尚无本场录像定位信息，当前仅显示基础装备与英雄阵容；可稍后重查或导入完整结算 JSON。'
        : '当前仅取得基础战绩（不含活动 VBKV 强化表）；可导入包含完整结算的 JSON 补全。';
      return {
        matchId,
        sourceLabel: sourceLabel || 'OpenDota 基础战绩',
        coverage: 'basic',
        isConfirmedMidway:sawCarnival,
        detailNotice: errMsg,
        won: allWonAgree && sawCarnival ? agreedWon : null,
        durationSeconds: raw.duration != null ? Number(raw.duration) : null,
        ascensionLevel: null,
        startedAt: raw.start_time != null ? Number(raw.start_time) : null,
        roundsPlayed: 0,
        players: basicPlayers,
        rounds: [],
        accolades: [],
      };
    }

    if (metaFile.version !== 3) throw new Error('暂不支持的赛后元数据版本：' + metaFile.version);
    if (metaInner.primary_event_id !== 54) throw new Error('该比赛元数据不属于迷乱奇境（event_id=' + metaInner.primary_event_id + '）。');

    const decoded = decodeVbkvBase64(b64);
    const ev = decoded.dark_carnival_event_metadata;
    if (!ev || ev.event_name !== 'dark_carnival') throw new Error('未找到迷乱奇境活动结算（dark_carnival）。');

    const readSources = (pObj, listKey, valKey) => indexedObjectRows(pObj, listKey).map((x) => ({
      unitKey: x.row.unit || '',
      abilityKey: x.row.ability || '',
      isHero: toFlag(x.row.is_hero),
      value: Number(x.row[valKey] || 0),
    }));

    const detailedPlayers = indexedObjectRows(ev, 'player_list').map(({ index: slot, row: p }) => {
      const base = rosterBySlot.get(slot);
      const items = indexedObjectRows(p, 'item_list').map(({ index: recIdx, row: it }) => ({
        recordIndex: recIdx,
        key: it.name || '',
        itemId: null,
        slot: it.slot != null ? Number(it.slot) : -1,
        level: it.level != null ? Number(it.level) : null,
        isSouvenir: Boolean(it.souvenir),
        affixes: indexedObjectRows(it, 'affix_list').map(({ index: entryNo, row: a }) => ({
          entryNumber: entryNo,
          key: a.name || '',
          level: a.level != null ? Number(a.level) : null,
          bonusPct: a.bonus_pct != null ? Number(a.bonus_pct) : 0,
          eldritchKey: a.eldritch_affix || '',
        })),
      }));
      return {
        slot,
        heroId: base ? base.heroId : 0,
        level: base ? base.level : null,
        heroDamage: p.hero_damage != null ? Number(p.hero_damage) : null,
        unitDamage: p.unit_damage != null ? Number(p.unit_damage) : null,
        bossDamage: p.boss_damage != null ? Number(p.boss_damage) : null,
        healing: p.healing != null ? Number(p.healing) : null,
        damageTaken: p.damage_taken != null ? Number(p.damage_taken) : null,
        creepKills: p.creep_kills != null ? Number(p.creep_kills) : null,
        captainKills: p.captain_kills != null ? Number(p.captain_kills) : null,
        eliteKills: p.elite_kills != null ? Number(p.elite_kills) : null,
        deaths: p.deaths != null ? Number(p.deaths) : null,
        cogs: p.tickets_earned != null ? Number(p.tickets_earned) : null,
        blessingPoints: p.active_blessing_points != null ? Number(p.active_blessing_points) : null,
        hasScepter: toFlag(p.has_scepter),
        hasShard: toFlag(p.has_shard),
        abilities: indexedObjectRows(p, 'ability_list').map((x) => ({
          key: x.row.name || '',
          level: x.row.level != null ? Number(x.row.level) : null,
        })),
        items,
        damageSources: readSources(p, 'damage_list', 'damage'),
        healingSources: readSources(p, 'healing_list', 'healing'),
        bossSources: readSources(p, 'boss_damage_list', 'damage'),
      };
    });

    const detailedRounds = indexedObjectRows(ev, 'round_list').map(({ row: r }) => {
      const pGold = {};
      indexedObjectRows(r, 'player_gold').forEach((x) => { pGold[String(x.index)] = Number(x.row || 0); });
      const rewards = indexedObjectRows(r, 'objective_rewards').map(({ index: ps, row: rw }) => ({
        playerSlot: ps,
        option: rw.option || '',
        gold: rw.gold_reward != null ? Number(rw.gold_reward) : 0,
        items: indexedObjectRows(rw, 'item').map((x) => ({ key: x.row.name || '', level: x.row.level != null ? Number(x.row.level) : null })),
        augments: indexedObjectRows(rw, 'augment').map((x) => ({ key: x.row.name || '', level: x.row.level != null ? Number(x.row.level) : null })),
      }));
      return {
        number: Number(r.round),
        encounterKey: r.encounter_name || '',
        stars: r.stars_earned != null ? Number(r.stars_earned) : null,
        maxStars: r.max_stars != null ? Number(r.max_stars) : null,
        teamGold: r.gold_earned != null ? Number(r.gold_earned) : null,
        objective: r.objective != null ? Number(r.objective) : 0,
        objectiveResult: r.objective_result != null ? Number(r.objective_result) : 0,
        npcKey: r.objective_event_npc || '',
        playerGold: pGold,
        rewards,
      };
    }).sort((a, b) => a.number - b.number);

    const accolades = indexedObjectRows(ev, 'accolade_list').map(({ row: a }) => ({
      playerSlot: Number(a.player_id),
      key: a.accolade || '',
    }));

    return {
      matchId,
      sourceLabel: sourceLabel || 'OpenDota 完整结算',
      coverage: 'detailed',
      isConfirmedMidway:true,metadataVersion:metaFile.version,eventId:metaInner.primary_event_id,providerPatch:raw.patch??null,
      detailNotice: '',
      won: toFlag(ev.won_game),
      durationSeconds: ev.game_time != null ? Number(ev.game_time) : (raw.duration != null ? Number(raw.duration) : null),
      ascensionLevel: readAscension(ev.ascension_level),
      startedAt: raw.start_time != null ? Number(raw.start_time) : null,
      roundsPlayed: detailedRounds.length,
      players: detailedPlayers,
      rounds: detailedRounds,
      accolades,
    };
  }

  const reportState = {
    reports: [],
    activeMatchId: '',
    activeSlot: 1,
    activeTab: 'loadout', // loadout | combat | rounds
    matchInput: '',
    sourceUrl: '',
    statusText: '',
    statusKind: '',       // '' | 'error'
    loading: false,
    highlightedSlot: null,
  };

  function loadLocalReports() {
    let stored = [];
    try {
      const raw = localStorage.getItem(REPORTS_STORAGE_KEY);
      if (raw) {
        const arr = JSON.parse(raw);
        if (Array.isArray(arr)) {
          stored = arr.filter((r) => r && !r.isSample && r.matchId && Array.isArray(r.players) && r.players.length);
        }
      }
    } catch { /* ignore */ }

    const merged = [];
    const seen = new Set();
    stored.forEach((r) => {
      if (!seen.has(r.matchId)) {
        seen.add(r.matchId);
        merged.push(r);
      }
    });
    reportState.reports = merged;
    if (merged.length) {
      reportState.activeMatchId = merged[0].matchId;
      const defaultP = merged[0].players.find((p) => p.slot === 1) || merged[0].players[0];
      reportState.activeSlot = defaultP ? defaultP.slot : 0;
    }
  }

  function persistReports() {
    try {
      const userReports = reportState.reports.slice(0, 10);
      localStorage.setItem(REPORTS_STORAGE_KEY, JSON.stringify(userReports));
    } catch { /* ignore */ }
  }

  function upsertReport(report) {
    const idx = reportState.reports.findIndex((r) => r.matchId === report.matchId);
    if (idx >= 0) reportState.reports[idx] = report;
    else reportState.reports.unshift(report);
    reportState.activeMatchId = report.matchId;
    const p = report.players.find((x) => x.slot === reportState.activeSlot) || report.players[0];
    reportState.activeSlot = p ? p.slot : 0;
    reportState.highlightedSlot = null;
    persistReports();
  }

  loadLocalReports();

  function formatDurationMMSS(sec) {
    if (sec == null || !Number.isFinite(sec)) return '时长未知';
    const total = Math.max(0, Math.round(sec));
    const h = Math.floor(total / 3600);
    const m = Math.floor((total % 3600) / 60);
    const s = total % 60;
    const mm = String(m).padStart(2, '0');
    const ss = String(s).padStart(2, '0');
    return h > 0 ? h + ':' + mm + ':' + ss : mm + ':' + ss;
  }

  function computeEquipmentCdrSummary(equipKeys) {
    const hits = [];
    let remain = 1;
    equipKeys.forEach((k) => {
      const info = CDR_EQUIPMENT_RATES[String(k || '').toLowerCase()];
      if (!info) return;
      hits.push(info.name + ' ' + info.pct + '%');
      remain *= (1 - info.pct / 100);
    });
    if (!hits.length) return '';
    const totalPct = Math.round((1 - remain) * 1000) / 10;
    return '装备通用冷却缩减：' + hits.join(' + ') + '（乘算约 -' + totalPct + '%）';
  }

  function formatReportSignedNum(num, isNeg, isPct) {
    const rounded = Math.round(Math.abs(num) * 10) / 10;
    const txt = Math.abs(rounded - Math.round(rounded)) < 1e-6 ? String(Math.round(rounded)) : String(rounded);
    const sign = isNeg || num < 0 ? '-' : '+';
    return sign + txt + (isPct ? '%' : '');
  }

  function isNegativeReportProp(propKey, label) {
    const pk = String(propKey || '').toLowerCase();
    const lb = String(label || '');
    return pk.includes('cooldown') || pk.includes('manacost') || lb.includes('降低') || lb.includes('减少') || lb.includes('缩减');
  }

  function buildReportHeroPresentation(report, player) {
    const hInfo = RC_HEROES[String(player.heroId)] || null;
    const heroName = hInfo ? hInfo.n : ('英雄 #' + player.heroId);
    const teamTotalDamage = report.players.reduce((acc, pl) => acc + ((pl.heroDamage || 0) + (pl.unitDamage || 0)), 0);
    const totalDamage = player.heroDamage != null || player.unitDamage != null
      ? (player.heroDamage || 0) + (player.unitDamage || 0)
      : null;
    const teamSharePct = totalDamage != null && teamTotalDamage > 0 ? (totalDamage / teamTotalDamage * 100) : null;
    const teamShareText = teamSharePct != null ? '占全队 ' + teamSharePct.toFixed(1) + '%' : '';

    const souvenirs = [];
    const mainItems = [];
    const eldritchItems = [];
    const overviewMap = new Map(); // groupKey -> { category, name, iconKey, rows, carrierMap, propTotals }

    function ensureGroup(category, targetKey, fallbackName) {
      const gKey = category + '||' + (targetKey || fallbackName);
      let g = overviewMap.get(gKey);
      if (!g) {
        const displayName = targetKey ? rcName(targetKey, fallbackName) : fallbackName;
        g = {
          category,
          name: displayName,
          iconKey: targetKey ? rcIconKey(targetKey) : '',
          rows: [],
          carrierMap: new Map(),
          propTotals: new Map(),
        };
        overviewMap.set(gKey, g);
      }
      return g;
    }

    (player.items || []).forEach((it) => {
      const itemKey = it.key || (it.itemId ? RC_ITEMS[String(it.itemId)] : '') || '';
      const eq = resolveCodexEquip(itemKey);
      const ent = rcLookup(itemKey);
      const itemName = eq ? eq.name : (ent ? ent.n : (itemKey || ('物品 #' + (it.itemId || '?'))));
      const itemIcon = eq ? eq.icon : (ent && ent.ic ? ent.ic : '');

      if (it.isSouvenir) {
        souvenirs.push({
          key: itemKey,
          name: itemName,
          desc: ent && ent.d ? ent.d : '',
          iconKey: itemIcon,
        });
        return;
      }

      const slotLabel = it.slot >= 0 && it.slot < 6
        ? '装备栏 ' + (it.slot + 1)
        : (it.slot >= 6 && it.slot < 9 ? '背包 ' + (it.slot - 5) : '栏位 ' + it.slot);

      const affixRows = (it.affixes || []).map((af) => {
        const afEnt = rcLookup(af.key);
        const afKeyLow = String(af.key || '').toLowerCase();
        const isEldritch = (afEnt && afEnt.p === 'Eldritch') || afKeyLow.includes('_affix_eldritch_');
        const level = af.level != null ? af.level : 1;
        const rarKey = isEldritch ? 'eldritch' : (REPORT_RARITY_KEYS[level] || 'common');
        const rankBadge = isEldritch ? '邪异' : (REPORT_RANK_LABELS[level] || (level + ' 级'));
        const bonusPct = af.bonusPct || 0;
        const mult = 1 + bonusPct / 100;

        const baseParts = [];
        const effParts = [];
        const propDetails = [];

        if (afEnt && Array.isArray(afEnt.pr)) {
          afEnt.pr.forEach(([pk, rawLbl, vals]) => {
            const isPct = rawLbl.includes('（%）') || rawLbl.includes('(%)');
            const cleanLbl = rawLbl.replace(/（%）|\(%\)/g, '').trim();
            const isNeg = isNegativeReportProp(pk, cleanLbl);
            let rawVal = Array.isArray(vals) && level >= 1 && level <= vals.length ? vals[level - 1] : null;
            if (rawVal == null && level === 5 && Array.isArray(vals) && vals.length >= 4) {
              const s3 = String(vals[2] ?? '') + (isPct ? '%' : '');
              const s4 = String(vals[3] ?? '') + (isPct ? '%' : '');
              const calc5 = formatAncientCellValue(cleanLbl, s3, s4);
              rawVal = calc5 ? calc5.replace(/%$/, '') : null;
            }
            if (rawVal != null && rawVal !== '') {
              const num = parseFloat(String(rawVal));
              if (Number.isFinite(num)) {
                const effNum = num * mult;
                baseParts.push(cleanLbl + ' ' + formatReportSignedNum(num, isNeg, isPct));
                if (bonusPct > 0) {
                  effParts.push(cleanLbl + ' ' + formatReportSignedNum(effNum, isNeg, isPct));
                }
                propDetails.push({ key: pk, label: cleanLbl, effNum, isNeg, isPct, partial: false });
              } else {
                baseParts.push(cleanLbl + ' ' + rawVal);
                propDetails.push({ key: pk, label: cleanLbl, effNum: null, isNeg, isPct, partial: true });
              }
            } else {
              propDetails.push({ key: pk, label: cleanLbl, effNum: null, isNeg, isPct, partial: true });
            }
          });
        }

        const eldritchName = af.eldritchKey ? rcName(af.eldritchKey, af.eldritchKey).replace(/^邪异[·\s]+/, '') : '';
        if (isEldritch) {
          eldritchItems.push({
            name: (afEnt ? afEnt.n : af.key).replace(/^邪异[·\s]+/, ''),
            sourceKind: '主孔',
            carrierName: itemName,
            recordIndex: it.recordIndex,
            carrierIcon: itemIcon,
          });
        }
        if (af.eldritchKey) {
          eldritchItems.push({
            name: eldritchName,
            sourceKind: '附带',
            carrierName: itemName,
            recordIndex: it.recordIndex,
            carrierIcon: itemIcon,
          });
        }

        const rowObj = {
          entryNumber: af.entryNumber,
          key: af.key,
          title: afEnt ? afEnt.n : (af.key || '未知强化'),
          rarKey,
          rankBadge,
          level,
          bonusPct,
          baseValues: baseParts.join(' · '),
          effectiveValues: effParts.join(' · '),
          eldritchName,
          carrierName: itemName,
          carrierIcon: itemIcon,
          recordIndex: it.recordIndex,
          isEldritch,
        };

        if (!isEldritch) {
          const targets = afEnt && Array.isArray(afEnt.t) && afEnt.t.length ? afEnt.t : [];
          let cat = 'other';
          let tKey = '';
          let fallback = '通用与事件强化';
          if (afKeyLow.startsWith('item_dark_carnival_affix_relic_')) {
            cat = 'souvenir';
            tKey = targets[0] || '';
            fallback = (afEnt ? afEnt.n.split('·')[0] : '纪念品强化');
          } else if (
            afKeyLow.startsWith('item_dark_carnival_affix_item_') ||
            afKeyLow.startsWith('item_dark_carnival_affix_support_') ||
            afKeyLow.startsWith('item_dark_carnival_affix_event_')
          ) {
            cat = 'other';
            tKey = '';
            fallback = afKeyLow.includes('_support_') ? '槽位增幅强化' : (afKeyLow.includes('_event_') ? '奇遇强化' : '装备自身强化');
          } else if (targets.length) {
            cat = 'skill';
            tKey = targets[0];
            fallback = rcName(tKey, tKey);
          }

          const g = ensureGroup(cat, tKey, fallback);
          g.rows.push(rowObj);
          const prevC = g.carrierMap.get(it.recordIndex) || { recordIndex: it.recordIndex, name: itemName, iconKey: itemIcon, count: 0 };
          prevC.count += 1;
          g.carrierMap.set(it.recordIndex, prevC);

          propDetails.forEach((pd) => {
            const pKey = pd.label + '||' + (pd.isPct ? '1' : '0') + '||' + (pd.isNeg ? '1' : '0');
            const prevP = g.propTotals.get(pKey) || { label: pd.label, sum: 0, isPct: pd.isPct, isNeg: pd.isNeg, partial: false, hasValue: false };
            if (pd.effNum != null) {
              prevP.sum += pd.effNum;
              prevP.hasValue = true;
            } else {
              prevP.partial = true;
            }
            g.propTotals.set(pKey, prevP);
          });
        }

        return rowObj;
      });

      mainItems.push({
        recordIndex: it.recordIndex,
        key: itemKey,
        codexKey: eq ? eq.key : '',
        name: itemName,
        slot: it.slot,
        slotLabel,
        iconKey: itemIcon,
        affixes: affixRows,
      });
    });

    mainItems.sort((a, b) => (a.slot - b.slot) || (a.recordIndex - b.recordIndex));

    const finalizeGroups = (cat) => Array.from(overviewMap.values())
      .filter((g) => g.category === cat)
      .map((g) => ({
        category: g.category,
        name: g.name,
        iconKey: g.iconKey,
        rows: g.rows,
        carrierLinks: Array.from(g.carrierMap.values()),
        totals: Array.from(g.propTotals.values())
          .filter((pt) => pt.hasValue)
          .map((pt) => ({
            label: pt.label,
            value: formatReportSignedNum(pt.sum, pt.isNeg, pt.isPct),
            partial: pt.partial,
          })),
      }))
      .sort((a, b) => (b.rows.length - a.rows.length) || a.name.localeCompare(b.name, 'zh-CN'));

    const buildSources = (list, denom) => (list || [])
      .slice()
      .sort((a, b) => b.value - a.value)
      .map((src) => {
        const title = src.abilityKey ? rcName(src.abilityKey, src.abilityKey) : rcName(src.unitKey, '首领');
        const sub = src.abilityKey ? (src.isHero ? heroName : rcName(src.unitKey, '召唤单位')) : '';
        const pct = denom > 0 ? Math.min(100, (src.value / denom) * 100) : 0;
        return {
          title,
          sub,
          value: src.value,
          pct,
          shareText: denom > 0 ? pct.toFixed(1) + '%' : '',
        };
      });

    const accolades = (report.accolades || [])
      .filter((a) => a.playerSlot === player.slot)
      .map((a) => rcName(a.key, a.key));

    const rounds = (report.rounds || []).map((r) => {
      const pGold = r.playerGold && r.playerGold[String(player.slot)] != null ? r.playerGold[String(player.slot)] : null;
      const objParts = [];
      if (r.objective > 0) objParts.push(r.objectiveResult === 1 ? '已完成可选目标' : '含可选目标');
      if (r.npcKey) objParts.push(rcName(r.npcKey, r.npcKey));
      const rewardLabels = [];
      (r.rewards || []).filter((rw) => rw.playerSlot === player.slot).forEach((rw) => {
        if (rw.gold > 0) rewardLabels.push('+' + formatNumber(rw.gold) + ' 金');
        (rw.items || []).forEach((it) => rewardLabels.push(rcName(it.key, it.key) + (it.level ? '（' + it.level + '级）' : '')));
        (rw.augments || []).forEach((au) => rewardLabels.push(rcName(au.key, au.key) + (au.level ? '（' + au.level + '级）' : '')));
        if (!rw.gold && !(rw.items && rw.items.length) && !(rw.augments && rw.augments.length) && rw.option) {
          rewardLabels.push(rw.option === 'random_gold' ? '随机金钱' : rw.option);
        }
      });
      if (rewardLabels.length) objParts.push(rewardLabels.join('、'));
      return {
        number: r.number,
        title: String(r.number).padStart(2, '0') + ' · ' + rcName(r.encounterKey, r.encounterKey),
        stars: r.maxStars === 0 ? '不计星' : (r.maxStars > 0 && r.stars >= 0 ? r.stars + ' / ' + r.maxStars + ' 星' : '—'),
        personalGold: pGold != null ? formatNumber(pGold) + ' 金' : '—',
        teamGold: r.teamGold != null ? formatNumber(r.teamGold) + ' 金' : '—',
        objectiveText: objParts.join(' · '),
      };
    });

    const totalKills = player.creepKills != null
      ? (player.creepKills || 0) + (player.captainKills || 0) + (player.eliteKills || 0)
      : null;

    return {
      heroName,
      level: player.level,
      totalDamage,
      teamShareText,
      metrics: [
        { label: '总伤害', value: totalDamage != null ? formatNumber(totalDamage) : '—', sub: teamShareText },
        { label: '首领伤害', value: player.bossDamage != null ? formatNumber(player.bossDamage) : '—', sub: '' },
        { label: '杀敌数', value: totalKills != null ? formatNumber(totalKills) : '—', sub: player.eliteKills ? ('含邪异 ' + player.eliteKills) : '' },
        { label: '治疗', value: player.healing != null ? formatNumber(player.healing) : '—', sub: '' },
        { label: '承受伤害', value: player.damageTaken != null ? formatNumber(player.damageTaken) : '—', sub: '' },
        { label: '死亡', value: player.deaths != null ? String(player.deaths) : '—', sub: '' },
      ],
      hasScepter: player.hasScepter === true || mainItems.some((m) => m.key === 'item_ultimate_scepter'),
      hasShard: player.hasShard === true || mainItems.some((m) => m.key === 'item_aghanims_shard'),
      cogs: player.cogs,
      blessingPoints: player.blessingPoints,
      accolades,
      souvenirs,
      mainItems,
      souvenirOverview: finalizeGroups('souvenir'),
      skillOverview: finalizeGroups('skill'),
      otherOverview: finalizeGroups('other'),
      equipmentCdrSummary: computeEquipmentCdrSummary(mainItems.map((m) => m.key)),
      eldritchItems,
      damageSources: buildSources(player.damageSources, totalDamage || 0),
      healingSources: buildSources(player.healingSources, player.healing || 0),
      bossSources: buildSources(player.bossSources, player.bossDamage || 0),
      damageSplit: totalDamage != null
        ? ('本体 ' + formatNumber(player.heroDamage || 0) + ' · 所属单位 ' + formatNumber(player.unitDamage || 0))
        : '',
      rounds,
    };
  }

  function importReportHeroToBuilder(report, player) {
    const hInfo = RC_HEROES[String(player.heroId)] || null;
    const knownHero = hInfo && heroByName.has(hInfo.n);
    const heroName = knownHero ? hInfo.n : buildState.hero;
    const mainItems = (player.items || [])
      .filter((it) => !it.isSouvenir && it.slot >= 0 && it.slot < MAX_BUILD_SLOTS)
      .sort((a, b) => a.slot - b.slot);

    const newSlots = [null, null, null, null, null, null];
    let importedEquip = 0;
    let skippedEquip = 0;
    let importedAffix = 0;
    let unmappedAffix = 0;
    let overflowAffix = 0;

    mainItems.forEach((it) => {
      const itemKey = it.key || (it.itemId ? RC_ITEMS[String(it.itemId)] : '') || '';
      const eq = resolveCodexEquip(itemKey);
      if (!eq) {
        skippedEquip += 1;
        return;
      }
      const realSockets = getEquipSocketCount(eq.key) || 1;
      const mappedSockets = [];
      (it.affixes || []).forEach((af) => {
        const ent = rcLookup(af.key);
        const eid = ent && ent.eid && itemById.has(ent.eid) ? ent.eid : null;
        if (!eid) {
          unmappedAffix += 1;
          return;
        }
        if (mappedSockets.length < MAX_ITEM_SOCKETS) {
          const itemObj = itemById.get(eid);
          const tier = normalizeAffixTier(itemObj, af.level || 1);
          mappedSockets.push({ id: eid, tier });
          importedAffix += 1;
        } else {
          overflowAffix += 1;
        }
      });
      const maxSockets = Math.max(realSockets, Math.min(MAX_ITEM_SOCKETS, mappedSockets.length));
      while (mappedSockets.length < maxSockets) mappedSockets.push(null);
      const targetIdx = newSlots[it.slot] === null ? it.slot : newSlots.findIndex((s) => s === null);
      if (targetIdx >= 0 && targetIdx < MAX_BUILD_SLOTS) {
        newSlots[targetIdx] = { itemKey: eq.key, maxSockets, sockets: mappedSockets };
        importedEquip += 1;
      }
    });

    const skipParts = [];
    if (skippedEquip) skipParts.push(skippedEquip + ' 件未收录或散件');
    if (overflowAffix) skipParts.push(overflowAffix + ' 条超出单件 ' + MAX_ITEM_SOCKETS + ' 孔上限');
    if (unmappedAffix) skipParts.push(unmappedAffix + ' 条未匹配强化');

    const importedSouvenirs = [];
    const seenSv = new Set();
    (player.items || []).filter((it) => it.isSouvenir).forEach((it) => {
      const k = it.key || (it.itemId ? RC_ITEMS[String(it.itemId)] : '') || '';
      const ent = k ? rcLookup(k) : null;
      const sid = ent && ent.eid && itemById.get(ent.eid)?.cat === 'souvenir_effect' ? ent.eid : null;
      if (sid && !seenSv.has(sid) && importedSouvenirs.length < 12) {
        seenSv.add(sid);
        importedSouvenirs.push(sid);
      }
    });

    buildState.hero = heroName;
    if (knownHero) buildState.level = heroLevel(player.level);
    buildState.slots = newSlots;
    buildState.souvenirs = importedSouvenirs;
    const firstIdx = newSlots.findIndex(Boolean);
    buildState.activeSlot = firstIdx >= 0 ? firstIdx : 0;
    buildState.targetSocket = null;
    buildState.showTotalsPane = false;
    buildState.showLibraryPane = false;
    buildState.activeBuildId = null;
    buildState.buildName = heroName + ' · 战报 #' + report.matchId;
    buildNotice =
      '已从战报 #' + report.matchId + ' 导入「' + heroName + '」：' +
      importedEquip + ' 件装备、' + importedAffix + ' 条强化' +
      (importedSouvenirs.length ? '、' + importedSouvenirs.length + ' 件纪念品' : '') +
      (skipParts.length ? '（另有 ' + skipParts.join('、') + ' 未导入）。' : '。') +
      (!knownHero ? '图鉴未收录该战报英雄，保留当前英雄和等级。'
        : player.level === buildState.level ? '' : '战报等级缺失或超出预览范围，按 ' + buildState.level + ' 级显示。');
    saveBuildState();
    state.view = 'builder';
    state.item = '';
    state.equip = '';
    writeHash(true);
    renderApp();
    window.scrollTo({ top: 0, behavior: 'auto' });
  }

  async function fetchOpenDotaReport(rawMatchId) {
    const cleanId = String(rawMatchId || '').trim();
    reportState.sourceUrl = '';
    if (!/^\d{1,20}$/.test(cleanId)) {
      reportState.statusText = '请输入纯数字比赛号。';
      reportState.statusKind = 'error';
      renderReportView();
      return;
    }
    if (publicGuide) {
      reportState.sourceUrl = 'https://api.opendota.com/api/matches/' + cleanId + '?meta=1';
      reportState.statusText = '将 OpenDota 数据保存为 JSON，然后在此页选择「导入本地 JSON」。';
      reportState.statusKind = '';
      renderReportView();
      return;
    }
    reportState.loading = true;
    reportState.statusText = '正在向 OpenDota 查询比赛 #' + cleanId + '…';
    reportState.statusKind = '';
    renderReportView();

    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), 20000);
    try {
      const resp = await fetch('https://api.opendota.com/api/matches/' + cleanId + '?meta=1', { signal: ctrl.signal });
      clearTimeout(timer);
      if (resp.status === 429) throw new Error('OpenDota 请求过于频繁（HTTP 429），请稍后再试或导入本地 JSON。');
      if (resp.status === 404) throw new Error('OpenDota 暂未收录比赛 #' + cleanId + '。');
      if (!resp.ok) throw new Error('OpenDota 返回异常（HTTP ' + resp.status + '）。');
      const json = await resp.json();
      const normalized = normalizeMatchReport(json, 'OpenDota 查询');
      upsertReport(normalized);
      reportState.loading = false;
      reportState.statusText = normalized.coverage === 'detailed'
        ? '已成功解析比赛 #' + cleanId + ' 的完整活动结算。'
        : '已载入比赛 #' + cleanId + ' 的基础战绩。';
      reportState.statusKind = '';
      renderReportView();
    } catch (err) {
      clearTimeout(timer);
      reportState.loading = false;
      const msg = err && err.name === 'AbortError'
        ? '查询 OpenDota 超时（20 秒）；若处于离线环境，请使用「导入本地 JSON」。'
        : (err && err.message ? err.message : '网络请求失败，请检查网络连接或使用「导入本地 JSON」。');
      reportState.statusText = msg;
      reportState.statusKind = 'error';
      renderReportView();
    }
  }

  function renderReportOverviewGroupHtml(grp) {
    const totalsHtml = grp.totals.length
      ? '<div class="report-total-pills">' +
          grp.totals.map((t) => (
            '<span class="report-total-pill">' +
              '<span>' + esc(t.label) + '</span>' +
              '<strong>' + esc(t.value) + '</strong>' +
              '<span>' + (t.partial ? '含未确认档位' : '词条合计') + '</span>' +
            '</span>'
          )).join('') +
        '</div>'
      : '';

    const carriersHtml = grp.carrierLinks.length
      ? '<div class="report-carrier-links">' +
          grp.carrierLinks.map((c) => (
            '<button type="button" class="report-carrier-btn" data-report-jump-slot="' + c.recordIndex + '">' +
              (c.iconKey ? renderIconAsset(c.iconKey, '', '', 22, 16) : '') +
              '<span>' + esc(c.name) + (c.count > 1 ? ' ×' + c.count : '') + '</span>' +
            '</button>'
          )).join('') +
        '</div>'
      : '';

    const rowsHtml = grp.rows.map((r) => (
      '<div class="report-affix-row report-affix-row--' + r.rarKey + '">' +
        '<div class="report-affix-top">' +
          '<span class="report-affix-title">' + esc(r.title) + '</span>' +
          '<span>' + esc(r.rankBadge) + (r.bonusPct > 0 ? ' · 增幅 +' + r.bonusPct + '%' : '') + '</span>' +
        '</div>' +
        (r.effectiveValues
          ? '<div class="report-affix-boosted">增幅后：' + esc(r.effectiveValues) + ' <span class="report-affix-vals">（基础 ' + esc(r.baseValues) + '）</span></div>'
          : (r.baseValues ? '<div class="report-affix-vals">' + esc(r.baseValues) + '</div>' : '')) +
        (r.eldritchName ? '<div class="report-affix-vals">附带邪异：' + esc(r.eldritchName) + '</div>' : '') +
      '</div>'
    )).join('');

    return (
      '<article class="report-ov-card">' +
        '<div class="report-ov-head">' +
          '<div class="report-ov-head-top">' +
            '<div class="report-ov-head-left">' +
              (grp.iconKey ? renderIconAsset(grp.iconKey, '', '', 28, 28) : '') +
              '<span class="report-ov-name">' + esc(grp.name) + '</span>' +
            '</div>' +
            '<span class="section-meta">' + grp.rows.length + ' 次强化</span>' +
          '</div>' +
          totalsHtml +
          carriersHtml +
        '</div>' +
        '<div class="report-ov-rows">' + rowsHtml + '</div>' +
      '</article>'
    );
  }

  function renderReportBarsCardHtml(title, rows, fillMod) {
    if (!rows.length) {
      return (
        '<article class="report-ov-card">' +
          '<div class="report-ov-head"><span class="report-ov-name">' + esc(title) + '</span></div>' +
          '<div class="report-ov-rows"><p class="section-meta">本场战报无此项来源明细。</p></div>' +
        '</article>'
      );
    }
    return (
      '<article class="report-ov-card">' +
        '<div class="report-ov-head">' +
          '<div class="report-ov-head-top">' +
            '<span class="report-ov-name">' + esc(title) + '</span>' +
            '<span class="section-meta">' + rows.length + ' 项</span>' +
          '</div>' +
        '</div>' +
        '<div class="report-ov-rows">' +
          rows.map((r) => (
            '<div class="report-bar-item">' +
              '<div class="report-bar-head">' +
                '<span><strong>' + esc(r.title) + '</strong>' + (r.sub ? ' <span class="section-meta">· ' + esc(r.sub) + '</span>' : '') + '</span>' +
                '<span class="dt-var">' + formatNumber(r.value) + (r.shareText ? ' <span class="section-meta">(' + esc(r.shareText) + ')</span>' : '') + '</span>' +
              '</div>' +
              '<div class="report-bar-track"><div class="report-bar-fill' + (fillMod ? ' ' + fillMod : '') + '" style="width:' + Math.max(2, Math.min(100, r.pct)).toFixed(1) + '%"></div></div>' +
            '</div>'
          )).join('') +
        '</div>' +
      '</article>'
    );
  }

  function renderReportView() {
    const activeReport = reportState.reports.find((r) => r.matchId === reportState.activeMatchId) || reportState.reports[0] || null;
    if (activeReport && reportState.activeMatchId !== activeReport.matchId) {
      reportState.activeMatchId = activeReport.matchId;
    }

    const historyHtml = reportState.reports.length
      ? '<div class="report-history-strip">' +
          '<span class="section-meta">已载入战报：</span>' +
          reportState.reports.map((r) => {
            const isAct = activeReport && r.matchId === activeReport.matchId;
            return (
              '<button type="button" class="seg-btn" data-report-select="' + esc(r.matchId) + '" aria-pressed="' + (isAct ? 'true' : 'false') + '">' +
                '#' + esc(r.matchId) +
              '</button>' +
              '<button type="button" class="aug-mini-btn" data-report-delete="' + esc(r.matchId) + '" title="移除该战报" aria-label="移除战报">×</button>'
            );
          }).join('') +
        '</div>'
      : '';

    const toolbarHtml =
      '<section class="report-toolbar" aria-label="导入或查询对局战报">' +
        '<div class="report-import-row">' +
          '<label for="report-match-input" class="visually-hidden">比赛号</label>' +
          '<input id="report-match-input" class="report-match-input" type="search" inputmode="numeric" value="' + esc(reportState.matchInput) + '" placeholder="输入 Dota 2 比赛号">' +
          '<button type="button" class="btn btn--primary" id="report-fetch-btn"' + (reportState.loading ? ' disabled' : '') + '>' + (reportState.loading ? '查询中…' : publicGuide ? '获取 JSON 地址' : '查询 OpenDota') + '</button>' +
          '<input id="report-file-input" type="file" accept=".json,application/json" hidden>' +
          '<button type="button" class="btn btn--quiet" id="report-file-btn">导入本地 JSON</button>' +
          (receipts.length && publicGuide ? '<button type="button" class="btn btn--quiet" data-manage-receipts>已发布的战报</button>' : '') +
        '</div>' +
        '<details class="report-help"><summary>如何获取和导入战报？</summary>' +
          '<p><strong>按比赛号查询：</strong>在 Dota 2 的赛后界面找到比赛号，填入上方输入框。' +
            (publicGuide
              ? '点击「获取 JSON 地址」，再打开 OpenDota 数据，将页面另存为 .json 文件。'
              : '点击「查询 OpenDota」即可联网载入战报。') + '</p>' +
          '<p><strong>导入 JSON：</strong>点击「导入本地 JSON」，选择从 OpenDota 保存的文件，或从图鉴「分享战报 → 导出战报 JSON」得到的文件。导入本地文件无需联网。</p>' +
          '<p><strong>只有基础战绩？</strong>OpenDota 的活动结算可能稍后才有，届时可用同一比赛号重新查询。已有同场录像（.dem）或赛后元数据（.meta、.meta.bz2、.meta.zst）时，可在桌面工具箱的「对局战报」中导入查看明细。</p>' +
        '</details>' + historyHtml +
      '</section>';

    const bannerNotice = reportState.statusText || (activeReport && activeReport.detailNotice) || '';
    const noticeHtml = bannerNotice
      ? '<div class="status-banner' + (reportState.statusKind === 'error' ? ' status-banner--error' : '') + '" role="status">' +
          '<span>' + esc(bannerNotice) + '</span>' +
          (reportState.sourceUrl ? '<a class="btn btn--primary btn--compact" target="_blank" rel="noopener noreferrer" href="' + esc(reportState.sourceUrl) + '">打开 OpenDota 数据 ↗</a>' : '') +
          (reportState.statusText ? '<button type="button" class="btn btn--quiet btn--compact" id="report-dismiss-status">关闭</button>' : '') +
        '</div>'
      : '';

    let bodyHtml = '';
    if (!activeReport) {
      bodyHtml = renderEmptyState('暂无战报记录', '输入比赛号查询 OpenDota，或导入本地保存的结算 JSON 文件。', '', '');
    } else {
      const player = activeReport.players.find((p) => p.slot === reportState.activeSlot) || activeReport.players[0];
      reportState.activeSlot = player.slot;
      const pres = buildReportHeroPresentation(activeReport, player);
      const teamTotalDmg = activeReport.players.reduce((acc, pl) => acc + ((pl.heroDamage || 0) + (pl.unitDamage || 0)), 0);

      const diffLabel = difficultyLabel(activeReport.ascensionLevel) || '难度待确认';
      const resultText = activeReport.won === true ? '通关获胜' : (activeReport.won === false ? '未通关' : '胜负待确认');

      const squadHtml = activeReport.players.map((pl) => {
        const hi = RC_HEROES[String(pl.heroId)] || null;
        const hn = hi ? hi.n : ('英雄 #' + pl.heroId);
        const dmg = (pl.heroDamage || 0) + (pl.unitDamage || 0);
        const shareStr = teamTotalDmg > 0 && dmg > 0 ? '占队 ' + (dmg / teamTotalDmg * 100).toFixed(0) + '%' : '';
        const subMeta = [pl.level ? pl.level + '级' : '', shareStr].filter(Boolean).join(' · ') || ('槽位 ' + (pl.slot + 1));
        return (
          '<button type="button" class="report-squad-btn" data-report-player="' + pl.slot + '" aria-pressed="' + (pl.slot === player.slot ? 'true' : 'false') + '">' +
            renderHeroAvatar(hn, 'hero-avatar-sm', 44, 25) +
            '<span class="report-squad-meta">' +
              '<span class="report-squad-name">' + esc(hn) + '</span>' +
              '<span class="report-squad-sub">' + esc(subMeta) + '</span>' +
            '</span>' +
          '</button>'
        );
      }).join('');

      const kpiHtml = pres.metrics.map((m) => (
        '<div class="report-kpi-card">' +
          '<span class="report-kpi-label">' + esc(m.label) + '</span>' +
          '<span class="report-kpi-value">' + esc(m.value) + '</span>' +
          (m.sub ? '<span class="report-kpi-sub">' + esc(m.sub) + '</span>' : '') +
        '</div>'
      )).join('');

      const metaChips = [];
      if (pres.hasScepter) metaChips.push('<span class="tag-static tag-static--gold">阿哈利姆神杖</span>');
      if (pres.hasShard) metaChips.push('<span class="tag-static tag-static--gold">阿哈利姆魔晶</span>');
      if (pres.cogs != null) metaChips.push('<span class="tag-static">齿轮 ' + formatNumber(pres.cogs) + '</span>');
      if (pres.blessingPoints != null) metaChips.push('<span class="tag-static">启用祝福点数 ' + formatNumber(pres.blessingPoints) + '</span>');
      pres.accolades.forEach((ac) => metaChips.push('<span class="tag-static">' + esc(ac) + '</span>'));

      const souvenirBarHtml = pres.souvenirs.length
        ? '<section class="report-souvenir-bar" aria-label="持有纪念品">' +
            '<span class="section-meta">持有纪念品（' + pres.souvenirs.length + '）</span>' +
            pres.souvenirs.map((sv) => (
              '<span class="report-souvenir-chip" title="' + esc(sv.desc || sv.name) + '">' +
                (sv.iconKey ? renderIconAsset(sv.iconKey, '', '', 22, 22) : '') +
                '<span>' + esc(sv.name) + '</span>' +
              '</span>'
            )).join('') +
          '</section>'
        : '';

      let tabContentHtml = '';
      if (reportState.activeTab === 'combat') {
        tabContentHtml =
          (pres.damageSplit ? '<div class="enc-callout" style="margin-bottom:var(--space-sm)">' + esc(pres.damageSplit) + '</div>' : '') +
          '<section class="report-bars-grid">' +
            renderReportBarsCardHtml('累计伤害来源', pres.damageSources, '') +
            renderReportBarsCardHtml('累计治疗来源', pres.healingSources, 'report-bar-fill--heal') +
            renderReportBarsCardHtml('各首领受到的伤害', pres.bossSources, 'report-bar-fill--boss') +
          '</section>';
      } else if (reportState.activeTab === 'rounds') {
        tabContentHtml = pres.rounds.length
          ? '<section class="report-rounds-grid">' +
              pres.rounds.map((rd) => (
                '<article class="report-round-card">' +
                  '<div class="report-ov-head-top">' +
                    '<strong>' + esc(rd.title) + '</strong>' +
                    '<span class="tag-static">' + esc(rd.stars) + '</span>' +
                  '</div>' +
                  '<div class="section-meta">个人 ' + esc(rd.personalGold) + ' · 全队 ' + esc(rd.teamGold) + '</div>' +
                  (rd.objectiveText ? '<div class="report-affix-vals">' + esc(rd.objectiveText) + '</div>' : '') +
                '</article>'
              )).join('') +
            '</section>'
          : '<p class="section-meta">本场战报未包含逐关明细。</p>';
      } else {
        // Loadout tab: 强化总览 (left) + 装备与强化 (right)
        const leftBlocks = [];
        if (pres.souvenirOverview.length) {
          leftBlocks.push('<h3 class="report-sub-title">纪念品强化</h3>' + pres.souvenirOverview.map(renderReportOverviewGroupHtml).join(''));
        }
        if (pres.skillOverview.length) {
          leftBlocks.push('<h3 class="report-sub-title">英雄技能</h3>' + pres.skillOverview.map(renderReportOverviewGroupHtml).join(''));
        }
        if (pres.equipmentCdrSummary || pres.otherOverview.length) {
          leftBlocks.push(
            '<h3 class="report-sub-title">其他强化</h3>' +
            (pres.equipmentCdrSummary ? '<div class="report-cdr-banner">' + esc(pres.equipmentCdrSummary) + '</div>' : '') +
            pres.otherOverview.map(renderReportOverviewGroupHtml).join('')
          );
        }
        if (pres.eldritchItems.length) {
          leftBlocks.push(
            '<h3 class="report-sub-title">邪异（' + pres.eldritchItems.length + ' 条）</h3>' +
            '<article class="report-ov-card"><div class="report-ov-rows">' +
              pres.eldritchItems.map((el) => (
                '<div class="report-affix-row report-affix-row--eldritch">' +
                  '<div class="report-affix-top">' +
                    '<span class="report-affix-title">' + esc(el.name) + '</span>' +
                    '<button type="button" class="report-carrier-btn" data-report-jump-slot="' + el.recordIndex + '">' +
                      esc(el.sourceKind) + ' · ' + esc(el.carrierName) +
                    '</button>' +
                  '</div>' +
                '</div>'
              )).join('') +
            '</div></article>'
          );
        }

        const rightSlotsHtml = pres.mainItems.map((mi) => {
          const isHl = reportState.highlightedSlot === mi.recordIndex;
          return (
            '<article class="report-slot-card' + (isHl ? ' is-highlighted' : '') + '" id="report-slot-' + mi.recordIndex + '">' +
              '<div class="report-slot-head">' +
                (mi.iconKey ? renderIconAsset(mi.iconKey, 'equip-card-img', '', 48, 35) : '') +
                '<div class="equip-card-main">' +
                  '<div class="equip-card-title-row">' +
                    (mi.codexKey
                      ? '<button type="button" class="table-link-btn" data-inspect-equip="' + esc(mi.codexKey) + '">' + esc(mi.name) + '</button>'
                      : '<strong>' + esc(mi.name) + '</strong>') +
                    '<span class="section-meta">' + esc(mi.slotLabel) + '</span>' +
                  '</div>' +
                  '<span class="section-meta">' + (mi.affixes.length ? mi.affixes.length + ' 条强化' : '无强化词条') + '</span>' +
                '</div>' +
              '</div>' +
              (mi.affixes.length
                ? '<div class="report-slot-body">' +
                    mi.affixes.map((af) => (
                      '<div class="report-affix-row report-affix-row--' + af.rarKey + '">' +
                        '<div class="report-affix-top">' +
                          '<span class="report-affix-title">' + esc(af.title) + '</span>' +
                          '<span>' + esc(af.rankBadge) + (af.bonusPct > 0 ? ' · 增幅 +' + af.bonusPct + '%' : '') + '</span>' +
                        '</div>' +
                        (af.effectiveValues
                          ? '<div class="report-affix-boosted">增幅后：' + esc(af.effectiveValues) + ' <span class="report-affix-vals">（基础 ' + esc(af.baseValues) + '）</span></div>'
                          : (af.baseValues ? '<div class="report-affix-vals">' + esc(af.baseValues) + '</div>' : '')) +
                        (af.eldritchName ? '<div class="report-affix-vals">附带邪异：' + esc(af.eldritchName) + '</div>' : '') +
                      '</div>'
                    )).join('') +
                  '</div>'
                : '') +
            '</article>'
          );
        }).join('');

        tabContentHtml =
          '<section class="report-split">' +
            '<div class="report-col">' +
              '<h2 class="report-col-title">强化总览</h2>' +
              (leftBlocks.length ? leftBlocks.join('') : '<p class="section-meta">当前英雄暂无可汇总的强化词条。</p>') +
            '</div>' +
            '<div class="report-col">' +
              '<h2 class="report-col-title">装备与强化（' + pres.mainItems.length + '）</h2>' +
              (rightSlotsHtml || '<p class="section-meta">未记录装备栏信息。</p>') +
            '</div>' +
          '</section>';
      }

      bodyHtml =
        '<section class="report-hero-banner' + (activeReport.won === true ? ' is-won-banner' : (activeReport.won === false ? ' is-lost-banner' : '')) + '">' +
          ((activeReport.won === true && UI_ICONS.splashVictory && ASSETS[UI_ICONS.splashVictory])
            ? '<img class="report-splash-accent" src="' + ASSETS[UI_ICONS.splashVictory] + '" width="150" height="100" alt="" aria-hidden="true" decoding="async">'
            : ((activeReport.won === false && UI_ICONS.splashDefeat && ASSETS[UI_ICONS.splashDefeat])
              ? '<img class="report-splash-accent" src="' + ASSETS[UI_ICONS.splashDefeat] + '" width="150" height="100" alt="" aria-hidden="true" decoding="async">'
              : '')) +
          '<div class="report-meta-top">' +
            '<h2 class="report-result-title' + (activeReport.won === true ? ' is-won' : '') + '">' +
              esc(resultText) +
              '<span class="tag-static tag-static--gold">' + esc(diffLabel) + '</span>' +
            '</h2>' +
            '<div class="report-meta-right">' +
              '<span>比赛 #' + esc(activeReport.matchId) + '</span>' +
              '<span>' + esc(formatDurationMMSS(activeReport.durationSeconds)) + '</span>' +
              (activeReport.roundsPlayed ? '<span>共 ' + activeReport.roundsPlayed + ' 关</span>' : '') +
              '<span class="tag-static">' + esc(activeReport.sourceLabel) + '</span>' +
            '</div>' +
          '</div>' +
          '<div class="report-squad-grid" role="group" aria-label="切换本局四位英雄">' + squadHtml + '</div>' +
          '<div class="report-kpi-grid">' + kpiHtml + '</div>' +
          (metaChips.length ? '<div class="ledger-chips">' + metaChips.join('') + '</div>' : '') +
        '</section>' +
        souvenirBarHtml +
        '<div class="report-section-bar">' +
          '<div class="seg-group" role="group" aria-label="切换战报板块">' +
            '<button type="button" class="seg-btn" data-report-tab="loadout" aria-pressed="' + (reportState.activeTab === 'loadout' ? 'true' : 'false') + '">强化与装备</button>' +
            '<button type="button" class="seg-btn" data-report-tab="combat" aria-pressed="' + (reportState.activeTab === 'combat' ? 'true' : 'false') + '">输出与治疗</button>' +
            '<button type="button" class="seg-btn" data-report-tab="rounds" aria-pressed="' + (reportState.activeTab === 'rounds' ? 'true' : 'false') + '">逐关战绩（' + pres.rounds.length + '）</button>' +
          '</div>' +
          '<button type="button" class="btn btn--primary" id="report-import-builder-btn">导入「' + esc(pres.heroName) + '」到自组Build</button>' +
        '</div>' +
        tabContentHtml;
    }

    dom.viewRoot.innerHTML =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            '<h1>对局战报</h1>' +
            '<span class="view-subtitle">离线解析 VBKV 活动结算：汇总英雄技能与纪念品强化词条、输出治疗来源、逐关战绩，并支持一键导入自组Build</span>' +
          '</div>' +
          (activeReport ? '<button class="btn btn--primary" type="button" data-open-share="report" aria-haspopup="dialog">分享战报</button>' : '') +
        '</div>' +
      '</section>' +
      toolbarHtml +
      noticeHtml +
      bodyHtml;

    bindReportEvents();
  }

  function bindReportEvents() {
    const inputEl = document.getElementById('report-match-input');
    if (inputEl) {
      inputEl.addEventListener('input', () => { reportState.matchInput = inputEl.value; });
      inputEl.addEventListener('keydown', (e) => {
        if (e.key === 'Enter') {
          e.preventDefault();
          fetchOpenDotaReport(inputEl.value);
        }
      });
    }
    const fetchBtn = document.getElementById('report-fetch-btn');
    if (fetchBtn) {
      fetchBtn.addEventListener('click', () => fetchOpenDotaReport(inputEl ? inputEl.value : reportState.matchInput));
    }
    const fileBtn = document.getElementById('report-file-btn');
    const fileInput = document.getElementById('report-file-input');
    if (fileBtn && fileInput) {
      fileBtn.addEventListener('click', () => fileInput.click());
      fileInput.addEventListener('change', () => {
        const f = fileInput.files && fileInput.files[0];
        if (!f) return;
        const reader = new FileReader();
        reader.onload = () => {
          try {
            const parsed = JSON.parse(String(reader.result || ''));
            const norm = normalizeMatchReport(parsed, '本地 JSON · ' + f.name);
            upsertReport(norm);
            reportState.sourceUrl = '';
            reportState.statusText = '已导入本地战报 #' + norm.matchId + '（' + f.name + '）。';
            reportState.statusKind = '';
          } catch (err) {
            reportState.statusText = '导入失败：' + (err && err.message ? err.message : String(err));
            reportState.statusKind = 'error';
          }
          renderReportView();
        };
        reader.onerror = () => {
          reportState.statusText = '读取文件失败，请确认文件可读。';
          reportState.statusKind = 'error';
          renderReportView();
        };
        reader.readAsText(f, 'utf-8');
      });
    }
    const dismissBtn = document.getElementById('report-dismiss-status');
    if (dismissBtn) {
      dismissBtn.addEventListener('click', () => {
        reportState.sourceUrl = '';
        reportState.statusText = '';
        reportState.statusKind = '';
        renderReportView();
      });
    }
    const importBuildBtn = document.getElementById('report-import-builder-btn');
    if (importBuildBtn) {
      importBuildBtn.addEventListener('click', () => {
        const rep = reportState.reports.find((r) => r.matchId === reportState.activeMatchId) || reportState.reports[0];
        if (!rep) return;
        const pl = rep.players.find((p) => p.slot === reportState.activeSlot) || rep.players[0];
        if (!pl) return;
        importReportHeroToBuilder(rep, pl);
      });
    }
  }

  // ==================== EQUIPMENT & RECIPES VIEW ====================

  function renderEquipmentView() {
    const tokens = parseQueryTokens(state.q);
    let list = EQUIPMENT;

    if (state.equipHero) {
      const hp = HERO_POOLS[state.equipHero];
      if (hp) {
        const extraKeys = (hp.extraAntiques || []).map((x) => x.key);
        const poolSet = new Set([].concat(hp.shopItems || [], hp.antiques || [], extraKeys));
        list = list.filter((e) => poolSet.has(e.key));
      }
    }

    if (state.equipTab === 'lto') {
      list = list.filter((e) => e.isLto);
    } else if (state.equipTab !== 'all') {
      list = list.filter((e) => e.kind === state.equipTab);
    }

    const showAntiqueOwnedFilter = state.equipTab === 'antique_pool' || state.equipTab === 'antique_extra';
    if (showAntiqueOwnedFilter && state.antiqueOwned !== 'all') {
      list = list.filter((e) => (state.antiqueOwned === 'owned' ? isAntiqueOwned(e.key) : !isAntiqueOwned(e.key)));
    }

    if (tokens.length) {
      list = list.filter((e) => tokens.every((t) => e._hay.includes(t)));
    }

    const kindOrder = { shop: 0, antique_pool: 1, antique_extra: 2, component: 3 };
    const equipHeroCount = (eq) => {
      if (isAntiqueEquip(eq)) return getAntiqueHeroAccess(eq).own.length;
      return eq.heroPools ? eq.heroPools.length : 0;
    };
    const equipLeafCount = (eq) => {
      const dec = decomposeLeafComponents(eq.key);
      return dec ? dec.count : (eq.kind === 'component' ? 1 : 0);
    };
    list = list.slice().sort((a, b) => {
      if (state.equipSort === 'cost_asc') {
        return ((a.cost || 0) - (b.cost || 0)) || a.name.localeCompare(b.name, 'zh-CN') || (equipmentVariantOrder(a) - equipmentVariantOrder(b));
      }
      if (state.equipSort === 'cost_desc') {
        return ((b.cost || 0) - (a.cost || 0)) || a.name.localeCompare(b.name, 'zh-CN') || (equipmentVariantOrder(a) - equipmentVariantOrder(b));
      }
      if (state.equipSort === 'leaves_desc') {
        return (equipLeafCount(b) - equipLeafCount(a)) || ((b.cost || 0) - (a.cost || 0)) || a.name.localeCompare(b.name, 'zh-CN');
      }
      if (state.equipSort === 'heroes_desc') {
        return (equipHeroCount(b) - equipHeroCount(a)) || ((b.cost || 0) - (a.cost || 0)) || a.name.localeCompare(b.name, 'zh-CN');
      }
      return (kindOrder[a.kind] - kindOrder[b.kind]) || (b.cost - a.cost) || a.name.localeCompare(b.name, 'zh-CN') || (equipmentVariantOrder(a) - equipmentVariantOrder(b));
    });

    const sortOptions = [
      ['default', '默认（分类与价格）'],
      ['cost_asc', '价格从低到高'],
      ['cost_desc', '价格从高到低'],
      ['leaves_desc', '基础散件数从多到少'],
      ['heroes_desc', '可用英雄数从多到少'],
    ].map(([val, lbl]) => '<option value="' + val + '"' + (state.equipSort === val ? ' selected' : '') + '>' + lbl + '</option>').join('');

    const tabs = [
      ['all', '全部（' + EQUIPMENT.length + '）'],
      ['shop', '商店装备（' + EQUIPMENT.filter(e => e.kind === 'shop').length + '）'],
      ['lto', '限时特惠（' + EQUIPMENT.filter((e) => e.isLto).length + '）'],
      ['antique_pool', '英雄池古董（' + EQUIPMENT.filter(e => e.kind === 'antique_pool').length + '）'],
      ['antique_extra', '其他古董（' + EQUIPMENT.filter(e => e.kind === 'antique_extra').length + '）'],
      ['component', '合成配件（' + EQUIPMENT.filter((e) => e.kind === 'component').length + '）'],
    ];

    const heroOpts = '<option value="">全部英雄（不限物品池）</option>' + DATA.heroes.map((h) => (
      '<option value="' + esc(h.name) + '"' + (state.equipHero === h.name ? ' selected' : '') + '>' +
        esc(h.name) + '（商店 ' + (h.shopPoolCount || 0) + ' / 古董 ' + (h.antiquePoolCount || 0) + '）' +
      '</option>'
    )).join('');

    const headerHtml =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            '<h1>装备与合成配方</h1>' +
            '<span class="view-subtitle">' +
              (state.equipHero
                ? esc(state.equipHero) + ' 物品池，共 ' + list.length + ' 件'
                : '共 ' + list.length + ' / ' + EQUIPMENT.length + ' 件') +
            '</span>' +
          '</div>' +
          '<div class="view-header-tools">' +
            (state.equipHero
              ? '<button type="button" class="btn btn--quiet" data-jump-hero="' + esc(state.equipHero) + '">查看' + esc(state.equipHero) + '专题</button>'
              : '') +
            '<button type="button" class="btn" data-nav="builder">前往自组Build</button>' +
          '</div>' +
        '</div>' +
        '<div class="filter-bar">' +
          '<div class="filter-group">' +
            '<span class="filter-label">类型</span>' +
            '<div class="seg-group" role="group" aria-label="按装备类型筛选">' +
              tabs.map(([val, lbl]) => (
                '<button type="button" class="seg-btn" data-set-etab="' + val + '" aria-pressed="' + (state.equipTab === val ? 'true' : 'false') + '">' + lbl + '</button>'
              )).join('') +
            '</div>' +
          '</div>' +
          '<div class="filter-group">' +
            '<label for="equip-hero-select" class="filter-label">英雄物品池</label>' +
            '<select id="equip-hero-select" class="select-control">' + heroOpts + '</select>' +
          '</div>' +
          '<div class="filter-group">' +
            '<label for="equip-sort-select" class="filter-label">排序</label>' +
            '<select id="equip-sort-select" class="select-control">' + sortOptions + '</select>' +
          '</div>' +
          (showAntiqueOwnedFilter
            ? '<div class="filter-group">' +
                '<span class="filter-label">获取状态</span>' +
                '<div class="seg-group" role="group" aria-label="按古董获取状态筛选">' +
                  [['all', '全部'], ['unowned', '未获取'], ['owned', '已获取']].map(([val, lbl]) => (
                    '<button type="button" class="seg-btn" data-set-aowned="' + val + '" aria-pressed="' + (state.antiqueOwned === val ? 'true' : 'false') + '">' + lbl + '</button>'
                  )).join('') +
                '</div>' +
              '</div>'
            : '') +
        '</div>' +
      '</section>';

    if (!list.length) {
      dom.viewRoot.innerHTML = headerHtml + renderEmptyState(
        '无匹配装备',
        '当前筛选条件下没有符合的装备。',
        '重置筛选',
        'data-reset-equip="1"'
      );
      bindEquipmentControls();
      return;
    }

    function cardHtml(eq) {
      const statsBrief = (eq.stats || []).slice(0, 4).map((st) => (
        '<span>' + esc((st.prefix || '+') + plainNumber(st.value) + (st.isPct ? '%' : '')) + ' ' + st.label + '</span>'
      )).join('');
      const variantSub = equipmentVariantSubtitle(eq);
      const decomp = decomposeLeafComponents(eq.key);
      return (
        '<article class="equip-card">' +
          '<div class="equip-card-head">' +
            renderIconAsset(eq.icon, 'equip-card-img', '', 56, 41) +
            '<div class="equip-card-main">' +
              '<div class="equip-card-title-row">' +
                '<span class="equip-card-title-group">' +
                  '<button type="button" class="ledger-title-btn" data-inspect-equip="' + esc(eq.key) + '">' +
                    highlightText(eq.name, tokens) +
                  '</button>' +
                  (variantSub ? '<span class="equip-variant-badge">' + highlightText(variantSub, tokens) + '</span>' : '') +
                '</span>' +
                equipmentGold(eq) +
              '</div>' +
              '<div class="ledger-chips">' +
                '<span class="tag-static">' + esc(EQUIP_KIND_LABELS[eq.kind] || '') + '</span>' +
                (decomp && decomp.count > 0 ? '<span class="tag-static">基础散件 ' + decomp.count + '</span>' : '') +
                (eq.isLto ? '<span class="tag-static tag-static--gold">限时特惠</span>' : '') +
                (isAntiqueEquip(eq) && ACHIEVEMENT_ANTIQUE_KEYS.has(eq.key)
                  ? '<span class="tag-static tag-static--gold">打造古董成就</span>'
                  : '') +
                (isAntiqueEquip(eq)
                  ? (() => {
                      const acc = getAntiqueHeroAccess(eq);
                      if (referencePrice(eq)) return state.equipTab === 'antique_extra' ? '' : '<span class="tag-static">' + extraAntiqueGroups[eq.antiqueAvailability][0] + '</span>';
                      return acc.own.length
                        ? '<span class="tag-static">' + acc.own.length + ' 英雄材料可能凑齐</span>'
                        : '<span class="tag-static">无合成配方</span>';
                    })()
                  : (eq.heroPools && eq.heroPools.length
                    ? '<span class="tag-static">' + eq.heroPools.length + ' 英雄可用</span>'
                    : '')) +
                (eq.buildsInto && eq.buildsInto.length
                  ? '<span class="tag-static">可合成 ' + eq.buildsInto.length + ' 件</span>'
                  : '') +
              '</div>' +
            '</div>' +
          '</div>' +
          (statsBrief ? '<div class="equip-card-stats">' + statsBrief + '</div>' : '') +
          (referencePrice(eq) ? (eq.abilities || []).map(ab => '<div class="dt-box">' +
            (ab.heading ? '<div class="dt-box-head">' + esc(ab.heading) + '</div>' : '') +
            '<div class="dt-box-body">' + resolveTooltipTemplate(ab.body, eq, null) + '</div></div>').join('') : '') +
          (eq.recipe ? renderInlineRecipeHtml(eq.key) : '') +
          '<div class="equip-card-foot">' +
            (isAntiqueEquip(eq) ? renderOwnedToggleButton(eq.key, 'btn--compact') : '') +
            '<button type="button" class="btn btn--quiet" data-inspect-equip="' + esc(eq.key) + '">' + (referencePrice(eq) ? '属性与效果' : '面板与合成树') + '</button>' +
            (isEquippableInBuild(eq)
              ? '<button type="button" class="btn btn--quiet" data-equip-to-build="' + esc(eq.key) + '">加入Build</button>'
              : '') +
          '</div>' +
        '</article>'
      );
    }
    // Reverse lookup: when searching for components/sub-items, also surface upgrade items & antiques built from them
    let reverseHtml = '';
    if (tokens.length > 0 && state.equipTab !== 'antique_extra') {
      const directSet = new Set(list.map((e) => e.key));
      const heroPoolSet = state.equipHero && HERO_POOLS[state.equipHero]
        ? new Set([].concat(HERO_POOLS[state.equipHero].shopItems || [], HERO_POOLS[state.equipHero].antiques || [], (HERO_POOLS[state.equipHero].extraAntiques || []).map((x) => x.key)))
        : null;
      const revKeys = new Set();
      const walkUp = (k, depth) => {
        if (depth > 4) return;
        const eqObj = equipByKey.get(k);
        if (!eqObj || !Array.isArray(eqObj.buildsInto)) return;
        for (const bk of eqObj.buildsInto) {
          if (revKeys.has(bk)) continue;
          if (!directSet.has(bk) && (!heroPoolSet || heroPoolSet.has(bk))) {
            revKeys.add(bk);
          }
          walkUp(bk, depth + 1);
        }
      };
      list.forEach((e) => {
        if (e.buildsInto && e.buildsInto.length) walkUp(e.key, 0);
      });
      const revList = Array.from(revKeys)
        .map((k) => equipByKey.get(k))
        .filter((e) => e && !referencePrice(e))
        .sort((a, b) => (kindOrder[a.kind] - kindOrder[b.kind]) || (b.cost - a.cost) || a.name.localeCompare(b.name, 'zh-CN'));
      if (revList.length) {
        reverseHtml =
          '<section class="content-section equip-reverse-section" aria-labelledby="equip-rev-h">' +
            '<div class="section-head">' +
              '<h2 id="equip-rev-h">由匹配配件可合成的装备与古董（' + revList.length + ' 件）</h2>' +
              '<span class="section-meta">包含直接合成与高阶进阶配方</span>' +
            '</div>' +
            '<div class="equip-grid">' + revList.map(cardHtml).join('') + '</div>' +
          '</section>';
      }
    }

    if (state.equipTab === 'antique_extra') {
      dom.viewRoot.innerHTML = headerHtml + renderExtraGroups(list, eq => eq, cardHtml, 'equip-grid');
    } else {
      dom.viewRoot.innerHTML = headerHtml + '<div class="equip-grid" id="chunked-list"></div><div class="load-more-bar" id="chunked-footer"></div>' + reverseHtml;
      mountChunkedList(document.getElementById('chunked-list'), document.getElementById('chunked-footer'), list, cardHtml);
    }
    bindEquipmentControls();
  }

  function bindEquipmentControls() {
    const hSel = document.getElementById('equip-hero-select');
    if (hSel) {
      hSel.addEventListener('change', () => {
        state.equipHero = hSel.value;
        writeHash(false);
        renderApp();
      });
    }
    const sSel = document.getElementById('equip-sort-select');
    if (sSel) {
      sSel.addEventListener('change', () => {
        state.equipSort = sSel.value;
        writeHash(false);
        renderApp();
      });
    }
  }

  // ==================== HEROES ROSTER & DOSSIER (WITH PER-HERO POOLS) ====================

  function renderRosterCards(list, tokens) {
    return list.map((h) => (
      '<button type="button" class="hero-tile" data-jump-hero="' + esc(h.name) + '">' +
        renderHeroAvatar(h.name, 'hero-avatar-md', 56, 32) +
        '<span class="hero-tile-info">' +
          '<span class="hero-tile-heading"><span class="hero-tile-name">' + highlightText(h.name, tokens) + '</span>' +
            '<span class="hero-tile-attr" role="img" aria-label="' + esc(h.primaryAttr) + '" title="' + esc(h.primaryAttr) + '">' +
              renderIconAsset('hud:' + h.stats.primary, '', '', 20, 20) + '</span></span>' +
          '<span class="hero-tile-meta">' +
            '<span>商店 ' + (h.shopPoolCount || 0) + '</span>' +
            '<span>古董 ' + (h.antiquePoolCount || 0) + '</span>' +
            '<span>技能强化 ' + h.skillCount + '</span>' +
          '</span>' +
          '<span class="hero-unlock-line">' + formatHeroUnlockBadge(h) + '</span>' +
        '</span>' +
      '</button>'
    )).join('');
  }

  let carnivalSignAct = 2;

  function renderHangingCarnivalSignHtml() {
    const isAct1 = carnivalSignAct === 1;
    const emblemKey = isAct1 ? (UI_ICONS.emblemAct1Cn || UI_ICONS.emblemCn) : UI_ICONS.emblemCn;
    const emblemUri = emblemKey && ASSETS[emblemKey];
    if (!emblemUri) return '';
    const plaqueKey = isAct1 ? (UI_ICONS.subtitlePlaqueAct1 || UI_ICONS.subtitlePlaque) : UI_ICONS.subtitlePlaque;
    const plaqueUri = plaqueKey && ASSETS[plaqueKey];
    const subtitleText = isAct1 ? '迷乱奇境' : '混乱寰宇';
    return (
      '<div class="dc-hanging-sign" data-act="' + (isAct1 ? '1' : '2') + '">' +
        '<div class="dc-sign-switcher" role="group" aria-label="暗黑狂欢幕次招牌切换">' +
          '<div class="dc-sign-pill-track">' +
            '<button type="button" class="dc-sign-pill" data-dc-sign-act="1" aria-pressed="' + (isAct1 ? 'true' : 'false') + '">第 1 幕</button>' +
            '<button type="button" class="dc-sign-pill" data-dc-sign-act="2" aria-pressed="' + (isAct1 ? 'false' : 'true') + '">第 2 幕</button>' +
          '</div>' +
        '</div>' +
        '<div class="dc-sign-ropes" aria-hidden="true"><span></span><span></span></div>' +
        '<div class="dc-sign-emblem-wrap">' +
          '<img class="dc-sign-emblem" src="' + emblemUri + '" width="240" height="240" alt="暗黑狂欢" decoding="async">' +
        '</div>' +
        (plaqueUri
          ? '<div class="dc-sign-subtitle">' +
              '<img class="dc-sign-subtitle-bg" src="' + plaqueUri + '" width="246" height="54" alt="" aria-hidden="true" decoding="async">' +
              '<span class="dc-sign-subtitle-text">' + subtitleText + '</span>' +
            '</div>'
          : '') +
      '</div>'
    );
  }

  function renderAscensionShieldHtml(ascLevel) {
    const lv = Math.max(0, Number(ascLevel) || 0);
    const shieldUri = UI_ICONS.ascensionLarge && ASSETS[UI_ICONS.ascensionLarge];
    const shortName = difficultyNames.get(Math.min(lv, ENDLESS_ASCENSION)) || '';
    return (
      '<div class="dc-asc-shield" aria-label="当前难度 ' + (lv + 1) + (shortName ? ' ' + esc(shortName) : '') + '">' +
        (shieldUri ? '<img class="dc-asc-shield-bg" src="' + shieldUri + '" width="72" height="74" alt="" aria-hidden="true" decoding="async">' : '') +
        '<span class="dc-asc-shield-num">' + (lv + 1) + '</span>' +
        (shortName ? '<span class="dc-asc-shield-sub">' + esc(shortName) + '</span>' : '') +
      '</div>'
    );
  }

  function renderHeroOverview() {
    const free = DATA.heroes.filter(h => !h.unlock?.cogs).length;
    const costs = new Set(DATA.heroes.map(h => h.unlock?.cogs).filter(Boolean));
    const hangingSignHtml = renderHangingCarnivalSignHtml();
    dom.viewRoot.innerHTML =
      '<section class="view-header roster-header' + (hangingSignHtml ? ' has-hanging-sign' : '') + '">' +
        '<div class="roster-header-main">' +
          '<div class="view-title-wrap"><h1>英雄总览</h1>' +
            '<span class="view-subtitle">' + DATA.heroes.length + ' 名英雄 · ' + free + ' 名免齿轮解锁' +
              (costs.size === 1 ? '，其余每名 ' + esc([...costs][0]) + ' 齿轮' : '') + '</span>' +
          '</div>' +
          '<div class="roster-toolbar">' +
            '<label class="visually-hidden" for="roster-filter">按英雄名、技能或池内物品筛选英雄</label>' +
            '<input class="sidebar-mini-input roster-filter" id="roster-filter" type="search" autocomplete="off" placeholder="筛选英雄、技能或池内物品" value="' + esc(state.rosterFilter) + '">' +
            '<span id="roster-matches" class="section-meta" role="status"></span>' +
            '<details class="roster-shortcuts"><summary>快捷入口</summary><div class="view-header-tools">' +
              '<button type="button" class="btn btn--quiet" data-jump-unowned-antiques="1">未获取古董</button>' +
              '<button type="button" class="btn btn--quiet" data-nav="achievements">成就（' + completedAchievements.size + '/' + ACHIEVEMENTS.length + '）</button>' +
              '<button type="button" class="btn btn--quiet" data-nav="stages">普通关卡</button><button type="button" class="btn btn--quiet" data-nav="bosses">首领关卡</button>' +
              '<button type="button" class="btn btn--quiet" data-nav="equipment">装备与配方</button><button type="button" class="btn btn--quiet" data-jump-cat="blessing">永久升级</button>' +
              '<button type="button" class="btn btn--quiet" data-nav="builder">自组Build</button><button type="button" class="btn btn--quiet" data-nav="report">对局战报</button>' +
            '</div></details>' +
          '</div>' +
        '</div>' +
        hangingSignHtml +
      '</section><div id="roster-results"></div>';

    const filter = document.getElementById('roster-filter'), results = document.getElementById('roster-results');
    const update = () => {
      const tokens = parseQueryTokens(state.rosterFilter);
      const list = DATA.heroes.filter(h => tokens.every(t => h._rosterHay.includes(t)));
      document.getElementById('roster-matches').textContent = tokens.length ? list.length + ' / ' + DATA.heroes.length : '';
      results.innerHTML = list.length ? [false, true].map(chapter2 => {
        const group = list.filter(h => Boolean(h.unlock?.chapter2) === chapter2);
        if (!group.length) return '';
        const label = chapter2 ? '第二幕第二章解锁' : '首批英雄';
        return '<section class="roster-group" aria-label="' + label + '"><h2>' + label + '<span>' + group.length + ' 名</span></h2>' +
          '<div class="hero-grid">' + renderRosterCards(group, tokens) + '</div></section>';
      }).join('') : renderEmptyState('未找到匹配的英雄', '试试英雄名、技能名或池内的物品名。', '清空筛选', 'data-clear-roster="1"');
    };
    filter.addEventListener('input', () => { state.rosterFilter = filter.value; writeHash(false); update(); });
    results.addEventListener('click', e => {
      if (!e.target.closest('[data-clear-roster]')) return;
      filter.value = state.rosterFilter = ''; writeHash(false); update(); filter.focus();
    });
    update();
  }

  function renderHeroDossierView() {
    const heroObj = heroByName.get(state.hero) || DATA.heroes[0];
    state.hero = heroObj.name;
    const tokens = parseQueryTokens(state.q);
    const hp = HERO_POOLS[heroObj.name] || { shopItems: [], antiques: [], extraAntiques: [], souvenirPool: [], flexSouvenirPool: [], baseAbilities: [] };

    const skillItems = filterItems(
      (itemsByCat.get('hero_skill') || []).filter((it) => it.hero === heroObj.name),
      tokens
    );
    const souvenirItems = filterItems(souvenirsByHero.get(heroObj.name) || [], tokens);
    const affixItems = filterItems(affixesByHero.get(heroObj.name) || [], tokens);

    const resolveSouvenirEntry = (ref) => itemById.get(ref) || souvenirByName.get(ref) || null;
    const shopPoolObjs = (hp.shopItems || []).map((k) => equipByKey.get(k)).filter(Boolean)
      .filter((eq) => !tokens.length || tokens.every((t) => eq._hay.includes(t)));
    const antiquePoolObjs = (hp.antiques || []).map((k) => equipByKey.get(k)).filter(Boolean)
      .filter((eq) => !tokens.length || tokens.every((t) => eq._hay.includes(t)));
    const extraAntiqueObjs = (hp.extraAntiques || []).map((entry) => {
      const eq = equipByKey.get(entry.key);
      return eq ? { eq, via: entry.via, parents: entry.parents || [] } : null;
    }).filter(Boolean).filter((x) => !tokens.length || tokens.every((t) => x.eq._hay.includes(t)));
    const souvenirMainItems = (hp.souvenirPool || []).map(resolveSouvenirEntry).filter(Boolean)
      .filter((it) => !tokens.length || tokens.every((t) => it._hay.includes(t)));
    const souvenirFlexItems = (hp.flexSouvenirPool || []).map(resolveSouvenirEntry).filter(Boolean)
      .filter((it) => !tokens.length || tokens.every((t) => it._hay.includes(t)));
    const totalSvPoolCount = souvenirMainItems.length + souvenirFlexItems.length;

    const skillGroups = new Map();
    skillItems.forEach((it) => {
      const k = it.target || '其他';
      if (!skillGroups.has(k)) skillGroups.set(k, []);
      skillGroups.get(k).push(it);
    });

    const heroOptions = DATA.heroes.map((h) => (
      '<option value="' + esc(h.name) + '"' + (h.name === heroObj.name ? ' selected' : '') + '>' + esc(h.name) + '</option>'
    )).join('');

    const totalPoolEquip = (hp.shopItems || []).length + (hp.antiques || []).length + (hp.extraAntiques || []).length;
    const totalPoolSv = (hp.souvenirPool || []).length + (hp.flexSouvenirPool || []).length;
    const secTabs = [
      ['all', '全部面板'],
      ['stats', '基础属性'],
      ['pools', '物品与纪念品池（' + totalPoolEquip + ' / ' + totalPoolSv + '）'],
      ['base', '基础技能（' + (hp.baseAbilities || []).length + '）'],
      ['skills', '技能强化（' + skillItems.length + '）'],
      ['souvenirs', '专属纪念品（' + (souvenirItems.length + affixItems.length) + '）'],
    ];

    const showPools = state.heroSection === 'all' || state.heroSection === 'pools';
    const showBase = state.heroSection === 'all' || state.heroSection === 'base';
    const showSkills = state.heroSection === 'all' || state.heroSection === 'skills';
    const showSouvenirs = state.heroSection === 'all' || state.heroSection === 'souvenirs';

    let bodyHtml = (state.heroSection === 'all' && !tokens.length) || state.heroSection === 'stats'
      ? '<section class="content-section" aria-labelledby="hd-stats"><div class="section-head">' +
          '<h2 id="hd-stats">基础属性与成长</h2><span class="section-meta">裸装预览</span></div>' +
          renderHeroHud(heroObj, state.heroPreviewLevel, null) + '</section>'
      : '';

    if (showPools && (shopPoolObjs.length || antiquePoolObjs.length || extraAntiqueObjs.length || totalSvPoolCount)) {
      const renderSvPoolBtn = (sv, roleText) => {
        const svDispName = sv.locName || sv.name;
        return (
          '<button type="button" class="pool-item-btn" data-inspect="' + esc(sv.id) + '">' +
            renderIconAsset(sv.icon, '', '', 36, 36) +
            '<span class="pool-item-meta">' +
              '<span class="pool-item-name">' + highlightText(svDispName, tokens) + '</span>' +
              '<span class="picker-row-sub">' + esc(roleText) + '</span>' +
            '</span>' +
          '</button>'
        );
      };

      const renderEquipPoolBtn = (eq, opts) => {
        const isOwned = Boolean(opts && opts.owned);
        const tagText = (opts && opts.tagText) || '';
        const tagTitle = (opts && opts.tagTitle) || '';
        const costHtml = eq.cost > 0 ? '<span class="recipe-node-cost">' + formatNumber(eq.cost) + '</span>' : '';
        const tagHtml = tagText ? '<span class="pool-owned-tag">' + esc(tagText) + '</span>' : '';
        return (
          '<button type="button" class="pool-item-btn' + (isOwned ? ' is-owned' : '') + '" data-inspect-equip="' + esc(eq.key) + '"' + (tagTitle ? ' title="' + esc(tagTitle) + '"' : '') + '>' +
            renderIconAsset(eq.icon, '', '', 44, 32) +
            '<span class="pool-item-meta">' +
              '<span class="pool-item-name">' + highlightText(eq.name, tokens) + '</span>' +
              '<span class="pool-item-subrow">' + costHtml + tagHtml + '</span>' +
            '</span>' +
          '</button>'
        );
      };

      bodyHtml +=
        '<section class="content-section" aria-labelledby="hd-pools">' +
          '<div class="section-head">' +
            '<h2 id="hd-pools">专属商店物品池、古董池与纪念品池</h2>' +
            '<span class="section-meta">商店 ' + shopPoolObjs.length + ' / 古董 ' + antiquePoolObjs.length + (extraAntiqueObjs.length ? ' (+' + extraAntiqueObjs.length + ' 可合)' : '') + ' / 纪念品 ' + souvenirMainItems.length + '+' + souvenirFlexItems.length + '</span>' +
          '</div>' +
          (shopPoolObjs.length
            ? '<div class="ledger-group">' +
                '<div class="ledger-group-head"><h3 class="ledger-group-title"><span>商店物品池</span></h3><span class="ledger-group-count">' + shopPoolObjs.length + ' 件</span></div>' +
                '<div class="pool-grid">' +
                  shopPoolObjs.map((eq) => renderEquipPoolBtn(eq, null)).join('') +
                '</div>' +
              '</div>'
            : '') +
          (antiquePoolObjs.length
            ? '<div class="ledger-group">' +
                '<div class="ledger-group-head"><h3 class="ledger-group-title"><span>英雄古董池（直接可刷）</span></h3><span class="ledger-group-count">已获取 ' + antiquePoolObjs.filter((e) => isAntiqueOwned(e.key)).length + ' / ' + antiquePoolObjs.length + ' 件</span></div>' +
                '<div class="pool-grid">' +
                  antiquePoolObjs.map((eq) => {
                    const owned = isAntiqueOwned(eq.key);
                    return renderEquipPoolBtn(eq, { owned, tagText: owned ? '已获取' : '未获取' });
                  }).join('') +
                '</div>' +
              '</div>'
            : '') +
          (extraAntiqueObjs.length
            ? '<div class="ledger-group">' +
                '<div class="ledger-group-head"><h3 class="ledger-group-title"><span>前置与跨池材料可合成的古董</span></h3><span class="ledger-group-count">' + extraAntiqueObjs.length + ' 件</span></div>' +
                '<div class="pool-grid">' +
                  extraAntiqueObjs.map((entry) => {
                    const eq = entry.eq;
                    const owned = isAntiqueOwned(eq.key);
                    const fullVia = entry.via === 'sub'
                      ? '拆解前置可合：' + entry.parents.map((pk) => { const p = equipByKey.get(pk); return p ? p.name : pk; }).join(' / ')
                      : (eq.recipe && eq.recipe.scrollCost === 0 ? '跨池配件直合（0 卷轴）' : '跨池配件可合成');
                    const shortVia = entry.via === 'sub'
                      ? '前置'
                      : (eq.recipe && eq.recipe.scrollCost === 0 ? '0卷轴' : '跨池');
                    return renderEquipPoolBtn(eq, {
                      owned,
                      tagText: owned ? '已获取 · ' + shortVia : shortVia,
                      tagTitle: fullVia,
                    });
                  }).join('') +
                '</div>' +
              '</div>'
            : '') +
          (souvenirMainItems.length
            ? '<div class="ledger-group">' +
                '<div class="ledger-group-head"><h3 class="ledger-group-title"><span>核心纪念品池</span></h3><span class="ledger-group-count">' + souvenirMainItems.length + ' 件</span></div>' +
                '<div class="pool-grid">' +
                  souvenirMainItems.map((sv) => renderSvPoolBtn(sv, sv.hero ? '英雄专属' : '核心池')).join('') +
                '</div>' +
              '</div>'
            : '') +
          (souvenirFlexItems.length
            ? '<div class="ledger-group">' +
                '<div class="ledger-group-head"><h3 class="ledger-group-title"><span>弹性纪念品池</span></h3><span class="ledger-group-count">' + souvenirFlexItems.length + ' 件</span></div>' +
                '<div class="pool-grid">' +
                  souvenirFlexItems.map((sv) => renderSvPoolBtn(sv, '弹性池')).join('') +
                '</div>' +
              '</div>'
            : '') +
        '</section>';
    }

    const inlinedSkillNames = new Set();

    if (showBase && hp.baseAbilities && hp.baseAbilities.length) {
      const cdIcon = UI_ICONS.cooldown && ASSETS[UI_ICONS.cooldown]
        ? '<img src="' + ASSETS[UI_ICONS.cooldown] + '" width="14" height="14" alt="" decoding="async">'
        : '';

      const normParamStem = (txt) => String(txt || '')
        .replace(/（[^）]*）|\([^)]*\)/g, '')
        .replace(/[：:%\s/·\-+]/g, '')
        .toLowerCase();

      const renderBaseAbilityCard = (ab) => {
        const cdArr = Array.isArray(ab.cd) ? ab.cd : (ab.cd ? [String(ab.cd)] : []);
        const manaArr = Array.isArray(ab.mana) ? ab.mana : (ab.mana ? [String(ab.mana)] : []);
        const params = ab.params || [];
        const isModified = Boolean(ab.changed || ab.isNew);
        const isWide = (ab.levels || 1) > 4;
        const abAugs = skillGroups.get(ab.name) || [];
        if (abAugs.length) inlinedSkillNames.add(ab.name);

        const augStems = [];
        abAugs.forEach((it) => {
          (it.attrs || []).forEach((a) => {
            const st = normParamStem(a.name);
            if (st.length >= 2) augStems.push(st);
          });
        });
        const isParamAugmentable = (label) => {
          if (!augStems.length) return false;
          const st = normParamStem(label);
          if (st.length < 2) return false;
          return augStems.some((as) => as.includes(st) || st.includes(as));
        };

        // Split scaling (per-level) rows vs constant single-value params
        const scalingRows = [];
        const scalarRows = [];
        params.forEach((p) => {
          if (p.values && p.values.length > 1) scalingRows.push(p);
          else if (p.values && p.values.length === 1) scalarRows.push(p);
        });
        if (cdArr.length > 1) {
          scalingRows.push({
            label: '冷却时间（秒）',
            values: cdArr,
            change: ab.cdChanged ? 'chg' : '',
            base: ab.baseCd || null,
          });
        } else if (cdArr.length === 1 && ab.cdChanged) {
          scalarRows.push({
            label: '冷却时间（秒）',
            values: cdArr,
            change: 'chg',
            base: ab.baseCd || null,
          });
        }
        if (manaArr.length > 1) {
          scalingRows.push({
            label: '魔法消耗',
            values: manaArr,
            change: ab.manaChanged ? 'chg' : '',
            base: ab.baseMana || null,
          });
        } else if (manaArr.length === 1 && ab.manaChanged) {
          scalarRows.push({
            label: '魔法消耗',
            values: manaArr,
            change: 'chg',
            base: ab.baseMana || null,
          });
        }

        const rankCount = scalingRows.length
          ? Math.max(...scalingRows.map((r) => r.values.length))
          : 0;

        let levelTableHtml = '';
        if (rankCount > 1) {
          const headCols = [];
          for (let lv = 1; lv <= rankCount; lv++) {
            headCols.push('<th scope="col">' + lv + '级</th>');
          }
          const bodyRows = scalingRows.map((r) => {
            const rowChanged = r.change === 'chg' || r.change === 'new';
            const badgeHtml = r.change === 'new'
              ? '<span class="ab-chg-badge">新增</span>'
              : (r.change === 'chg' ? '<span class="ab-chg-badge">改动</span>' : '');
            const augBadgeHtml = isParamAugmentable(r.label)
              ? '<span class="ab-aug-tag">可强化</span>'
              : '';
            const baseRef = r.base && r.base.length
              ? '<span class="ab-base-ref">原版 ' + esc(r.base.join(' / ')) + (r.pct ? '%' : '') + '</span>'
              : '';
            const cells = [];
            for (let i = 0; i < rankCount; i++) {
              const v = r.values[Math.min(i, r.values.length - 1)] || '-';
              cells.push('<td>' + esc(v + (r.pct && v !== '-' ? '%' : '')) + '</td>');
            }
            return (
              '<tr' + (rowChanged ? ' class="ab-row-changed"' : '') + '>' +
                '<th scope="row">' +
                  '<span class="ab-param-label"><span>' + esc(r.label) + '</span>' + badgeHtml + augBadgeHtml + '</span>' +
                  baseRef +
                '</th>' +
                cells.join('') +
              '</tr>'
            );
          }).join('');

          levelTableHtml =
            '<div class="ab-level-table-wrap">' +
              '<table class="ab-level-table' + (rankCount > 4 ? ' ab-level-table--many' : '') + '">' +
                '<thead><tr><th scope="col">属性</th>' + headCols.join('') + '</tr></thead>' +
                '<tbody>' + bodyRows + '</tbody>' +
              '</table>' +
            '</div>';
        }

        let scalarHtml = '';
        if (scalarRows.length) {
          scalarHtml =
            '<div class="scalar-list">' +
              scalarRows.map((r) => {
                const rowChanged = r.change === 'chg' || r.change === 'new';
                const valStr = r.values[0] + (r.pct ? '%' : '');
                const baseTitle = r.base && r.base.length ? '原版：' + r.base.join(' / ') + (r.pct ? '%' : '') : '';
                const augTag = isParamAugmentable(r.label) ? '<span class="ab-aug-tag">可强化</span>' : '';
                return (
                  '<span class="scalar-item' + (rowChanged ? ' ab-scalar-changed' : '') + '"' + (baseTitle ? ' title="' + esc(baseTitle) + '"' : '') + '>' +
                    '<span class="scalar-key">' + esc(r.label) + (r.change === 'new' ? '（新增）' : (r.change === 'chg' ? '（改动）' : '')) + augTag + '</span>' +
                    '<span class="scalar-val">' + esc(valStr) + '</span>' +
                    (baseTitle ? '<span class="dt-base-hint">' + esc(baseTitle) + '</span>' : '') +
                  '</span>'
                );
              }).join('') +
            '</div>';
        }

        // Level-1 Ultimate Souvenir Callout
        let lv1Html = '';
        if (ab.lv1Souvenir) {
          const svItem = souvenirByName.get(ab.lv1Souvenir);
          lv1Html =
            '<div class="ab-lv1-callout">' +
              '<span class="tag-static tag-static--gold">1 级可学习</span>' +
              '<span class="tag-static">最高等级 +1</span>' +
              (svItem
                ? '<button type="button" class="jump-chip jump-chip--souvenir" data-inspect="' + esc(svItem.id) + '" title="查看专属纪念品详情">' +
                    '专属纪念品：' + esc(ab.lv1Souvenir) +
                  '</button>'
                : '<span>专属纪念品：' + esc(ab.lv1Souvenir) + '</span>') +
            '</div>';
        }

        const roleTag = ab.role === 'ultimate'
          ? '<span class="tag-static tag-static--gold">终极技能</span>'
          : (ab.role === 'innate' ? '<span class="tag-static">先天技能</span>' : '');
        const modTag = ab.isNew
          ? '<span class="tag-static tag-static--dc">奇境专属</span>'
          : (ab.changed ? '<span class="tag-static tag-static--dc">奇境改动</span>' : '');
        const augCountTag = abAugs.length
          ? '<span class="ab-aug-tag">可强化 · ' + abAugs.length + '</span>'
          : '';

        const notesHtml = (ab.notes || []).map((nt) => (
          '<div class="dt-note-box">' + nt + '</div>'
        )).join('');

        const inlineAugsHtml = abAugs.length
          ? '<details class="ab-inline-augs" open>' +
              '<summary>可强化词条（' + abAugs.length + ' 条）</summary>' +
              '<div class="ab-inline-aug-list">' +
                abAugs.map((it) => {
                  const tierClasses = ['common', 'uncommon', 'rare', 'legendary'];
                  const attrsHtml = (it.attrs || []).map((a) => {
                    const vals = Array.isArray(a.values) ? a.values : [];
                    const valsHtml = vals.length
                      ? vals.map((v, vi) => '<span class="ab-aug-t ab-aug-t--' + (tierClasses[vi] || 'common') + '">' + esc(v) + '</span>').join('<span class="ab-aug-sep">/</span>')
                      : (a.raw ? '<span class="ab-aug-t ab-aug-t--common">' + esc(a.raw) + '</span>' : '');
                    return '<span class="ab-inline-aug-attr"><span>' + highlightText(a.name, tokens) + '</span>' + valsHtml + '</span>';
                  }).join('');
                  const descTxt = it.desc && it.desc !== ICU_LUCKY_RAW ? it.desc : '';
                  return (
                    '<button type="button" class="ab-inline-aug-row" data-inspect="' + esc(it.id) + '">' +
                      '<span class="ab-inline-aug-head">' +
                        '<strong>' + highlightText(it.locName || it.name, tokens) + '</strong>' +
                        (descTxt ? '<span class="ab-inline-aug-desc">' + highlightText(descTxt, tokens) + '</span>' : '') +
                      '</span>' +
                      (attrsHtml ? '<span class="ab-inline-aug-attrs">' + attrsHtml + '</span>' : '') +
                    '</button>'
                  );
                }).join('') +
              '</div>' +
            '</details>'
          : '';

        return (
          '<article class="dota-tooltip ability-card' + (isModified ? ' is-dc-modified' : '') + (isWide ? ' ability-card--wide' : '') + '">' +
            '<div class="dt-header">' +
              renderIconAsset(ab.icon, 'dt-icon dt-icon--spell', '', 48, 48) +
              '<div class="dt-head-main">' +
                '<div class="dt-title-row">' +
                  '<div class="dt-title">' + esc(ab.name) + '</div>' +
                  (ab.en ? '<small class="dt-en-name">' + esc(ab.en) + '</small>' : '') +
                  roleTag +
                  modTag +
                  augCountTag +
                '</div>' +
                '<div class="dt-head-meta">' +
                  '<span>' + esc(ab.behavior || '技能') + '</span>' +
                  (ab.damageType ? '<span>' + esc(ab.damageType) + '</span>' : '') +
                  (ab.charges ? '<span>充能 ' + esc(ab.charges) + '</span>' : '') +
                  (cdArr.length
                    ? '<span class="dt-cd' + (ab.cdChanged ? ' is-dc-changed' : '') + '"' + (ab.baseCd ? ' title="原版冷却：' + esc(ab.baseCd.join(' / ')) + ' 秒"' : '') + '>' +
                        cdIcon + esc(cdArr.join(' / ')) + ' 秒' +
                      '</span>'
                    : '') +
                  (manaArr.length
                    ? '<span class="dt-mana' + (ab.manaChanged ? ' is-dc-changed' : '') + '"' + (ab.baseMana ? ' title="原版魔法：' + esc(ab.baseMana.join(' / ')) + '"' : '') + '>' +
                        '<span class="dt-mana-pip" aria-hidden="true"></span>' + esc(manaArr.join(' / ')) +
                      '</span>'
                    : '') +
                '</div>' +
              '</div>' +
            '</div>' +
            '<div class="dt-body">' +
              lv1Html +
              (ab.desc ? '<div class="dt-box-body">' + ab.desc + '</div>' : '') +
              levelTableHtml +
              scalarHtml +
              notesHtml +
              inlineAugsHtml +
            '</div>' +
          '</article>'
        );
      };

      const changedCnt = hp.baseAbilities.filter((ab) => ab.changed || ab.isNew).length;
      bodyHtml +=
        '<section class="content-section" aria-labelledby="hd-base-abis">' +
          '<div class="section-head">' +
            '<h2 id="hd-base-abis">基础技能</h2>' +
            '<span class="section-meta">' + hp.baseAbilities.length + ' 个技能' + (changedCnt ? '，其中 ' + changedCnt + ' 项含奇境改动' : '') + (inlinedSkillNames.size ? '（含内联技能强化）' : '') + '</span>' +
          '</div>' +
          '<div class="base-abi-grid">' +
            hp.baseAbilities.map(renderBaseAbilityCard).join('') +
          '</div>' +
        '</section>';
    }

    if (showSkills && skillItems.length) {
      const skillEntries = state.heroSection === 'all' && inlinedSkillNames.size
        ? Array.from(skillGroups.entries()).filter(([skillName]) => !inlinedSkillNames.has(skillName))
        : Array.from(skillGroups.entries());
      if (skillEntries.length) {
        const shownCount = skillEntries.reduce((acc, [, arr]) => acc + arr.length, 0);
        bodyHtml +=
          '<section class="content-section" aria-labelledby="hd-skills">' +
            '<div class="section-head">' +
              '<h2 id="hd-skills">' + (state.heroSection === 'all' && inlinedSkillNames.size ? '其余技能强化' : '英雄技能强化') + '</h2>' +
              '<span class="section-meta">' + skillEntries.length + ' 组，共 ' + shownCount + ' 条强化</span>' +
            '</div>' +
            skillEntries.map(([skillName, items]) => (
              '<div class="ledger-group">' +
                '<div class="ledger-group-head">' +
                  '<h3 class="ledger-group-title">' +
                    renderSkillGroupIcons(heroObj.name, skillName) +
                    '<span>' + highlightText(skillName, tokens) + '</span>' +
                  '</h3>' +
                  '<span class="ledger-group-count">' + items.length + ' 条</span>' +
                '</div>' +
                '<div class="ledger-list">' +
                  items.map((it) => renderLedgerRow(it, tokens, { hideHeroChip: true, hideTargetChip: true })).join('') +
                '</div>' +
              '</div>'
            )).join('') +
          '</section>';
      }
    }

    if (showSouvenirs && (souvenirItems.length || affixItems.length)) {
      const affixesBySv = new Map();
      const matchedAffixIds = new Set();
      souvenirItems.forEach((sv) => {
        const names = new Set([sv.name, sv.locName].filter(Boolean));
        const list = affixItems.filter((af) => names.has(af.target));
        list.forEach((af) => matchedAffixIds.add(af.id));
        affixesBySv.set(sv.id, list);
      });
      const leftoverAffixes = affixItems.filter((af) => !matchedAffixIds.has(af.id));

      bodyHtml +=
        '<section class="content-section" aria-labelledby="hd-souvenirs">' +
          '<div class="section-head">' +
            '<h2 id="hd-souvenirs">专属纪念品与镶嵌词条</h2>' +
            '<span class="section-meta">' + souvenirItems.length + ' 件英雄专属纪念品 / ' + affixItems.length + ' 条可镶嵌强化词条</span>' +
          '</div>' +
          (souvenirItems.length
            ? '<div class="hero-sv-bundle-grid">' +
                souvenirItems.map((sv) => {
                  const svAffixes = affixesBySv.get(sv.id) || [];
                  const inBuild = buildState.souvenirs.includes(sv.id);
                  const descText = sv.desc === ICU_LUCKY_RAW ? ICU_LUCKY_READABLE : (sv.desc || '');
                  return (
                    '<article class="hero-souvenir-bundle">' +
                      '<div class="hero-sv-bundle-head">' +
                        '<div class="hero-sv-bundle-title">' +
                          renderMiniItemIcon(sv) +
                          '<div>' +
                            '<h3>' + highlightText(sv.locName || sv.name, tokens) + '</h3>' +
                            (sv.locName && sv.name && sv.locName !== sv.name ? '<span class="section-meta">' + esc(sv.name) + '</span>' : '') +
                          '</div>' +
                        '</div>' +
                        '<div class="hero-sv-bundle-actions">' +
                          '<button type="button" class="btn btn--quiet btn--compact" data-inspect="' + esc(sv.id) + '">详情</button>' +
                          '<button type="button" class="btn btn--compact" data-add-souvenir-to-build="' + esc(sv.id) + '" data-souvenir-hero="' + esc(heroObj.name) + '">' + (inBuild ? '已在自组Build' : '加入自组Build') + '</button>' +
                        '</div>' +
                      '</div>' +
                      (descText ? '<p class="hero-sv-bundle-desc">' + highlightText(descText, tokens) + '</p>' : '') +
                      (sv.attrs && sv.attrs.length ? renderAttributesHtml(sv, tokens, state.tier, false) : '') +
                      (svAffixes.length
                        ? '<div class="hero-sv-bundle-affixes">' +
                            '<div class="hero-sv-bundle-subhead"><span>可镶嵌强化词条（' + svAffixes.length + ' 条）</span></div>' +
                            '<div class="ledger-list">' +
                              svAffixes.map((af) => renderLedgerRow(af, tokens, { hideHeroChip: true, hideTargetChip: true })).join('') +
                            '</div>' +
                          '</div>'
                        : '') +
                    '</article>'
                  );
                }).join('') +
              '</div>'
            : '') +
          (leftoverAffixes.length
            ? '<div class="ledger-group" style="margin-top:var(--space-sm)">' +
                '<div class="ledger-group-head"><h3 class="ledger-group-title"><span>其余匹配纪念品词条</span></h3><span class="ledger-group-count">' + leftoverAffixes.length + ' 条</span></div>' +
                '<div class="ledger-list">' +
                  leftoverAffixes.map((it) => renderLedgerRow(it, tokens, { hideHeroChip: true })).join('') +
                '</div>' +
              '</div>'
            : '') +
        '</section>';
    }

    if (!bodyHtml) {
      bodyHtml = renderEmptyState(
        heroObj.name + ' 下无匹配条目',
        '当前英雄专题未匹配“' + state.q + '”。',
        '在全部 ' + formatNumber(DATA.items.length) + ' 条图鉴条目中搜索',
        'data-widen-search="1"'
      );
    }

    dom.viewRoot.innerHTML =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            renderHeroAvatar(heroObj.name, 'hero-avatar-lg', 80, 45) +
            '<h1>' + esc(heroObj.name) + '</h1>' +
            formatHeroUnlockBadge(heroObj) +
            '<span class="view-subtitle">' +
              [
                heroObj.primaryAttr,
                heroObj.attackType,
                '商店池 ' + (heroObj.shopPoolCount || 0) + ' 件',
                '古董池 ' + (heroObj.antiquePoolCount || 0) + (heroObj.extraAntiqueCount ? '+' + heroObj.extraAntiqueCount : '') + ' 件',
                '纪念品池 ' + ((heroObj.souvenirMainCount || 0) + (heroObj.souvenirFlexCount || 0)) + ' 件',
                heroObj.skillCount + ' 项技能强化',
              ].filter(Boolean).join('，') +
            '</span>' +
          '</div>' +
          '<div class="view-header-tools">' +
            '<button type="button" class="btn" data-build-with-hero="' + esc(heroObj.name) + '">以此英雄自组Build</button>' +
            '<button type="button" class="btn btn--quiet" data-jump-plaza-hero="' + esc(heroObj.name) + '">广场配装</button>' +
            '<label for="dossier-hero-select" class="visually-hidden">切换英雄专题</label>' +
            '<select id="dossier-hero-select" class="select-control">' + heroOptions + '</select>' +
          '</div>' +
        '</div>' +
        '<div class="filter-bar">' +
          '<div class="seg-group" role="group" aria-label="英雄专题分段">' +
            secTabs.map(([val, lbl]) => (
              '<button type="button" class="seg-btn" data-set-hsec="' + val + '" aria-pressed="' + (state.heroSection === val ? 'true' : 'false') + '">' + lbl + '</button>'
            )).join('') +
          '</div>' +
          (state.heroSection === 'stats' ? '' : renderTierFocusControl()) +
        '</div>' +
      '</section>' +
      bodyHtml;

    const sel = document.getElementById('dossier-hero-select');
    bindLevelPreview(heroObj, null, (level, commit) => {
      state.heroPreviewLevel = level;
      if (commit) writeHash(false);
    });
    if (sel) {
      sel.addEventListener('change', () => {
        state.hero = sel.value;
        writeHash(true);
        renderApp();
      });
    }
  }

  // ==================== ACHIEVEMENTS VIEW ====================

  function renderAchStarIcon(done) {
    const key = done ? UI_ICONS.starOn : UI_ICONS.starOff;
    if (key && ASSETS[key]) {
      return '<img class="ach-star-img" src="' + ASSETS[key] + '" width="22" height="22" alt="" decoding="async">';
    }
    return done
      ? '<svg width="18" height="18" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M12 2l3.09 6.26L22 9.27l-5 4.87 1.18 6.88L12 17.77l-6.18 3.25L7 14.14 2 9.27l6.91-1.01L12 2z"/></svg>'
      : '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true"><path d="M12 2l3.09 6.26L22 9.27l-5 4.87 1.18 6.88L12 17.77l-6.18 3.25L7 14.14 2 9.27l6.91-1.01L12 2z"/></svg>';
  }

  function renderAchievementExtraHtml(a, antCounts, treeTotals, otherDoneCount) {
    const parts = [];
    if (a.key === 'discover_all_antiques') {
      const remain = Math.max(0, a.target - antCounts.achOwned);
      parts.push(
        '<span class="tag-static' + (remain === 0 ? ' tag-static--ok' : ' tag-static--gold') + '">成就进度：' + Math.min(antCounts.achOwned, a.target) + ' / ' + a.target + '（可从 ' + antCounts.achTotal + ' 件中任选）</span>'
      );
      if (remain > 0) {
        parts.push(
          '<button type="button" class="jump-chip" data-jump-unowned-antiques="ach">查看未获取成就古董（' + (antCounts.achTotal-antCounts.achOwned) + ' 件）</button>'
        );
      } else {
        parts.push('<button type="button" class="jump-chip" data-jump-cat="antique">查看古董列表</button>');
      }
    } else if (a.key === 'discover_an_antique') {
      parts.push('<span class="tag-static' + (antCounts.oneOwned > 0 ? ' tag-static--ok' : '') + '">名单内古董：已标记 ' + antCounts.oneOwned + ' / ' + antCounts.oneTotal + '</span>');
      parts.push('<button type="button" class="jump-chip" data-jump-unowned-antiques="ach">前往古董列表</button>');
    } else if (a.key === 'upgrade_points_1' || a.key === 'upgrade_points_40' || a.key === 'upgrade_points_80') {
      const target = a.target || 1;
      parts.push('<span class="tag-static">条件：局外累计获得 ' + target + ' 点升级点数</span>');
      parts.push('<button type="button" class="jump-chip" data-jump-cat="blessing">前往永久升级树</button>');
    } else if (a.key === 'unlock_a_hero' || a.key === 'unlock_all_heroes' || a.key === 'beat_ascension_3_all_heroes') {
      parts.push('<button type="button" class="jump-chip" data-nav="overview">英雄总览与解锁条件</button>');
    } else if (a.key === 'win_with_all_souvenirs') {
      parts.push('<button type="button" class="jump-chip" data-jump-cat="souvenir_effect">查看全部 ' + DATA.meta.souvenirCount + ' 件纪念品</button>');
    } else if (a.key === 'all_achievements') {
      const otherTotal = Math.max(0, ACHIEVEMENTS.length - 1);
      parts.push('<span class="tag-static' + (otherDoneCount >= otherTotal ? ' tag-static--ok' : '') + '">其余成就：' + otherDoneCount + ' / ' + otherTotal + '</span>');
    } else if (a.target && a.target > 1) {
      parts.push('<span class="tag-static">目标数值：' + formatNumber(a.target) + '</span>');
    }
    if (a.configMinAscension != null && a.ascension != null && a.configMinAscension !== a.ascension) {
      parts.push(
        '<p class="inline-cal-note is-warn">成就文案要求' + esc(difficultyLabel(a.ascension)) + '及以上；客户端配置的最低门槛为' +
          esc(difficultyLabel(a.configMinAscension)) + (a.chapter2 ? '，且需第二幕第二章' : '') + '。</p>'
      );
    }
    if (a.key === 'beat_ascension_5') {
      parts.push('<span class="section-meta">成就文案中的“癫狂”就是难度选择界面中的“疯魔”。</span>');
    }
    return parts.length ? '<div class="ach-extra">' + parts.join('') + '</div>' : '';
  }

  function renderAchievementsView() {
    const tokens = parseQueryTokens(state.q);
    const total = ACHIEVEMENTS.length;
    const doneTotal = completedAchievements.size;
    const todoTotal = total - doneTotal;
    const pct = total ? Math.round((doneTotal / total) * 100) : 0;
    const antCounts = getOwnedAntiqueCounts();
    const treeTotals = computeTreeTotals();
    const otherDoneCount = ACHIEVEMENTS.filter((a) => a.key !== 'all_achievements' && completedAchievements.has(a.key)).length;

    const groupStats = { challenge: { total: 0, done: 0 }, collection: { total: 0, done: 0 }, milestone: { total: 0, done: 0 } };
    ACHIEVEMENTS.forEach((a) => {
      const g = groupStats[a.group] || groupStats.milestone;
      g.total += 1;
      if (completedAchievements.has(a.key)) g.done += 1;
    });

    let list = ACHIEVEMENTS;
    if (state.achStatus === 'todo') list = list.filter((a) => !completedAchievements.has(a.key));
    else if (state.achStatus === 'done') list = list.filter((a) => completedAchievements.has(a.key));
    if (state.achGroup !== 'all') list = list.filter((a) => a.group === state.achGroup);
    if (tokens.length) list = list.filter((a) => tokens.every((t) => a._hay.includes(t)));

    const statusTabs = [
      ['all', '全部（' + total + '）'],
      ['todo', '未完成（' + todoTotal + '）'],
      ['done', '已完成（' + doneTotal + '）'],
    ];

    const groupTabs = [
      ['all', '全部分类'],
      ['challenge', '难度与通关（' + groupStats.challenge.total + '）'],
      ['collection', '收集与养成（' + groupStats.collection.total + '）'],
      ['milestone', '对局里程碑（' + groupStats.milestone.total + '）'],
    ];

    const undoBanner = lastClearedAchs && lastClearedAchs.length
      ? '<div class="status-banner" role="status"><span>已清空 ' + lastClearedAchs.length + ' 项成就进度。</span><button type="button" class="btn btn--quiet btn--compact" id="ach-undo-clear-btn">撤销</button></div>'
      : '';

    const rowsHtml = list.map((a) => {
      const done = completedAchievements.has(a.key);
      const ascLabel = difficultyLabel(a.ascension);
      return (
        '<article class="ach-row' + (done ? ' is-done' : '') + '">' +
          '<button type="button" class="ach-star-btn" data-toggle-ach="' + esc(a.key) + '" aria-pressed="' + (done ? 'true' : 'false') + '" aria-label="' + esc(a.desc + (done ? '，已完成，点击取消' : '，未完成，点击标记完成')) + '">' +
            renderAchStarIcon(done) +
          '</button>' +
          '<div class="ach-body">' +
            '<div class="ach-meta">' +
              '<span class="ledger-seq">#' + a.id + '</span>' +
              '<span class="tag-static">' + esc(ACH_GROUP_LABELS[a.group] || '里程碑') + '</span>' +
              (ascLabel ? '<span class="tag-static tag-static--gold">' + esc(ascLabel) + '</span>' : '') +
              (a.chapter2 ? '<span class="tag-static">第二幕第二章</span>' : '') +
            '</div>' +
            '<p class="ach-desc">' + highlightText(a.desc, tokens) + '</p>' +
            renderAchievementExtraHtml(a, antCounts, treeTotals, otherDoneCount) +
          '</div>' +
          '<div class="ach-actions">' +
            '<button type="button" class="btn btn--quiet owned-btn" data-toggle-ach="' + esc(a.key) + '" aria-pressed="' + (done ? 'true' : 'false') + '">' +
              '<span class="owned-dot" aria-hidden="true"></span>' +
              '<span>' + (done ? '已完成' : '未完成') + '</span>' +
            '</button>' +
          '</div>' +
        '</article>'
      );
    }).join('');

    dom.viewRoot.innerHTML =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            '<h1>成就</h1>' +
            '<span class="view-subtitle">已完成 ' + doneTotal + ' / ' + total + '（' + pct + '%）</span>' +
          '</div>' +
          '<div class="view-header-tools">' +
            '<button type="button" class="btn btn--quiet" data-jump-unowned-antiques="ach">未获取古董（' + (antCounts.achTotal - antCounts.achOwned) + '）</button>' +
            '<button type="button" class="btn btn--quiet" id="ach-clear-btn"' + (doneTotal === 0 ? ' disabled' : '') + '>清空进度</button>' +
          '</div>' +
        '</div>' +
        '<div class="ach-progress-strip" aria-label="成就进度总览">' +
          '<div class="ach-progress-top">' +
            '<div class="ach-progress-main">' +
              '<span class="ach-progress-num">' + doneTotal + ' / ' + total + '</span>' +
              '<span class="ach-progress-pct">' + pct + '%</span>' +
            '</div>' +
            '<div class="ach-progress-cats">' +
              '<span>难度与通关 ' + groupStats.challenge.done + '/' + groupStats.challenge.total + '</span>' +
              '<span>收集与养成 ' + groupStats.collection.done + '/' + groupStats.collection.total + '</span>' +
              '<span>对局里程碑 ' + groupStats.milestone.done + '/' + groupStats.milestone.total + '</span>' +
              '<span>成就古董 ' + antCounts.achOwned + '/' + antCounts.achTotal + '</span>' +
            '</div>' +
          '</div>' +
          '<div class="ach-progress-track" role="progressbar" aria-valuenow="' + doneTotal + '" aria-valuemin="0" aria-valuemax="' + total + '" aria-label="成就总体完成进度">' +
            '<div class="ach-progress-fill" style="width:' + pct + '%"></div>' +
          '</div>' +
        '</div>' +
        '<div class="filter-bar">' +
          '<div class="filter-group">' +
            '<span class="filter-label">完成状态</span>' +
            '<div class="seg-group" role="group" aria-label="按成就完成状态筛选">' +
              statusTabs.map(([val, lbl]) => (
                '<button type="button" class="seg-btn" data-set-astat="' + val + '" aria-pressed="' + (state.achStatus === val ? 'true' : 'false') + '">' + lbl + '</button>'
              )).join('') +
            '</div>' +
          '</div>' +
          '<div class="filter-group">' +
            '<span class="filter-label">成就分类</span>' +
            '<div class="seg-group" role="group" aria-label="按成就分类筛选">' +
              groupTabs.map(([val, lbl]) => (
                '<button type="button" class="seg-btn" data-set-agroup="' + val + '" aria-pressed="' + (state.achGroup === val ? 'true' : 'false') + '">' + lbl + '</button>'
              )).join('') +
            '</div>' +
          '</div>' +
        '</div>' +
      '</section>' +
      undoBanner +
      (list.length
        ? '<section class="ach-list" aria-label="成就列表">' + rowsHtml + '</section>'
        : renderEmptyState(
            '无匹配成就',
            '当前筛选条件下没有符合的成就。',
            '重置筛选',
            'data-reset-ach="1"'
          ));

    const clearBtn = document.getElementById('ach-clear-btn');
    if (clearBtn) {
      clearBtn.addEventListener('click', () => {
        if (!completedAchievements.size) return;
        lastClearedAchs = Array.from(completedAchievements);
        completedAchievements.clear();
        saveCompletedAchievements();
        renderApp();
      });
    }
    const undoBtn = document.getElementById('ach-undo-clear-btn');
    if (undoBtn) {
      undoBtn.addEventListener('click', () => {
        (lastClearedAchs || []).forEach((k) => completedAchievements.add(k));
        lastClearedAchs = null;
        saveCompletedAchievements();
        renderApp();
      });
    }
  }

  // ==================== MECHANICS & ELITE MODIFIERS VIEW ====================

  function renderMechanicsView() {
    const asc = MECHANICS.ascensions || [];
    const rars = MECHANICS.rarities || [];
    const tools = MECHANICS.socketTools || [];
    const elites = MECHANICS.elites || [];
    const npcs = MECHANICS.eventNpcs || [];

    dom.viewRoot.innerHTML =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            '<h1>机制与精英词缀</h1>' +
            '<span class="view-subtitle">难度、稀有度、镶孔工具与精英词缀</span>' +
          '</div>' +
          '<div class="view-header-tools">' +
            '<button type="button" class="btn btn--quiet" data-nav="hidden-mechanics">查看隐藏机制</button>' +
            '<button type="button" class="btn btn--quiet" data-nav="achievements">查看成就（' + completedAchievements.size + '/' + ACHIEVEMENTS.length + '）</button>' +
          '</div>' +
        '</div>' +
      '</section>' +

      '<section class="content-section" aria-labelledby="mech-rarity-h">' +
        '<div class="section-head">' +
          '<h2 id="mech-rarity-h">物品稀有度</h2>' +
          '<span class="section-meta">按镶嵌强化总等级划分</span>' +
        '</div>' +
        '<div class="rarity-strip">' +
          rars.map((r) => (
            '<div class="rarity-tile rarity-tile--' + esc(r.key) + '">' +
              '<div class="rarity-tile-bar" aria-hidden="true"></div>' +
              '<div class="rarity-tile-body">' +
                '<strong>' + esc(r.name) + '</strong>' +
                '<span class="section-meta">' +
                  (r.key === 'eldritch'
                    ? '附带负面代价'
                    : (r.maxLevel >= 100 ? '总级 ' + r.minLevel + '+' : '总级 ' + r.minLevel + ' ~ ' + r.maxLevel)) +
                '</span>' +
              '</div>' +
            '</div>'
          )).join('') +
        '</div>' +
      '</section>' +

      '<section class="content-section" aria-labelledby="mech-tools-h">' +
        '<div class="section-head">' +
          '<h2 id="mech-tools-h">镶孔工具与奇境工匠</h2>' +
          '<span class="section-meta">' + (tools.length + npcs.length) + ' 项</span>' +
        '</div>' +
        '<div class="base-abi-grid">' +
          tools.map((t) => (
            '<div class="dota-tooltip">' +
              '<div class="dt-header">' +
                renderIconAsset(t.icon, 'dt-icon', '', 60, 44) +
                '<div class="dt-head-main">' +
                  '<div class="dt-title">' + esc(t.name) + '</div>' +
                  '<div class="dt-head-meta"><span>镶孔工具</span></div>' +
                '</div>' +
              '</div>' +
              '<div class="dt-body">' +
                (t.sections || []).map((s) => (
                  '<div class="dt-box dt-box--active">' +
                    (s.heading ? '<div class="dt-box-head"><span>' + esc(s.heading) + '</span></div>' : '') +
                    '<div class="dt-box-body">' + s.body + '</div>' +
                  '</div>'
                )).join('') +
              '</div>' +
            '</div>'
          )).join('') +
          npcs.map((n) => (
            '<div class="dota-tooltip">' +
              '<div class="dt-header">' +
                '<div class="dt-head-main">' +
                  '<div class="dt-title">' + esc(n.name) + '</div>' +
                  '<div class="dt-head-meta"><span>奇境 NPC</span><span>' + esc(n.role) + '</span></div>' +
                '</div>' +
              '</div>' +
              '<div class="dt-body">' +
                '<div class="dt-box dt-box--passive">' +
                  '<div class="dt-box-head"><span>' + esc(n.action) + '</span></div>' +
                  '<div class="dt-box-body">' + esc(n.desc) + (n.descNote ? '<p class="inline-cal-note">' + esc(n.descNote) + '</p>' : '') + '</div>' +
                '</div>' +
              '</div>' +
            '</div>'
          )).join('') +
        '</div>' +
      '</section>' +

      '<section class="content-section" aria-labelledby="mech-asc-h">' +
        '<div class="section-head mech-asc-head">' +
          '<div class="mech-asc-title-group">' +
            renderAscensionShieldHtml(ENDLESS_ASCENSION) +
            '<div>' +
              '<h2 id="mech-asc-h">挑战难度（飞升）</h2>' +
              '<span class="section-meta">' + asc.filter((a) => a.level < ENDLESS_ASCENSION).length + ' 个固定难度，之后为疯魔</span>' +
            '</div>' +
          '</div>' +
        '</div>' +
        '<p class="ledger-desc">花衣小丑和木偶王难度已开放。解锁疯魔后，每次击败科里奥克奇，下次挑战的难度都会提高。相对难度 1，每高一档，齿轮收益增加 ' + esc(DATA.intermission.rewardRules.cogsBonusPctPerDifficulty) + '%。</p>' +
        '<div class="asc-list">' +
          asc.map((a) => (
            '<div class="asc-row">' +
              '<span class="asc-name-wrap">' +
                (UI_ICONS.ascensionIcon && ASSETS[UI_ICONS.ascensionIcon]
                  ? '<img class="dc-inline-badge" src="' + ASSETS[UI_ICONS.ascensionIcon] + '" width="18" height="18" alt="" decoding="async">'
                  : '') +
                '<span class="asc-name">' + esc(difficultyLabel(a.level, a.level === ENDLESS_ASCENSION)) + '</span>' +
              '</span>' +
              '<div>' +
                '<p class="ledger-desc">' + esc(a.desc).replace(/\n/g, '<br>') + '</p>' +
                (a.descNote ? '<p class="inline-cal-note">' + esc(a.descNote) + '</p>' : '') +
              '</div>' +
            '</div>'
          )).join('') +
        '</div>' +
      '</section>' +

      '<section class="content-section" aria-labelledby="mech-elite-h">' +
        '<div class="section-head">' +
          '<h2 id="mech-elite-h">邪异精英词缀</h2>' +
          '<span class="section-meta">' + elites.length + ' 种</span>' +
        '</div>' +
        '<div class="elite-grid">' +
          elites.map((el) => (
            '<article class="elite-row">' +
              '<div class="ledger-head">' +
                '<h3>' + esc(el.name) + '</h3>' +
                '<span class="tag-static">' + esc(el.scope) + '</span>' +
                (el.minAscension > 0 ? '<span class="faction-pill faction-pill--warn">' + esc(difficultyLabel(el.minAscension)) + '起出现</span>' : '') +
              '</div>' +
              (el.summary ? '<p class="ledger-desc">' + esc(el.summary) + '</p>' : '') +
              '<div class="scalar-list">' +
                (el.params || []).map((p) => (
                  '<span class="scalar-item"><span class="scalar-key">' + esc(p.label) + '</span><span class="scalar-val">' + esc(p.value) + '</span></span>'
                )).join('') +
              '</div>' +
            '</article>'
          )).join('') +
        '</div>' +
      '</section>';
  }

  // ==================== STAGES, BOSSES, BONUS ROUNDS & INTERMISSION VIEWS ====================

  function factionPillClass(faction) {
    if (faction === '小丑') return 'faction-pill faction-pill--clown';
    if (faction === '青蛙') return 'faction-pill faction-pill--frog';
    if (faction === '宇宙') return 'faction-pill faction-pill--cosmic';
    if (faction === '坚守' || faction === '终章') return 'faction-pill faction-pill--gold';
    return 'faction-pill';
  }

  function formatUnitAttack(u) {
    if (!u) return '0';
    if (!u.dmgMin && !u.dmgMax) return '技能输出';
    return u.dmgMin === u.dmgMax ? String(u.dmgMin) : u.dmgMin + '-' + u.dmgMax;
  }

  function renderMapThumbHtml(mapKey, modeLabel) {
    const m = MAPS[mapKey];
    if (!m) return '';
    return (
      '<button type="button" class="map-thumb-btn" data-inspect-map="' + esc(mapKey) + '" title="查看大图：' + esc(m.name) + '">' +
        renderIconAsset(m.icon, 'map-thumb-img', '', 160, 160) +
        '<span class="map-thumb-caption">' +
          '<span class="map-thumb-name">' + esc(m.name) + '</span>' +
          '<span class="map-thumb-mode">' + esc(modeLabel || m.theme) + '</span>' +
        '</span>' +
      '</button>'
    );
  }

  function renderStageUnitRowHtml(uk, modesObj, tokens) {
    const u = ENEMY_UNITS[uk];
    if (!u) return '';
    const formatModeCounts = (modeObj) => {
      if (!modeObj) return '';
      const findCnt = (list) => {
        const hit = (list || []).find((x) => x.unit === uk);
        return hit ? hit.count : 0;
      };
      const parts = [];
      const ci = findCnt(modeObj.init);
      const cw = findCnt(modeObj.wave);
      const cf = findCnt(modeObj.flood);
      if (ci > 0) parts.push('初始 ' + ci);
      if (cw > 0) parts.push('波次 ' + cw);
      if (cf > 0) parts.push('追击 ' + cf);
      return parts.join(' / ');
    };
    const modeBadges = [];
    const hasArena = Boolean(modesObj && modesObj.arena);
    const hasLinear = Boolean(modesObj && modesObj.linear);
    const arenaTxt = hasArena ? formatModeCounts(modesObj.arena) : '';
    const linearTxt = hasLinear ? formatModeCounts(modesObj.linear) : '';
    if (hasArena && hasLinear) {
      if (arenaTxt && linearTxt && arenaTxt === linearTxt) {
        modeBadges.push('<span class="section-meta">竞技场与线性图：' + esc(arenaTxt) + '</span>');
      } else {
        if (arenaTxt) modeBadges.push('<span class="section-meta">竞技场：' + esc(arenaTxt) + '</span>');
        if (linearTxt) modeBadges.push('<span class="section-meta">线性图：' + esc(linearTxt) + '</span>');
      }
    } else if (arenaTxt) {
      modeBadges.push('<span class="section-meta">' + esc(arenaTxt) + '</span>');
    } else if (linearTxt) {
      modeBadges.push('<span class="section-meta">' + esc(linearTxt) + '</span>');
    }

    const abis = u.abilities || [];
    const abiPreview = abis.length
      ? '<div class="unit-abi-preview">' +
          abis.map((a) => (
            '<div class="unit-abi-item">' +
              '<div class="unit-abi-head">' +
                '<span class="unit-abi-tag">' + highlightText(a.name, tokens) + '</span> ' +
                renderEnemyDamageHtml(a, tokens) +
                (a.cd ? '<span class="unit-abi-cd">冷却 ' + esc(a.cd) + '</span>' : '') +
                (a.desc ? '<span class="unit-abi-desc">' + highlightText(a.desc, tokens) + '</span>' : '') +
              '</div>' +
              renderEnemyParamsHtml(a, tokens, true) +
            '</div>'
          )).join('') +
        '</div>'
      : '';
    return (
      '<button type="button" class="unit-row-btn" data-inspect-unit="' + esc(uk) + '">' +
        '<div class="unit-row-top">' +
          '<span class="unit-row-name-wrap">' +
            '<span class="unit-row-name">' + highlightText(u.name, tokens) + '</span>' +
            '<span class="tag-static">' + esc(u.role) + '</span>' +
            (u.ccImmune ? '<span class="faction-pill faction-pill--warn" title="免疫常规控制">免控</span>' : '') +
            modeBadges.join('') +
          '</span>' +
          '<span class="unit-stat-strip">' +
            '<span>生命 ' + formatNumber(u.hp) + '</span>' +
            '<span>攻击 ' + esc(formatUnitAttack(u)) + '</span>' +
            (u.armor ? '<span>护甲 ' + u.armor + '</span>' : '') +
            '<span>移速 ' + u.ms + '</span>' +
          '</span>' +
        '</div>' +
        abiPreview +
      '</button>'
    );
  }

  function renderStageMechanicsBriefingHtml() {
    const sm = STAGE_MECHANICS || {};
    const st = sm.stars || {};
    const gd = sm.gold || {};
    const pot = sm.potions || {};
    const cc = sm.crateChicken || {};
    const el = sm.elites || {};
    const ro = sm.roshan || {};
    const al = sm.airlock || {};

    const perAct = el.perAct || [0, 1, 2];
    const perActAsc = el.perActPerAsc || [0.4, 0.5, 0.6];
    // 难度 5（木偶王）的官方说明直接取自难度表：说明里的“出现频率为双倍”在配置表中没有对应参数，配置只给出按难度线性递增的期望数量。
    const puppetDesc = ((MECHANICS.ascensions || []).find((a) => a.level === 4) || {}).desc || '';
    const starTh = st.thresholds || [30, 60, 90];
    const cogsPerStar = st.cogsPerStar || 1;

    return (
      '<section class="stage-mech-section" id="stage-mechanics-briefing" aria-labelledby="stage-mech-h">' +
        '<div class="section-head">' +
          '<h2 id="stage-mech-h">关卡通用机制</h2>' +
        '</div>' +
        '<div class="stage-mech-grid">' +
          '<article class="stage-mech-card">' +
            '<div class="stage-mech-head">' +
              renderIconAsset(pot.icon || gd.icon, 'stage-mech-icon', '', 34, 34) +
              '<div class="stage-mech-title-wrap"><h3>药水箱</h3><span class="faction-pill faction-pill--frog">开局显色</span></div>' +
            '</div>' +
            '<div class="stage-mech-pills">' +
              '<span class="tag-static">木箱 ' + (pot.crateHp || 30) + ' 血</span>' +
              '<span class="tag-static">生命/魔法权重 ' + (pot.hpWeight || 2) + ' : ' + (pot.mpWeight || 3) + '</span>' +
              '<span class="tag-static">拾取即生效</span>' +
            '</div>' +
            '<ul class="stage-mech-list">' +
              '<li>药水箱在关卡开始时即显示内部药水颜色；击碎后拾取药水立即生效。</li>' +
              '<li>治疗药水恢复 <strong>' + esc(pot.hpPotion || '100 + 5% 生命') + '</strong>，魔法药水恢复 <strong>' + esc(pot.mpPotion || '50 + 5% 魔法') + '</strong>。</li>' +
            '</ul>' +
          '</article>' +

          '<article class="stage-mech-card">' +
            '<div class="stage-mech-head">' +
              renderIconAsset(cc.icon, 'stage-mech-icon', '', 34, 34) +
              '<div class="stage-mech-title-wrap"><h3>咯咯鸡（木箱鸡）</h3><span class="faction-pill faction-pill--gold">普通关 ' + formatNumber(cc.goldMin || 500) + ' ~ ' + formatNumber(cc.goldMax || 3750) + ' 金</span></div>' +
            '</div>' +
            '<div class="stage-mech-pills">' +
              '<span class="tag-static">移速 ' + (cc.chickenSpeed || 500) + '</span>' +
              '<span class="faction-pill faction-pill--warn">限时 ' + (cc.duration || 20) + ' 秒</span>' +
            '</div>' +
            '<ul class="stage-mech-list">' +
              '<li>击碎木箱有几率出现逃跑的<strong>咯咯鸡</strong>，移速 <strong>' + (cc.chickenSpeed || 500) + '</strong>，持续 <strong>' + (cc.duration || 20) + ' 秒</strong>。</li>' +
              '<li>普通关击杀赏金由 1-1 的 <strong>' + formatNumber(cc.goldMin || 500) + ' 金</strong>递增至 3-3 的 <strong>' + formatNumber(cc.goldMax || 3750) + ' 金</strong>' + (cc.round14Gold ? '（第 14 关配置为 ' + formatNumber(cc.round14Gold) + ' 金）' : '') + '。</li>' +
            '</ul>' +
          '</article>' +

          '<article class="stage-mech-card">' +
            '<div class="stage-mech-head">' +
              renderIconAsset(st.icon, 'stage-mech-icon', '', 34, 34) +
              '<div class="stage-mech-title-wrap"><h3>三星评分与齿轮</h3><span class="faction-pill faction-pill--gold">每星 +' + cogsPerStar + ' 齿轮</span></div>' +
            '</div>' +
            '<div class="stage-mech-pills">' +
              '<span class="tag-static">1 星 ' + starTh[0] + '%</span>' +
              '<span class="tag-static">2 星 ' + starTh[1] + '%</span>' +
              '<span class="faction-pill faction-pill--gold">3 星 ' + starTh[2] + '%</span>' +
              '<span class="tag-static">零死亡 +' + (st.noDeathsBonusPct || 10) + '%</span>' +
            '</div>' +
            '<ul class="stage-mech-list">' +
              '<li>评分达 <strong>' + starTh.join('% / ') + '%</strong> 分别获 1 / 2 / 3 星，每颗星奖励 <strong>' + cogsPerStar + ' 齿轮</strong>（用于解锁英雄或提升升级点数上限）。</li>' +
              '<li>全队零死亡额外 <strong>+' + (st.noDeathsBonusPct || 10) + '%</strong>；达成 <strong>' + (st.xpKillTargetPct || 80) + '% 击杀目标</strong>可拿满经验池，超额击杀按 <strong>' + (st.postPoolGoldPct || 50) + '% 金钱 / ' + (st.postPoolXpPct || 30) + '% 经验</strong>折算。</li>' +
            '</ul>' +
          '</article>' +

          '<article class="stage-mech-card">' +
            '<div class="stage-mech-head">' +
              renderIconAsset(gd.icon, 'stage-mech-icon', '', 34, 34) +
              '<div class="stage-mech-title-wrap"><h3>金钱与经验池（每位玩家）</h3><span class="faction-pill faction-pill--gold">滚存保底 ' + (gd.rollOverMinPct || 75) + '%</span></div>' +
            '</div>' +
            '<div class="stage-mech-pills">' +
              '<span class="tag-static">关底 ' + (gd.endOfRoundPct || 50) + '%</span>' +
              '<span class="tag-static">击杀 ' + (gd.killsPct || 25) + '%</span>' +
              '<span class="tag-static">星级 ' + (gd.starsPct || 25) + '%</span>' +
              '<span class="tag-static">经验 100% 击杀</span>' +
            '</div>' +
            '<ul class="stage-mech-list">' +
              '<li>各关金钱池与经验池均按<strong>每位玩家</strong>计算；金钱池按 <strong>' + (gd.endOfRoundPct || 50) + '% 关底 + ' + (gd.killsPct || 25) + '% 击杀 + ' + (gd.starsPct || 25) + '% 星级</strong>分配。</li>' +
              '<li>未获取的金钱与经验滚入下一关，每升 1 级难度保留比例 <strong>-' + (gd.rollOverReductionPerAsc || 5) + '%</strong>（保底 <strong>' + (gd.rollOverMinPct || 75) + '%</strong>）。</li>' +
              '<li>可选目标 VIP 选「拿走金钱」：基础 <strong>' + (gd.vipBase || 250) + ' 金</strong>，每次完成 <strong>+' + (gd.vipStep || 250) + ' 金</strong>。</li>' +
            '</ul>' +
          '</article>' +

          '<article class="stage-mech-card">' +
            '<div class="stage-mech-head">' +
              renderIconAsset(el.icon, 'stage-mech-icon', '', 34, 34) +
              '<div class="stage-mech-title-wrap"><h3>邪异精英刷新</h3><button type="button" class="jump-chip" data-jump-elites="1">查看 ' + (MECHANICS.elites || []).length + ' 种词缀</button></div>' +
            '</div>' +
            '<div class="stage-mech-pills">' +
              '<span class="tag-static">每幕期望：' + perAct.join(' / ') + '</span>' +
              '<span class="faction-pill faction-pill--cosmic">每难度 +' + perActAsc.join(' / ') + '</span>' +
              '<span class="tag-static">奖励权重 ×' + (el.rewardWeightMult || 10) + '</span>' +
            '</div>' +
            '<ul class="stage-mech-list">' +
              '<li>第 1 / 2 / 3 幕基础期望 <strong>' + perAct.join(' / ') + '</strong>，每级难度增量 <strong>+' + perActAsc.join(' / ') + '</strong>。' +
                (puppetDesc ? '官方对' + esc(difficultyLabel(4)) + '的说明是「' + esc(puppetDesc) + '」。' : '') + '</li>' +
              '<li>属性加成：体型 <strong>+' + (el.modelScalePct || 20) + '%</strong>，生命 <strong>+' + (el.bonusHealth || 500) + ' + ' + (el.bonusHealthPerRound || 400) + '×关数</strong>，+' + (el.bonusLevels || 4) + ' 级（杂兵 +' + (el.trashBonusLevels || 10) + ' 级并享各关保底生命），附随机邪异词缀。</li>' +
              '<li>强化掉落配置 <strong>' + (el.affixDropCount || 1) + '</strong> 枚；精英宝箱权重为 <strong>55% 纯金钱 / 15% 属性书 / 15% 金钱+强化 / 15% 金钱+生命</strong>。</li>' +
            '</ul>' +
          '</article>' +

          '<article class="stage-mech-card stage-mech-card--roshan">' +
            '<div class="stage-mech-head">' +
              renderIconAsset(ro.icon, 'stage-mech-icon', '', 34, 34) +
              '<div class="stage-mech-title-wrap"><h3>' + esc(ro.name || '永恒之神肉·山') + '与撤离</h3><span class="faction-pill faction-pill--warn">前往后台</span></div>' +
            '</div>' +
            '<div class="stage-mech-pills">' +
              '<span class="tag-static">初始移速 ' + (ro.baseMs || 285) + (ro.ascensionZeroBaseMs ? '（小丑难度 ' + ro.ascensionZeroBaseMs + '）' : '') + '</span>' +
              '<span class="tag-static">每秒 +' + (ro.msGrowthPerSec || 2) + '</span>' +
              '<span class="tag-static">' + (ro.lateDelay || 15) + '/' + (ro.finalDelay || 30) + '秒倍率 ×' + (ro.lateMult || 2) + '/×' + (ro.finalMult || 4) + '，' + (ro.flyingDelay || 60) + '秒飞行 ×' + (ro.flyingMult || 8) + '</span>' +
            '</div>' +
            '<ul class="stage-mech-list">' +
              '<li>倒计时结束触发<strong>「前往后台」</strong>，永恒之神肉·山（肉山）进场追击滞留玩家并刷出后台追击波。</li>' +
              (ro.roarDamageType && ro.grabDamageType ? '<li>咆哮造成 <strong>' + esc(ro.roarDamage) + ' ' + esc(ro.roarDamageType) + '</strong>并眩晕 ' + esc(ro.roarStun) + ' 秒；抓投造成 <strong>' + formatNumber(ro.grabDamage) + ' ' + esc(ro.grabDamageType) + '</strong>。</li>' : '') +
              '<li>基础每秒移速增长 <strong>+' + (ro.msGrowthPerSec || 2) + '</strong>；停留 <strong>15 / 30 秒</strong>后移速增长倍率依次提升至 <strong>×2 / ×4</strong>，<strong>60 秒</strong>起转为飞行追击并提升至 <strong>×8</strong>。</li>' +
              '<li>新关卡开启后滞留旧后台超 <strong>' + (ro.zapGraceSec || 12) + ' 秒</strong>每 ' + (ro.zapIntervalSec || 1.5) + ' 秒受 <strong>' + (ro.zapMaxHpPct || 20) + '% 最大生命</strong>电击；初始 <strong>' + (ro.startingLives || 2) + ' 条命</strong>（' + (ro.respawnSec || 6) + ' 秒复活，' + (ro.respawnInvulnSec || 4) + ' 秒无敌），无命阵亡每次扣本关 <strong>' + (ro.noLifePenaltyPct || 30) + '% 最大生命</strong>（上限 ' + (ro.noLifePenaltyCapPct || 90) + '%）。同屏上限 ' + (al.maxEnemiesAlive || 100) + ' 敌。</li>' +
            '</ul>' +
          '</article>' +
        '</div>' +
      '</section>'
    );
  }

  function renderEncounterNavBar(activeId) {
    const tabs = [
      { id: 'stages', label: '普通关卡', attr: 'data-stage-mode="list"' },
      { id: 'route', label: '1–15 关流程速览', attr: 'data-stage-mode="route"' },
      { id: 'bosses', label: '首领关卡', attr: 'data-nav="bosses"' },
      { id: 'bonus', label: '奖励关卡', attr: 'data-nav="bonus"' },
      { id: 'intermission', label: '关底事件', attr: 'data-nav="intermission"' },
    ];
    return (
      '<nav class="enc-cross-nav" aria-label="关卡与事件视图切换">' +
        '<div class="seg-group" role="group">' +
          tabs.map((t) => (
            '<button type="button" class="seg-btn" ' + t.attr + ' aria-pressed="' + (activeId === t.id ? 'true' : 'false') + '">' + t.label + '</button>'
          )).join('') +
        '</div>' +
      '</nav>'
    );
  }

  function renderStageDifficultyBar() {
    const asc = Math.max(0, Math.min(ENDLESS_ASCENSION, state.stageAsc || 0));
    const ascList = MECHANICS.ascensions || [];
    const curAsc = ascList.find((a) => a.level === asc) || ascList[0] || { level: asc, name: difficultyLabel(asc), desc: '' };
    const cfg = (STAGE_MECHANICS && STAGE_MECHANICS.ascensionConfig) || {};
    const el = (STAGE_MECHANICS && STAGE_MECHANICS.elites) || {};
    const gd = (STAGE_MECHANICS && STAGE_MECHANICS.gold) || {};
    const as = (INTERMISSION && INTERMISSION.rewardRules && INTERMISSION.rewardRules.affixShop) || {};
    const perAct = el.perAct || [0, 1, 2];
    const perActAsc = el.perActPerAsc || [0.4, 0.5, 0.6];
    const expElites = perAct.map((base, idx) => {
      const val = base + asc * (perActAsc[idx] || 0);
      return Number(val.toFixed(1));
    });
    const rollKeep = Math.max(gd.rollOverMinPct || 75, 100 - asc * (gd.rollOverReductionPerAsc || 5));
    const lifeCost = Math.min(as.lifeMaxPrice || 1000, (as.lifePrice || 500) + asc * (as.lifeIncreasePerAsc || 100));
    const cogsBonusPct = asc * (cfg.cogsBonusPctPerAsc != null ? cfg.cogsBonusPctPerAsc : 25);
    const unlockedCount = STAGES.filter((s) => !s.archived && (s.requiredAscension || 0) <= asc).length;
    const totalActiveStages = STAGES.filter((s) => !s.archived).length;
    const ascIconHtml = UI_ICONS.ascensionIcon && ASSETS[UI_ICONS.ascensionIcon]
      ? '<img class="dc-inline-badge" src="' + ASSETS[UI_ICONS.ascensionIcon] + '" width="18" height="18" alt="" aria-hidden="true" decoding="async">'
      : '';
    const milestones = [];
    if (asc >= 1) milestones.push('蛋叔任务开放');
    if (asc >= 2) milestones.push('邪异强化附带代价');
    const encore = BOSSES.find(b => b.skillPhase?.number === 2);
    if (encore && asc >= encore.minAscension) milestones.push('终章首领触发安可二阶段');
    if (asc >= 5) milestones.push('疯魔无尽层数叠加');

    return (
      '<section class="stage-asc-panel" aria-label="挑战难度客观配置联动">' +
        renderAscensionShieldHtml(asc) +
        '<div class="stage-asc-body">' +
          '<div class="stage-asc-bar">' +
            '<span class="stage-asc-label">' + ascIconHtml + '<span>挑战难度配置</span></span>' +
            '<div class="seg-group" role="group" aria-label="选择挑战难度">' +
              [0, 1, 2, 3, 4, 5].map((lv) => (
                '<button type="button" class="seg-btn" data-stage-asc="' + lv + '" aria-pressed="' + (asc === lv ? 'true' : 'false') + '">' +
                  esc(difficultyLabel(lv)) +
                '</button>'
              )).join('') +
            '</div>' +
          '</div>' +
          '<div class="stage-asc-summary">' +
            '<div class="stage-asc-metrics">' +
              '<span class="tag-static">当前规则：' + esc(curAsc.desc || '标准规则') + '</span>' +
              '<span class="tag-static">齿轮倍率 +' + cogsBonusPct + '%</span>' +
              '<span class="tag-static">每幕精英期望 ' + expElites.join(' / ') + '</span>' +
              '<span class="tag-static">奖励结转比例 ' + rollKeep + '%</span>' +
              '<span class="tag-static">额外生命 ' + formatNumber(lifeCost) + ' 金</span>' +
              '<span class="tag-static">轮换遭遇已解锁 ' + unlockedCount + ' / ' + totalActiveStages + '</span>' +
              (cfg.bonusHealthPerLevel != null ? '<span class="tag-static">客户端每级增益配置：生命 +' + cfg.bonusHealthPerLevel + '% / 攻击 +' + (cfg.bonusDamagePerLevel || 0) + '%</span>' : '') +
            '</div>' +
            (milestones.length
              ? '<div class="stage-asc-milestones">' + milestones.map((m) => '<span class="faction-pill faction-pill--gold">' + esc(m) + '</span>').join('') + '</div>'
              : '') +
          '</div>' +
        '</div>' +
      '</section>'
    );
  }

  function renderStagesRouteGridHtml(tokens) {
    const asc = Math.max(0, Math.min(ENDLESS_ASCENSION, state.stageAsc || 0));
    const schedule = (INTERMISSION && INTERMISSION.roundSchedule) || [];
    const rerollGroups = (INTERMISSION && INTERMISSION.rewardRules && INTERMISSION.rewardRules.affixShop && INTERMISSION.rewardRules.affixShop.rerollBaseCosts) || [];
    const getRerollCost = (roundNum) => {
      const hit = rerollGroups.find((g) => Array.isArray(g.rounds) && g.rounds.includes(roundNum));
      return hit ? hit.cost : null;
    };

    const stageByName = new Map(STAGES.map((s) => [s.name, s]));
    const bossByName = new Map(BOSSES.map((b) => [b.name, b]));
    const bonusByName = new Map(BONUS_ROUNDS.map((b) => [b.name, b]));

    const actDefs = [
      { act: 1, title: '第 1 幕（第 1～5 关）', sub: '起步发育 · 第 1 幕终章 · 杂耍表演 1' },
      { act: 2, title: '第 2 幕（第 6～10 关）', sub: '中期成型 · 第 2 幕终章 · 杂耍表演 2' },
      { act: 3, title: '第 3 幕与终场（第 11～16 关）', sub: '终局冲刺 · 坚守 · 盛大终场 / 安可 / 法师之巅' },
    ];

    return (
      '<section class="route-acts-grid" aria-label="1 至 15 关三幕流程速览">' +
        actDefs.map((ad) => {
          const rows = schedule.filter((r) => r.act === ad.act);
          return (
            '<div class="route-act-col">' +
              '<header class="route-act-head">' +
                '<h2>' + esc(ad.title) + '</h2>' +
                '<span class="section-meta">' + esc(ad.sub) + '</span>' +
              '</header>' +
              '<div class="route-round-list">' +
                rows.map((r) => {
                  const targetView = r.kind === 'boss' || r.kind === 'finale' ? 'bosses' : (r.kind === 'bonus' ? 'bonus' : 'stages');
                  const rerollCost = getRerollCost(r.round);
                  const encList = (r.encounters || []).filter((e) => {
                    if (!tokens.length) return true;
                    const hay = (r.name + ' ' + e.name + ' ' + (r.scheduledNpcs || []).join(' ')).toLowerCase();
                    return tokens.every((t) => hay.includes(t));
                  });
                  const rewardTxt = r.kind === 'bonus'
                    ? '头名 +' + r.firstPlaceGold + ' 金'
                    : (r.kind === 'finale'
                      ? '基础 16 齿轮'
                      : formatNumber(r.goldPool) + ' 金 / ' + formatNumber(r.xpPool) + ' 经验');
                  const backstageTags = [];
                  backstageTags.push(r.shrine ? '圣坛' : '无圣坛');
                  if (r.shopMaxCost) backstageTags.push('价限 ' + formatNumber(r.shopMaxCost));
                  if (rerollCost != null) backstageTags.push('刷新 ' + rerollCost + ' 金');
                  if (r.scrollVendor) backstageTags.push('附魔卷轴');
                  if (r.optionalObjective) backstageTags.push('战斗 VIP');
                  if (r.maxAffixLevel < 4) backstageTags.push('强化上限普通');

                  return (
                    '<article class="route-round-card route-round-card--' + esc(r.kind || 'combat') + '">' +
                      '<div class="route-round-head">' +
                        '<div class="route-round-title">' +
                          '<span class="faction-pill faction-pill--gold">第 ' + r.round + ' 关</span>' +
                          '<strong>' + esc(r.name) + '</strong>' +
                        '</div>' +
                        '<span class="route-round-reward">' + esc(rewardTxt) + '</span>' +
                      '</div>' +
                      '<div class="route-enc-list">' +
                        encList.map((e) => {
                          const sObj = stageByName.get(e.name);
                          const bObj = bossByName.get(e.name);
                          const bnObj = bonusByName.get(e.name);
                          const reqAsc = (sObj && sObj.requiredAscension) || (bObj && bObj.minAscension) || 0;
                          const locked = reqAsc > asc;
                          const units = sObj ? (sObj.featuredUnits || []).slice(0, 3) : (bObj && bObj.unitKey ? [bObj.unitKey] : []);
                          return (
                            '<div class="route-enc-item' + (locked ? ' is-locked-asc' : '') + '">' +
                              '<div class="route-enc-top">' +
                                '<button type="button" class="jump-chip" data-jump-encounter="' + targetView + ':' + esc(e.name) + '">' + highlightText(e.name, tokens) + '</button>' +
                                (sObj ? '<span class="' + factionPillClass(sObj.faction) + '">' + esc(sObj.faction) + '</span>' : '') +
                                (bObj && bObj.bossName ? '<span class="section-meta">' + esc(bObj.bossName) + '</span>' : '') +
                                (bnObj && bnObj.duration ? '<span class="section-meta">' + bnObj.duration + ' 秒</span>' : '') +
                                (reqAsc > 0 ? '<span class="faction-pill faction-pill--warn">' + esc(difficultyLabel(reqAsc)) + '起</span>' : '') +
                              '</div>' +
                              (units.length
                                ? '<div class="route-unit-chips">' +
                                    units.map((uk) => {
                                      const u = ENEMY_UNITS[uk];
                                      return u ? '<button type="button" class="route-unit-chip" data-inspect-unit="' + esc(uk) + '">' + esc(u.name) + '</button>' : '';
                                    }).join('') +
                                  '</div>'
                                : '') +
                            '</div>'
                          );
                        }).join('') +
                      '</div>' +
                      '<div class="route-backstage-bar">' +
                        backstageTags.map((tg) => '<span class="tag-static">' + esc(tg) + '</span>').join('') +
                        ((r.scheduledNpcs || []).length
                          ? '<span class="route-npc-hint">NPC：' + esc(r.scheduledNpcs.join('、')) + '</span>'
                          : '') +
                      '</div>' +
                    '</article>'
                  );
                }).join('') +
              '</div>' +
            '</div>'
          );
        }).join('') +
      '</section>'
    );
  }

  function renderStagesView() {
    const tokens = parseQueryTokens(state.q);
    const activeTotal = STAGES.filter((s) => !s.archived).length;
    const archivedTotal = STAGES.filter((s) => s.archived).length;

    const list = STAGES.filter((s) => {
      if (!state.stageArchived && s.archived) return false;
      if (state.stageAct !== 'all' && String(s.act) !== state.stageAct) return false;
      if (state.stageFaction !== 'all' && s.faction !== state.stageFaction) return false;
      if (tokens.length && !tokens.every((t) => s._hay.includes(t))) return false;
      return true;
    });

    // Group by roundName preserving order
    const groups = [];
    const groupMap = new Map();
    list.forEach((s) => {
      const gk = (s.archived ? 'arch_' : '') + s.round + '_' + s.roundName;
      if (!groupMap.has(gk)) {
        const g = { key: gk, round: s.round, roundName: s.roundName, act: s.act, archived: s.archived, goldPool: s.goldPool, xpPool: s.xpPool, eliteHealthFloor: s.eliteHealthFloor, crateChickenGold: s.crateChickenGold, items: [] };
        groupMap.set(gk, g);
        groups.push(g);
      }
      groupMap.get(gk).items.push(s);
    });

    const acts = [
      { id: 'all', label: '全部幕次' },
      { id: '1', label: '第 1 幕' },
      { id: '2', label: '第 2 幕' },
      { id: '3', label: '第 3 幕' },
    ];
    const factions = ['all', '小丑', '青蛙', '宇宙', '坚守'];

    const bodyHtml = !groups.length
      ? '<div class="empty-state">' +
          '<h2 class="empty-state-title">没有匹配的普通关卡</h2>' +
          '<p class="empty-state-desc">尝试切换幕次、阵营筛选或清空搜索关键词。</p>' +
          '<button type="button" class="btn btn--quiet" data-reset-stages="1">重置筛选</button>' +
        '</div>'
      : '<div class="enc-stack">' +
          groups.map((g) => (
            '<section class="round-band" aria-label="' + esc(g.roundName) + '">' +
              '<div class="round-band-head">' +
                '<div class="round-band-title">' +
                  '<h2>' + esc(g.roundName) + '</h2>' +
                  '<span class="tag-static">第 ' + g.act + ' 幕</span>' +
                  (g.archived ? '<span class="faction-pill faction-pill--warn">未入当前轮换</span>' : '') +
                '</div>' +
                '<div class="round-band-metrics">' +
                  (g.goldPool ? '<span class="dt-gold">' + renderGoldSvg() + '每位玩家 ' + formatNumber(g.goldPool) + ' 金</span>' : '') +
                  (g.xpPool ? '<span>每位玩家 ' + formatNumber(g.xpPool) + ' 经验</span>' : '') +
                  (g.eliteHealthFloor ? '<span>邪异精英保底生命 ' + formatNumber(g.eliteHealthFloor) + '</span>' : '') +
                  (g.crateChickenGold ? '<span>咯咯鸡 ' + formatNumber(g.crateChickenGold) + ' 金</span>' : '') +
                '</div>' +
              '</div>' +
              '<div class="stage-grid">' +
                g.items.map((s) => {
                  const waveSummary = [];
                  if (s.modes && s.modes.arena && s.modes.arena.waves) waveSummary.push('竞技场 ' + s.modes.arena.waves + ' 波');
                  if (s.modes && s.modes.linear && s.modes.linear.waves) waveSummary.push('线性图 ' + s.modes.linear.waves + ' 波');
                  let holdoutHtml = '';
                  if (s.holdout) {
                    holdoutHtml =
                      '<div class="metric-kv-grid">' +
                        '<div class="metric-kv-cell"><span class="metric-kv-label">同屏杂兵目标</span><span class="metric-kv-val">' + s.holdout.aliveTarget + ' 只</span></div>' +
                        '<div class="metric-kv-cell"><span class="metric-kv-label">重型波次时刻</span><span class="metric-kv-val">' + s.holdout.heavySpawnTimes.map((t) => t + ' 秒').join(' / ') + '</span></div>' +
                        '<div class="metric-kv-cell"><span class="metric-kv-label">关底后台涌入</span><span class="metric-kv-val">' + s.holdout.airlockFloodTrash + ' 杂兵 + ' + s.holdout.airlockFloodGroups + ' 队长</span></div>' +
                      '</div>';
                  }
                  const mapStripHtml = (s.maps || []).length
                    ? '<div>' +
                        '<div class="enc-subhead"><strong>可能刷新的场地地图（' + s.maps.length + ' 张）</strong><span>官方俯视图（点击放大）</span></div>' +
                        '<div class="map-strip">' +
                          s.maps.map((m) => renderMapThumbHtml(m.key, m.mode === 'linear' ? '线性图' : '竞技场')).join('') +
                        '</div>' +
                      '</div>'
                    : '';
                  const unitsHtml = (s.featuredUnits || []).length
                    ? '<div>' +
                        '<div class="enc-subhead"><strong>出怪阵容与机制（' + s.featuredUnits.length + ' 种）</strong><span>' + esc(waveSummary.join(' / ') || '点击怪物看完整属性与技能') + '</span></div>' +
                        '<div class="unit-list">' +
                          s.featuredUnits.map((uk) => renderStageUnitRowHtml(uk, s.modes, tokens)).join('') +
                        '</div>' +
                      '</div>'
                    : '';
                  const isLockedByAsc = (s.requiredAscension || 0) > (state.stageAsc || 0);
                  return (
                    '<article class="stage-card' + (s.archived ? ' is-archived' : '') + (isLockedByAsc ? ' is-locked-asc' : '') + '">' +
                      '<div class="enc-card-head">' +
                        '<div class="enc-card-title-group">' +
                          '<div class="enc-card-title-row">' +
                            '<h3>' + highlightText(s.name, tokens) + '</h3>' +
                            '<span class="' + factionPillClass(s.faction) + '">' + esc(s.faction) + '</span>' +
                            (s.requiredAscension > 0 ? '<span class="faction-pill faction-pill--gold">' + esc(difficultyLabel(s.requiredAscension)) + '起解锁</span>' : '') +
                            (s.archived ? '<span class="faction-pill faction-pill--warn">非轮换存档</span>' : '') +
                          '</div>' +
                          '<div class="enc-meta-row">' +
                            '<span>' + esc(s.roundName) + '</span>' +
                            '<span>持续 ' + s.duration + ' 秒</span>' +
                            (waveSummary.length ? '<span>' + esc(waveSummary.join(' / ')) + '</span>' : '') +
                          '</div>' +
                        '</div>' +
                      '</div>' +
                      (s.mechanics ? '<div class="enc-callout">' + highlightText(s.mechanics, tokens) + '</div>' : '') +
                      holdoutHtml +
                      mapStripHtml +
                      unitsHtml +
                    '</article>'
                  );
                }).join('') +
              '</div>' +
            '</section>'
          )).join('') +
        '</div>';

    const tentCrestHtml = UI_ICONS.encounterPve && ASSETS[UI_ICONS.encounterPve]
      ? '<img class="dc-stage-tent-crest" src="' + ASSETS[UI_ICONS.encounterPve] + '" width="52" height="52" alt="" aria-hidden="true" decoding="async">'
      : '';

    dom.viewRoot.innerHTML =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="dc-title-with-crest">' +
            tentCrestHtml +
            '<div class="view-title-wrap">' +
              '<h1>' + (state.stageMode === 'route' ? '1–15 关流程速览' : '普通关卡') + '</h1>' +
              '<span class="view-subtitle">' + (state.stageMode === 'route'
                ? '按三幕横览全流程遭遇、终章首领、奖励关、后台圣坛、商店价限与偶遇 NPC 排期'
                : '9 个常规战斗关的 ' + activeTotal + ' 种轮换遭遇、怪物技能与官方地图') + '</span>' +
            '</div>' +
          '</div>' +
          '<div class="view-header-tools">' +
            '<button type="button" class="btn btn--quiet" data-scroll-stage-mech="1">关卡机制简报 ↓</button>' +
          '</div>' +
        '</div>' +
      '</section>' +
      renderEncounterNavBar(state.stageMode === 'route' ? 'route' : 'stages') +
      renderStageDifficultyBar() +
      (state.stageMode === 'route'
        ? renderStagesRouteGridHtml(tokens)
        : '<div class="filter-bar stage-filter-bar">' +
            '<div class="filter-group">' +
              '<span class="filter-label">幕次</span>' +
              '<div class="seg-group" role="group" aria-label="按幕次筛选">' +
                acts.map((a) => '<button type="button" class="seg-btn" data-stage-act="' + a.id + '" aria-pressed="' + (state.stageAct === a.id ? 'true' : 'false') + '">' + a.label + '</button>').join('') +
              '</div>' +
            '</div>' +
            '<div class="filter-group">' +
              '<span class="filter-label">阵营</span>' +
              '<div class="seg-group" role="group" aria-label="按阵营筛选">' +
                factions.map((f) => '<button type="button" class="seg-btn" data-stage-faction="' + esc(f) + '" aria-pressed="' + (state.stageFaction === f ? 'true' : 'false') + '">' + (f === 'all' ? '全部阵营' : esc(f)) + '</button>').join('') +
              '</div>' +
            '</div>' +
            '<div class="filter-group">' +
              '<button type="button" class="btn btn--quiet" data-stage-archived="1" aria-pressed="' + (state.stageArchived ? 'true' : 'false') + '">' +
                (state.stageArchived ? '已显示存档关（+' + archivedTotal + '）' : '显示存档关（+' + archivedTotal + '）') +
              '</button>' +
              '<span class="result-count">当前 ' + list.length + ' 关</span>' +
            '</div>' +
          '</div>' +
          bodyHtml) +
      renderStageMechanicsBriefingHtml();
  }

  function enemyDamageLabel(ab) {
    const type = ab.damageType || '伤害类型未注明';
    if (ab.damageScope === '技能配置') return '配置：' + type;
    return ab.damageScope ? type + '（' + ab.damageScope + '）' : type;
  }

  function enemySkillSearch(ab) {
    return [ab.name, enemyDamageLabel(ab), ab.desc, ...(ab.params || []).map(p => p.label + ' ' + p.value)].join(' ').toLowerCase();
  }

  function renderEnemyDamageHtml(ab, tokens) {
    const tip = ab.damageScope === '技能配置' ? ' title="技能定义标有伤害类型，未列出直接伤害数值"' : '';
    return '<span class="enemy-damage" data-damage-type="' + esc(ab.damageType || '') + '"' + tip + '>' +
      highlightText(enemyDamageLabel(ab), tokens) + '</span>';
  }

  function renderEnemyParamsHtml(ab, tokens, compact) {
    const params = ab.params || [];
    if (!params.length) return '';
    return (
      '<div class="boss-param-list' + (compact ? ' boss-param-list--compact' : '') + '">' +
        params.map((p) => (
          '<span class="boss-param-chip' + (p.scales ? ' is-scaled' : '') + '"' + (p.scales ? ' title="随挑战难度变化"' : '') + '>' +
            '<span>' + highlightText(p.label, tokens) + '</span>' +
            '<span class="boss-param-val">' + highlightText(p.value, tokens) + '</span>' +
          '</span>'
        )).join('') +
      '</div>'
    );
  }

  function renderBossSkillCardHtml(ab, tokens) {
    return (
      '<div class="boss-skill-card">' +
        '<div class="boss-skill-head">' +
          (ab.icon ? renderIconAsset(ab.icon, 'boss-skill-icon', '', 40, 40) : '') +
          '<div class="boss-skill-title-wrap">' +
            '<span class="boss-skill-identity"><span class="boss-skill-title">' + highlightText(ab.name, tokens) + '</span>' +
              renderEnemyDamageHtml(ab, tokens) + '</span>' +
            (ab.cd ? '<span class="dt-cd' + (ab.cdScales ? ' is-dc-changed' : '') + '">冷却 ' + esc(ab.cd) + '</span>' : '') +
          '</div>' +
        '</div>' +
        (ab.desc ? '<p class="boss-skill-desc">' + highlightText(ab.desc, tokens) + '</p>' : '') +
        renderEnemyParamsHtml(ab, tokens, false) +
      '</div>'
    );
  }

  function renderBossSkillsHtml(b, tokens) {
    const grid = list => '<div class="boss-skill-grid">' + list.map(a => renderBossSkillCardHtml(a, tokens)).join('') + '</div>';
    const toggleBtn = '<button type="button" class="btn btn--quiet btn--compact" data-toggle-boss-skills="card" aria-expanded="true">收起技能</button>';
    if (!b.skillPhase) {
      return '<div><div class="enc-subhead"><strong>首领技能详情（' + b._skills.length +
        ' 项）</strong><span>紫色数值随挑战难度变化</span>' + toggleBtn + '</div>' + grid(b._skills) + '</div>';
    }
    const { number, skills } = b.skillPhase;
    const changed = b._skills.filter(a => skills[a.key]);
    const shared = b._skills.filter(a => !skills[a.key]);
    const open = number === 1 || shared.some(a => tokens.some(t => enemySkillSearch(a).includes(t)));
    return '<section class="boss-phase-skills" data-boss-phase="' + number + '">' +
      '<div class="enc-subhead"><strong>' + (number === 1 ? '盛大终场 · 第一形态配置' : '安可 · 第二形态变化') +
      '</strong><span>紫色数值随挑战难度变化</span>' + toggleBtn + '</div>' + grid(changed) +
      '<details class="boss-shared-skills"' + (open ? ' open' : '') + '><summary>两形态共用的技能配置（' +
      shared.length + ' 项）</summary>' + grid(shared) + '</details></section>';
  }

  function renderBossesView() {
    const tokens = parseQueryTokens(state.q);
    const activeTotal = BOSSES.filter((b) => !b.archived).length;
    const archivedTotal = BOSSES.filter((b) => b.archived).length;

    const list = BOSSES.filter((b) => {
      if (!state.bossArchived && b.archived) return false;
      if (state.bossAct !== 'all' && String(b.act) !== state.bossAct) return false;
      if (tokens.length && !tokens.every((t) => b._hay.includes(t))) return false;
      return true;
    });

    const acts = [
      { id: 'all', label: '全部首领' },
      { id: '1', label: '第 1 幕终章（3）' },
      { id: '2', label: '第 2 幕终章（3）' },
      { id: '3', label: '终场、安可与隐藏首领' },
    ];

    const bodyHtml = !list.length
      ? '<div class="empty-state">' +
          '<h2 class="empty-state-title">没有匹配的首领关卡</h2>' +
          '<p class="empty-state-desc">尝试切换阶段筛选或清空搜索关键词。</p>' +
          '<button type="button" class="btn btn--quiet" data-reset-bosses="1">重置筛选</button>' +
        '</div>'
      : '<div class="boss-grid">' +
          list.map((b) => {
            const u = ENEMY_UNITS[b.unitKey] || {};
            const isSquarePortrait = b.key === 'combat_15_cogliacci';
            const minionsHtml = (b.minions || []).length
              ? '<div>' +
                  '<div class="enc-subhead"><strong>伴随小怪与召唤单位</strong><span>点击查看详情</span></div>' +
                  '<div class="ledger-chips">' +
                    b.minions.map((m) => {
                      const mu = ENEMY_UNITS[m.unit];
                      if (!mu) return '';
                      const cntTxt = m.count > 0 ? ' ×' + m.count : (m.note ? '（' + m.note + '）' : '');
                      return '<button type="button" class="jump-chip" data-inspect-unit="' + esc(m.unit) + '">' + esc(mu.name + cntTxt) + '</button>';
                    }).join('') +
                  '</div>' +
                '</div>'
              : '';
            const morphGroups = new Map();
            (b.morphForms || []).forEach((name) => {
              const type = (b.morphDamageTypes || {})[name] || '伤害类型未注明';
              if (!morphGroups.has(type)) morphGroups.set(type, []);
              morphGroups.get(type).push(name);
            });
            const morphHtml = morphGroups.size
              ? '<div class="morph-forms-wrap">' +
                  '<div class="enc-subhead"><strong>可变形复制的英雄技能（' + b.morphForms.length + ' 种）</strong><span>按首领变形技能的伤害类型分组</span></div>' +
                  Array.from(morphGroups, ([type, names]) =>
                    '<div class="morph-type-row">' + renderEnemyDamageHtml({ damageType: type }, tokens) +
                      '<div class="morph-forms-chips">' + names.map((name) =>
                        '<span class="tag-static">' + highlightText(name, tokens) + '</span>').join('') + '</div></div>'
                  ).join('') +
                '</div>'
              : '';
            return (
              '<article class="boss-card' + (b.archived ? ' is-archived' : '') + '" id="boss-card-' + esc(b.key) + '">' +
                '<div class="boss-top">' +
                  '<div class="enc-card-title-group">' +
                    '<div class="boss-identity">' +
                      renderIconAsset(b.icon, 'boss-portrait' + (isSquarePortrait ? ' boss-portrait--square' : ''), '', isSquarePortrait ? 76 : 112, isSquarePortrait ? 76 : 64) +
                      '<div class="enc-card-title-group">' +
                        '<div class="enc-card-title-row">' +
                          '<span class="faction-pill faction-pill--gold">' + esc(b.roundName) + '</span>' +
                          '<h3>' + highlightText(b.name, tokens) + '</h3>' +
                          '<span class="section-meta">' + highlightText(b.bossName, tokens) + '</span>' +
                        '</div>' +
                        '<div class="enc-meta-row">' +
                          '<span class="' + factionPillClass(b.faction) + '">' + esc(b.faction) + '</span>' +
                          (b.bossCount > 1 ? '<span class="faction-pill faction-pill--warn">双首领同场 ×' + b.bossCount + '</span>' : '') +
                          (b.eliteBoss ? '<span class="faction-pill faction-pill--cosmic">' + b.eliteHealthPct + '% 血量精英化</span>' : '') +
                          (b.minAscension > 0 ? '<span class="faction-pill faction-pill--warn">' + esc(difficultyLabel(b.minAscension)) + '及以上触发</span>' : '') +
                          (b.entryRoute ? '<span class="faction-pill faction-pill--warn">' + esc(b.entryRoute.badge) + '</span>' : '') +
                          (b.continuesPrev ? '<span class="faction-pill faction-pill--gold">无缝衔接二阶段</span>' : '') +
                          ((b.cogs || b.tickets) > 0 ? '<span class="faction-pill faction-pill--gold">基础奖励 ' + (b.cogs || b.tickets) + ' 齿轮</span>' : '') +
                          (u.ccImmune ? '<span class="faction-pill faction-pill--warn">免疫常规控制</span>' : '') +
                          (b.archived ? '<span class="faction-pill faction-pill--warn">非轮换存档</span>' : '') +
                        '</div>' +
                      '</div>' +
                    '</div>' +
                    '<div class="boss-stats-bar">' +
                      '<div class="boss-stat-cell"><span class="boss-stat-label">基础生命</span><span class="boss-stat-val">' + formatNumber(u.hp || 0) + (b.bossCount > 1 ? ' ×' + b.bossCount : '') + '</span></div>' +
                      '<div class="boss-stat-cell"><span class="boss-stat-label">基础攻击</span><span class="boss-stat-val">' + esc(formatUnitAttack(u)) + '</span></div>' +
                      '<div class="boss-stat-cell"><span class="boss-stat-label">护甲 / 魔抗</span><span class="boss-stat-val">' + (u.armor || 0) + ' / ' + (u.magicResist || 0) + '%</span></div>' +
                      '<div class="boss-stat-cell"><span class="boss-stat-label">移动速度</span><span class="boss-stat-val">' + (u.ms ? u.ms : '位移机动') + '</span></div>' +
                      '<div class="boss-stat-cell"><span class="boss-stat-label">战斗限时</span><span class="boss-stat-val">' + (b.duration ? b.duration + ' 秒' : '无限时') + '</span></div>' +
                      (b.goldPool ? '<div class="boss-stat-cell"><span class="boss-stat-label">每位玩家金钱 / 经验池</span><span class="boss-stat-val">' + formatNumber(b.goldPool) + ' / ' + formatNumber(b.xpPool) + '</span></div>' : '') +
                    '</div>' +
                  '</div>' +
                  (b.mapKey ? renderMapThumbHtml(b.mapKey, '专属首领场（点击放大）') : '') +
                '</div>' +
                (b.entryRoute ? '<section class="boss-entry-route"><div class="enc-subhead"><strong>隐藏关进入条件</strong></div><ol>' +
                  b.entryRoute.steps.map(s => '<li><strong>' + esc(s.title) + '</strong><p>' + highlightText(s.text,tokens) + '</p></li>').join('') +
                  '</ol><p class="section-meta">' + esc(b.entryRoute.note) + '</p></section>' : '') +
                ((b.mechanics || []).length
                  ? '<div>' +
                      '<div class="enc-subhead"><strong>首领机制</strong></div>' +
                      '<ul class="boss-mech-list">' +
                        b.mechanics.map((m) => '<li>' + highlightText(m, tokens) + '</li>').join('') +
                      '</ul>' +
                    '</div>'
                  : '') +
                renderBossSkillsHtml(b, tokens) +
                morphHtml +
                minionsHtml +
              '</article>'
            );
          }).join('') +
        '</div>';

    const bossJumpBarHtml = list.length > 1
      ? '<nav class="boss-jump-bar" aria-label="首领页内导航">' +
          list.map((b) => (
            '<button type="button" class="boss-jump-btn" data-scroll-boss="' + esc(b.key) + '">' +
              esc(b.name) + ' · ' + esc(b.bossName) +
            '</button>'
          )).join('') +
        '</nav>'
      : '';

    dom.viewRoot.innerHTML =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            '<h1>首领关卡</h1>' +
            '<span class="view-subtitle">第 1、2 幕终章、盛大终场、安可与隐藏首领法师之巅（共 ' + activeTotal + ' 场）</span>' +
          '</div>' +
          '<div class="view-header-tools">' +
            '<button type="button" class="btn btn--quiet" data-jump-elites="1">查看邪异精英词缀</button>' +
          '</div>' +
        '</div>' +
        '<div class="filter-bar">' +
          '<div class="filter-group">' +
            '<span class="filter-label">阶段</span>' +
            '<div class="seg-group" role="group" aria-label="按阶段筛选">' +
              acts.map((a) => '<button type="button" class="seg-btn" data-boss-act="' + a.id + '" aria-pressed="' + (state.bossAct === a.id ? 'true' : 'false') + '">' + a.label + '</button>').join('') +
            '</div>' +
          '</div>' +
          '<div class="filter-group">' +
            '<button type="button" class="btn btn--quiet" data-boss-archived="1" aria-pressed="' + (state.bossArchived ? 'true' : 'false') + '">' +
              (state.bossArchived ? '已显示存档首领（+' + archivedTotal + '）' : '显示存档首领（+' + archivedTotal + '）') +
            '</button>' +
            (list.length ? '<button type="button" class="btn btn--quiet" data-toggle-boss-skills="all" aria-pressed="false">全部收起技能</button>' : '') +
            '<span class="result-count">当前 ' + list.length + ' 场</span>' +
          '</div>' +
        '</div>' +
      '</section>' +
      renderEncounterNavBar('bosses') +
      bossJumpBarHtml +
      bodyHtml;
  }

  function renderBonusView() {
    const tokens = parseQueryTokens(state.q);
    const activeTotal = BONUS_ROUNDS.filter((b) => !b.archived).length;
    const archivedTotal = BONUS_ROUNDS.filter((b) => b.archived).length;

    const list = BONUS_ROUNDS.filter((b) => {
      if (!state.bonusArchived && b.archived) return false;
      if (state.bonusAct !== 'all' && String(b.act) !== state.bonusAct) return false;
      if (tokens.length && !tokens.every((t) => b._hay.includes(t))) return false;
      return true;
    });

    const acts = [
      { id: 'all', label: '全部奖励关' },
      { id: '1', label: '杂耍表演 1（第 5 关）' },
      { id: '2', label: '杂耍表演 2（第 10 关）' },
    ];

    const bodyHtml = !list.length
      ? '<div class="empty-state">' +
          '<h2 class="empty-state-title">没有匹配的奖励关卡</h2>' +
          '<p class="empty-state-desc">尝试切换场次或清空搜索关键词。</p>' +
          '<button type="button" class="btn btn--quiet" data-reset-bonus="1">重置筛选</button>' +
        '</div>'
      : '<div class="bonus-grid">' +
          list.map((b) => (
            '<article class="bonus-card' + (b.archived ? ' is-archived' : '') + '">' +
              '<div class="enc-card-head">' +
                '<div class="npc-head">' +
                  renderIconAsset(b.icon, 'npc-icon', 'npc-icon', 48, 48) +
                  '<div class="enc-card-title-group">' +
                    '<div class="enc-card-title-row">' +
                      '<span class="faction-pill faction-pill--gold">' + esc(b.roundName) + '</span>' +
                      '<h3>' + highlightText(b.name, tokens) + '</h3>' +
                      (b.archived ? '<span class="faction-pill faction-pill--warn">非轮换存档</span>' : '') +
                    '</div>' +
                    '<div class="enc-meta-row">' +
                      '<span>时长 ' + b.duration + ' 秒</span>' +
                      (b.setupDuration ? '<span>准备 ' + b.setupDuration + ' 秒</span>' : '') +
                      (b.firstPlaceGold ? '<span class="dt-gold">' + renderGoldSvg() + '头名额外 +' + b.firstPlaceGold + ' 金</span>' : '') +
                    '</div>' +
                  '</div>' +
                '</div>' +
              '</div>' +
              (b.objective ? '<div class="enc-callout">目标：' + highlightText(b.objective, tokens) + '</div>' : '') +
              '<div class="bonus-body-split">' +
                (b.mapKey ? renderMapThumbHtml(b.mapKey, '专属赛道（点击放大）') : '') +
                '<div class="enc-card-title-group">' +
                  '<div class="metric-kv-grid">' +
                    (b.metrics || []).map((m) => (
                      '<div class="metric-kv-cell">' +
                        '<span class="metric-kv-label">' + esc(m.label) + '</span>' +
                        '<span class="metric-kv-val">' + esc(m.value) + '</span>' +
                      '</div>'
                    )).join('') +
                  '</div>' +
                  ((b.rules || []).length
                    ? '<ul class="boss-mech-list">' +
                        b.rules.map((r) => '<li>' + highlightText(r, tokens) + '</li>').join('') +
                      '</ul>'
                    : '') +
                '</div>' +
              '</div>' +
              ((b.skills || []).length
                ? '<div>' +
                    '<div class="enc-subhead"><strong>本关专属技能（' + b.skills.length + ' 项）</strong></div>' +
                    '<div class="boss-skill-grid">' +
                      b.skills.map((sk) => (
                        '<div class="boss-skill-card">' +
                          '<div class="boss-skill-head">' +
                            (sk.icon ? renderIconAsset(sk.icon, 'boss-skill-icon', '', 40, 40) : '') +
                            '<div class="boss-skill-title-wrap">' +
                              '<span class="boss-skill-title">' + highlightText(sk.name, tokens) + '</span>' +
                              (sk.cd ? '<span class="dt-cd">冷却 ' + esc(sk.cd) + '</span>' : '') +
                            '</div>' +
                          '</div>' +
                          '<p class="boss-skill-desc">' + highlightText(sk.desc, tokens) + '</p>' +
                        '</div>'
                      )).join('') +
                    '</div>' +
                  '</div>'
                : '') +
            '</article>'
          )).join('') +
        '</div>';

    dom.viewRoot.innerHTML =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            '<h1>奖励关卡</h1>' +
            '<span class="view-subtitle">杂耍表演 1 / 2 赛道地图、金币/属性书/生命产出与专属动作技能（轮换 ' + activeTotal + ' 关）</span>' +
          '</div>' +
        '</div>' +
        '<div class="filter-bar">' +
          '<div class="seg-group" role="group" aria-label="按杂耍表演场次筛选">' +
            acts.map((a) => '<button type="button" class="seg-btn" data-bonus-act="' + a.id + '" aria-pressed="' + (state.bonusAct === a.id ? 'true' : 'false') + '">' + a.label + '</button>').join('') +
          '</div>' +
          '<button type="button" class="btn btn--quiet" data-bonus-archived="1" aria-pressed="' + (state.bonusArchived ? 'true' : 'false') + '">' +
            (state.bonusArchived ? '已显示存档奖励关（+' + archivedTotal + '）' : '显示存档奖励关（+' + archivedTotal + '）') +
          '</button>' +
          '<span class="result-count">当前 ' + list.length + ' 关</span>' +
        '</div>' +
      '</section>' +
      renderEncounterNavBar('bonus') +
      bodyHtml;
  }

  function renderAirlockNpcCardHtml(n, tokens) {
    const catPillCls = n.category === 'fixed'
      ? 'faction-pill faction-pill--gold'
      : (n.category === 'group_pool' ? 'faction-pill faction-pill--cosmic' : 'faction-pill faction-pill--frog');
    return (
      '<article class="npc-card">' +
        '<div class="npc-head">' +
          renderIconAsset(n.icon, 'npc-icon', 'npc-icon', 48, 48) +
          '<div class="enc-card-title-group">' +
            '<div class="enc-card-title-row">' +
              '<h3>' + highlightText(n.name, tokens) + '</h3>' +
              '<span class="' + catPillCls + '">' + esc(n.categoryLabel) + '</span>' +
              (n.returnVisit ? '<span class="faction-pill faction-pill--gold">' + (n.returnDelay ? n.returnDelay + ' 关后回归' : '支持回归交任务') + '</span>' : '') +
              (n.minAscension > 0 ? '<span class="faction-pill faction-pill--warn">' + esc(difficultyLabel(n.minAscension)) + '起</span>' : '') +
            '</div>' +
            '<div class="enc-meta-row">' +
              (n.role ? '<span>' + highlightText(n.role, tokens) + '</span>' : '') +
              '<span>窗口：' + esc(n.roundsText) + '</span>' +
              (n.spawnChance < 100 ? '<span>几率 ' + n.spawnChance + '%</span>' : '') +
            '</div>' +
          '</div>' +
        '</div>' +
        '<div class="npc-options">' +
          (n.options || []).map((o) => (
            '<div class="npc-option-box">' +
              '<span class="npc-option-title">' + highlightText(o.title, tokens) + '</span>' +
              '<span class="npc-option-desc">' + highlightText(o.desc, tokens) + '</span>' +
            '</div>'
          )).join('') +
        '</div>' +
        (n.note ? '<p class="section-meta">' + highlightText(n.note, tokens) + '</p>' : '') +
      '</article>'
    );
  }

  function renderEggKeeperQuestCardHtml(n, tokens) {
    if (!n) return '';
    return (
      '<article class="egg-quest-card">' +
        '<div class="npc-head">' +
          renderIconAsset(n.icon, 'npc-icon', 'npc-icon', 48, 48) +
          '<div class="enc-card-title-group">' +
            '<div class="enc-card-title-row">' +
              '<h3>' + highlightText(n.name, tokens) + '</h3>' +
              '<span class="faction-pill faction-pill--warn">' + esc(difficultyLabel(n.minAscension)) + '起触发</span>' +
              '<span class="faction-pill faction-pill--gold">几率 ' + n.spawnChance + '%</span>' +
              '<span class="tag-static">窗口：' + esc(n.roundsText) + '</span>' +
            '</div>' +
            '<span class="section-meta">' + highlightText(n.note || n.role || '', tokens) + '</span>' +
          '</div>' +
        '</div>' +
        '<div class="egg-quest-steps">' +
          '<div class="egg-quest-step">' +
            '<span class="egg-quest-step-num">第 1 步 接取易碎的蛋</span>' +
            '<span class="npc-option-desc">占用 1 格物品栏，受到的所有治疗效果 <strong>-25%</strong>；携带者一旦阵亡，蛋会立刻破碎。</span>' +
          '</div>' +
          '<div class="egg-quest-step">' +
            '<span class="egg-quest-step-num">第 2 步 活过终章交蛋</span>' +
            '<span class="npc-option-desc">保命击败下一个终章首领后，蛋叔重返后台；直接交蛋可为<strong>全队每人</strong>发放高额赏金。</span>' +
          '</div>' +
          '<div class="egg-quest-step">' +
            '<span class="egg-quest-step-num">第 3 步 翻倍或零蛋（第 1 关接蛋专属）</span>' +
            '<span class="npc-option-desc">若在第 1 关后接蛋并带过第 1 幕终章，交蛋时可继续押注带过第 2 幕终章首领：成功则全队拿<strong>翻倍赏金并解锁成就</strong>，碎蛋则颗粒无收。</span>' +
          '</div>' +
        '</div>' +
      '</article>'
    );
  }

  function renderIntermissionView() {
    const tokens = parseQueryTokens(state.q);
    const rules = INTERMISSION.rewardRules || {};
    const schedule = INTERMISSION.roundSchedule || [];
    const optObj = INTERMISSION.optionalObjectives || {};
    const allAirlock = INTERMISSION.airlockNpcs || [];
    const allVips = INTERMISSION.vipNpcs || [];
    const alCfg = (STAGE_MECHANICS && STAGE_MECHANICS.airlock) || {};

    const fixedNpcs = allAirlock.filter((n) => n.category === 'fixed');
    const poolNpcs = allAirlock.filter((n) => n.category === 'group_pool');
    const guaranteedSchedNpcs = allAirlock.filter((n) => n.category === 'scheduled' && n.spawnChance >= 100);
    const eggKeeperNpc = allAirlock.find((n) => n.key && n.key.includes('egg_keeper'));

    const matchQ = (n) => !tokens.length || tokens.every((t) => n._hay.includes(t));
    const fixedFiltered = fixedNpcs.filter(matchQ);
    const poolFiltered = poolNpcs.filter(matchQ);
    const guaranteedFiltered = guaranteedSchedNpcs.filter(matchQ);
    const eggFiltered = eggKeeperNpc && matchQ(eggKeeperNpc) ? eggKeeperNpc : null;
    const vipsFiltered = allVips.filter(matchQ);

    // When user types a search query, search across all 4 steps automatically
    const effectiveTab = tokens.length ? 'all' : state.interTab;
    const showFlow = effectiveTab === 'all' || effectiveTab === 'flow';
    const showNpcs = effectiveTab === 'all' || effectiveTab === 'npcs';
    const showVips = effectiveTab === 'all' || effectiveTab === 'vips';
    const showSchedule = effectiveTab === 'all' || effectiveTab === 'schedule';

    const steps = [
      { id: 'vips', num: '战斗', title: '战斗中：可选目标与 VIP（7）', sub: '第 2、3 关 / 第 6、7、8 关 / 第 11、12、13 关各 1 次' },
      { id: 'flow', num: '后台', title: '撤到后台：结算与常驻设施', sub: '奖励拆分 / 圣坛 / 钢背兽与炸毛怪' },
      { id: 'npcs', num: '偶遇', title: '后台偶遇 NPC（7）', sub: '4 选 2 随机池 / 后期必出 / 蛋叔' },
      { id: 'schedule', num: '索引', title: '关卡行程表', sub: '按幕查圣坛、商店价限与排期' },
    ];

    let html = '';

    // ===== SCENE A: 撤到后台：结算与常驻设施 =====
    if (showFlow) {
      const gs = rules.combatGoldSplit || {};
      const xs = rules.combatXpSplit || {};
      const ro = rules.rollOver || {};
      const sh = rules.shrine || {};
      const absentRoundsTxt = (sh.absentRounds && sh.absentRounds.length)
        ? '第 ' + sh.absentRounds.join('、') + ' 关未配置圣坛'
        : '第 5、10、14、15 关未配置圣坛';
      const ec = rules.eliteChest || {};
      const as = rules.affixShop || {};
      const lto = rules.lto || {};
      const timers = (alCfg.buttonTimers || [0, 45, 90, 180]).filter((t) => t > 0);

      html +=
        '<section class="content-section" aria-labelledby="inter-flow-h">' +
          '<div class="section-head">' +
            '<h2 id="inter-flow-h">撤到后台：结算与常驻设施</h2>' +
            '<span class="section-meta">通关撤到后台后的奖励结算、宝箱圣坛与常驻 NPC</span>' +
          '</div>' +

          (fixedFiltered.length
            ? '<div class="inter-tier">' +
                '<div class="inter-tier-head">' +
                  '<h3>每局必遇常驻 NPC <span class="faction-pill faction-pill--gold">' + fixedFiltered.length + ' 位</span></h3>' +
                  '<span class="section-meta">常规关与杂耍表演后遇机关钢背兽；开局与两场终章首领后遇炸毛怪</span>' +
                '</div>' +
                '<div class="npc-grid--2col">' +
                  fixedFiltered.map((n) => renderAirlockNpcCardHtml(n, tokens)).join('') +
                '</div>' +
              '</div>'
            : '') +

          '<div class="inter-tier">' +
            '<div class="inter-tier-head">' +
              '<h3>关底结算、宝箱圣坛与商店定价</h3>' +
              '<span class="section-meta">后台准备限时阶梯：' + timers.join(' / ') + ' 秒（提前 ' + (alCfg.buttonWarnSec || 10) + ' 秒预警）</span>' +
            '</div>' +
            '<div class="rule-grid">' +
              '<article class="rule-card">' +
                '<h3>金钱、经验与星级结算</h3>' +
                '<div class="weight-bar-list">' +
                  '<div class="weight-row"><span><strong>战斗 / 首领金钱拆分</strong>（关底 / 击杀 / 星级）</span><span class="weight-pct">' + gs.endOfRound + '% / ' + gs.kills + '% / ' + gs.stars + '%</span></div>' +
                  '<div class="weight-row"><span><strong>经验来源</strong>（达成 ' + xs.killTargetPct + '% 击杀拿满）</span><span class="weight-pct">' + xs.kills + '% 击杀</span></div>' +
                  '<div class="weight-row"><span><strong>1 / 2 / 3 星评分门槛</strong>（每星 +1 齿轮）</span><span class="weight-pct">' + (rules.starThresholds || []).join('% / ') + '%</span></div>' +
                  '<div class="weight-row"><span><strong>全队零死亡额外加成</strong></span><span class="weight-pct">+' + (rules.noDeathsBonusPct || 10) + '%</span></div>' +
                  '<div class="weight-row"><span><strong>未获金钱与经验滚存下关</strong></span><span class="weight-pct">每难度 -' + ro.reductionPerAscension + '%（保底 ' + ro.minPct + '%）</span></div>' +
                '</div>' +
              '</article>' +
              '<article class="rule-card">' +
                '<h3>精英宝箱权重与后台圣坛</h3>' +
                '<div class="weight-bar-list">' +
                  (ec.weights || []).map((w) => (
                    '<div class="weight-row"><span><strong>' + esc(w.label) + '</strong>（' + esc(w.detail) + '）</span><span class="weight-pct">' + w.weight + '%</span></div>'
                  )).join('') +
                '</div>' +
                '<div class="enc-callout">' +
                  '后台圣坛：持续 ' + esc(sh.duration) + ' 秒回复 ' + esc(sh.maxHpPct) + '% 最大生命/魔法（每层疯魔 -' + esc(sh.insanityReductionPct) + '%）并享 ' + esc(sh.regenMult) + ' 倍恢复速率。<strong>注：' + esc(absentRoundsTxt) + '。</strong>' +
                '</div>' +
              '</article>' +
              '<article class="rule-card">' +
                '<h3>强化、卷轴与消耗品定价</h3>' +
                '<div class="weight-bar-list">' +
                  '<div class="weight-row"><span><strong>普通 / 罕见 / 稀有 / 传说强化单价</strong></span><span class="weight-pct">' + (as.costs || []).join(' / ') + '</span></div>' +
                  '<div class="weight-row"><span><strong>附魔卷轴品级权重</strong></span><span class="weight-pct">' + (as.scrollWeights || []).join(' / ') + '</span></div>' +
                  '<div class="weight-row"><span><strong>额外生命价格</strong></span><span class="weight-pct">' + as.lifePrice + ' 起（每难度 +' + as.lifeIncreasePerAsc + '，上限 ' + as.lifeMaxPrice + '）</span></div>' +
                  (() => {
                    const groups = as.rerollBaseCosts || [];
                    const span = (rounds) => (rounds.length > 1 ? rounds[0] + '–' + rounds[rounds.length - 1] : String(rounds[0]));
                    return groups.length
                      ? '<div class="weight-row"><span><strong>商店刷新基础价格</strong>（第 ' + groups.map((g) => span(g.rounds || [])).join(' / ') + ' 关）</span><span class="weight-pct">' + groups.map((g) => g.cost).join(' / ') + ' 金</span></div>' +
                        '<div class="weight-row"><span><strong>同一关内继续刷新</strong></span><span class="weight-pct">每次递增 ' + as.rerollStep + ' 金（另有 ' + as.rerollQuad + ' 金的二次递增项）</span></div>'
                      : '';
                  })() +
                '</div>' +
              '</article>' +
              '<article class="rule-card">' +
                '<h3>限时特惠栏位权重（8 折）</h3>' +
                '<div class="weight-bar-list">' +
                  '<div class="weight-row"><span><strong>统一折扣</strong>（第 ' + lto.lateRoundStart + ' 关起装备最低 ' + formatNumber(lto.lateMinCost) + ' 金）</span><span class="weight-pct">-' + lto.discountPct + '%</span></div>' +
                  (lto.weights || []).map((w) => (
                    '<div class="weight-row"><span><strong>' + esc(w.label) + '</strong>' + (w.label === '限定池装备' ? '（' + lto.poolSize + ' 件全英雄通用）' : '') + '</span><span class="weight-pct">' + w.weight + '</span></div>'
                  )).join('') +
                '</div>' +
              '</article>' +
            '</div>' +
          '</div>' +
          (effectiveTab === 'flow'
            ? '<div class="inter-foot-nav">' +
                '<button type="button" class="btn btn--quiet" data-inter-tab="vips">查看战斗中可选目标与 VIP（7）</button>' +
                '<button type="button" class="btn btn--quiet" data-inter-tab="npcs">查看后台偶遇 NPC（7）→</button>' +
              '</div>'
            : '') +
        '</section>';
    }

    // ===== SCENE B: 后台偶遇 NPC（按随机池 / 后期必出 / 蛋叔任务清晰分层） =====
    if (showNpcs) {
      const totalMatched = poolFiltered.length + guaranteedFiltered.length + (eggFiltered ? 1 : 0);
      html +=
        '<section class="content-section" aria-labelledby="inter-npcs-h">' +
          '<div class="section-head">' +
            '<h2 id="inter-npcs-h">后台偶遇 NPC（' + totalMatched + ' / 7）</h2>' +
            '<span class="section-meta">按出现机制分三层：4 选 2 随机池 / 后期 100% 必出 / 高难度条件任务</span>' +
          '</div>' +
          (!totalMatched
            ? '<p class="empty-state-desc">没有匹配的后台偶遇 NPC。</p>'
            : (poolFiltered.length
                ? '<div class="inter-tier">' +
                    '<div class="inter-tier-head">' +
                      '<h3>第一层：每局「4 选 2」随机池 <span class="faction-pill faction-pill--cosmic">每局抽 2 位</span></h3>' +
                      '<span class="section-meta">开局确定本局池中 2 位人选，在各自关卡窗口的后台出现</span>' +
                    '</div>' +
                    '<div class="npc-grid--2col">' +
                      poolFiltered.map((n) => renderAirlockNpcCardHtml(n, tokens)).join('') +
                    '</div>' +
                  '</div>'
                : '') +
              (guaranteedFiltered.length
                ? '<div class="inter-tier">' +
                    '<div class="inter-tier-head">' +
                      '<h3>第二层：中后期固定必出 <span class="faction-pill faction-pill--frog">100% 出现</span></h3>' +
                      '<span class="section-meta">第 9～13 关后 100% 出现</span>' +
                    '</div>' +
                    '<div class="npc-grid--2col">' +
                      guaranteedFiltered.map((n) => renderAirlockNpcCardHtml(n, tokens)).join('') +
                    '</div>' +
                  '</div>'
                : '') +
              (eggFiltered
                ? '<div class="inter-tier">' +
                    '<div class="inter-tier-head">' +
                      '<h3>第三层：蛋叔的条件任务</h3>' +
                      '<span class="section-meta">首次可出现窗口为第 1 或第 6 关后；第 1 关接蛋支持二段双倍押注</span>' +
                    '</div>' +
                    renderEggKeeperQuestCardHtml(eggFiltered, tokens) +
                  '</div>'
                : '')) +
          (effectiveTab === 'npcs'
            ? '<div class="inter-foot-nav">' +
                '<button type="button" class="btn btn--quiet" data-inter-tab="flow">← 返回撤到后台：结算与常驻</button>' +
                '<button type="button" class="btn btn--quiet" data-inter-tab="schedule">查看关卡行程表 →</button>' +
              '</div>'
            : '') +
        '</section>';
    }

    // ===== SCENE C: 战斗中可选目标与 7 位营救 VIP =====
    if (showVips) {
      const winText = (optObj.roundWindows || []).map((w) => '第 ' + w.join('、') + ' 关').join('；');
      html +=
        '<section class="content-section" aria-labelledby="inter-vips-h">' +
          '<div class="section-head">' +
            '<h2 id="inter-vips-h">战斗中：可选目标与营救 VIP（' + vipsFiltered.length + ' / ' + allVips.length + '）</h2>' +
            '<span class="section-meta">发生在普通关卡战斗过程中（非后台阶段），7 位 VIP 单局不重复</span>' +
          '</div>' +
          '<div class="enc-callout">' +
            '触发规律：战斗开局 <strong>' + (optObj.spawnDelay || 15) + ' 秒</strong>刷出可选目标；在 3 个关卡窗口（<strong>' + esc(winText) + '</strong>）各选一次。' +
            '救出 VIP 后选择「拿走金钱」的奖励配置：' + esc(optObj.goldFormula || '') + '。' +
          '</div>' +
          '<div class="inter-tier">' +
            '<div class="inter-tier-head">' +
              '<h3>6 种营救任务玩法</h3>' +
              '<span class="section-meta">仅标「竞技场 / 线性图」的 3 种任务会在线性通道地图出现</span>' +
            '</div>' +
            '<div class="obj-type-grid">' +
              (optObj.types || []).map((ot) => (
                '<div class="obj-type-card">' +
                  renderIconAsset(ot.icon, 'obj-type-icon', '', 36, 36) +
                  '<div class="enc-card-title-group">' +
                    '<div class="enc-card-title-row">' +
                      '<strong>' + esc(ot.name) + '</strong>' +
                      '<span class="tag-static">' + (ot.allowLinear ? '竞技场 / 线性图' : '仅竞技场') + '</span>' +
                    '</div>' +
                    '<span class="npc-option-desc">' + esc(ot.desc) + '</span>' +
                  '</div>' +
                '</div>'
              )).join('') +
            '</div>' +
          '</div>' +
          '<div class="inter-tier">' +
            '<div class="inter-tier-head">' +
              '<h3>7 位营救 VIP 奖励一览</h3>' +
              '<button type="button" class="jump-chip" data-jump-cat="event">查看奇遇强化词条</button>' +
            '</div>' +
            (!vipsFiltered.length
              ? '<p class="empty-state-desc">没有匹配的营救 VIP。</p>'
              : '<div class="npc-grid--2col">' +
                  vipsFiltered.map((v) => (
                    '<article class="npc-card">' +
                      '<div class="npc-head">' +
                        renderIconAsset(v.icon, 'npc-icon', 'npc-icon', 48, 48) +
                        '<div class="enc-card-title-group">' +
                          '<div class="enc-card-title-row">' +
                            '<h3>' + highlightText(v.name, tokens) + '</h3>' +
                            '<span class="faction-pill faction-pill--frog">战斗中营救 VIP</span>' +
                          '</div>' +
                          (v.tagline ? '<span class="section-meta">' + highlightText(v.tagline, tokens) + '</span>' : '') +
                        '</div>' +
                      '</div>' +
                      '<div class="npc-options">' +
                        (v.options || []).map((o) => (
                          '<div class="npc-option-box">' +
                            '<span class="npc-option-title">' + highlightText(o.title, tokens) + '</span>' +
                            '<span class="npc-option-desc">' + highlightText(o.desc, tokens) + '</span>' +
                          '</div>'
                        )).join('') +
                      '</div>' +
                    '</article>'
                  )).join('') +
                '</div>') +
          '</div>' +
          (effectiveTab === 'vips'
            ? '<div class="inter-foot-nav">' +
                '<button type="button" class="btn btn--quiet" data-inter-tab="flow">进入后台：结算与常驻设施 →</button>' +
                '<button type="button" class="btn btn--quiet" data-inter-tab="schedule">查看关卡行程表</button>' +
              '</div>'
            : '') +
        '</section>';
    }

    // ===== SCENE D: 关卡行程索引表 =====
    if (showSchedule) {
      const actGroups = [
        { act: 1, title: '第 1 幕（第 1～5 关）', sub: '起步发育、第 1 幕终章首领与杂耍表演 1（第 5 关无圣坛）', rows: schedule.filter((r) => r.act === 1) },
        { act: 2, title: '第 2 幕（第 6～10 关）', sub: '中期成型、第 2 幕终章首领与杂耍表演 2（第 10 关无圣坛）', rows: schedule.filter((r) => r.act === 2) },
        { act: 3, title: '第 3 幕与盛大终场（第 11～16 关）', sub: '终局冲刺、坚守战、科里奥克奇、安可与法师之巅（第 14～16 关无圣坛）', rows: schedule.filter((r) => r.act === 3) },
      ];
      html +=
        '<section class="content-section" aria-labelledby="inter-sched-h">' +
          '<div class="section-head">' +
            '<h2 id="inter-sched-h">关卡行程与设施索引表</h2>' +
            '<span class="section-meta">点击任意遭遇名称即可跳转查看详情（金钱 / 经验池为每位玩家口径）</span>' +
          '</div>' +
          '<div class="act-schedule-stack">' +
            actGroups.map((ag) => (
              '<div class="act-schedule-group">' +
                '<div class="inter-tier-head">' +
                  '<h3>' + esc(ag.title) + '</h3>' +
                  '<span class="section-meta">' + esc(ag.sub) + '</span>' +
                '</div>' +
                '<div class="data-table-wrap">' +
                  '<table class="data-table detail-table schedule-table">' +
                    '<thead>' +
                      '<tr>' +
                        '<th scope="col">关卡</th>' +
                        '<th scope="col">可选遭遇</th>' +
                        '<th scope="col" class="num">每位玩家金钱 / 经验池</th>' +
                        '<th scope="col" class="num">商店价限</th>' +
                        '<th scope="col">后台常驻与节点</th>' +
                        '<th scope="col">可能排期 NPC</th>' +
                      '</tr>' +
                    '</thead>' +
                    '<tbody>' +
                      ag.rows.map((r) => {
                        const targetView = r.kind === 'boss' || r.kind === 'finale' ? 'bosses' : (r.kind === 'bonus' ? 'bonus' : 'stages');
                        const rewardTxt = r.kind === 'bonus'
                          ? '头名 +' + r.firstPlaceGold + ' 金'
                          : (r.kind === 'finale'
                            ? '基础 16 齿轮'
                            : formatNumber(r.goldPool) + ' 金 / ' + formatNumber(r.xpPool) + ' 经验');
                        const facility = [];
                        if (r.shrine) facility.push('圣坛');
                        else facility.push('无圣坛');
                        if (r.scrollVendor) facility.push('附魔卷轴');
                        if (r.optionalObjective) facility.push('战斗中可选目标窗口');
                        const fixedTxt = (r.fixedNpcs || []).concat(facility).join(' / ') || '终章结算';
                        return (
                          '<tr>' +
                            '<td data-label="关卡"><strong>第 ' + r.round + ' 关</strong><br><span class="section-meta">' + esc(r.name) + '</span></td>' +
                            '<td data-label="可选遭遇"><div class="schedule-enc-chips">' +
                              (r.encounters || []).map((e) => (
                                '<button type="button" class="jump-chip" data-jump-encounter="' + targetView + ':' + esc(e.name) + '">' + esc(e.name) + '</button>'
                              )).join('') +
                            '</div></td>' +
                            '<td data-label="每位玩家金钱 / 经验池" class="num">' + esc(rewardTxt) + '</td>' +
                            '<td data-label="商店价限" class="num">' + (r.shopMaxCost ? formatNumber(r.shopMaxCost) + ' 金' : '-') + (r.maxAffixLevel < 4 ? '<br><span class="section-meta">强化上限 普通</span>' : '') + '</td>' +
                            '<td data-label="后台常驻与节点">' + esc(fixedTxt) + '</td>' +
                            '<td data-label="可能排期 NPC">' + esc((r.scheduledNpcs || []).join('、') || '-') + '</td>' +
                          '</tr>'
                        );
                      }).join('') +
                    '</tbody>' +
                  '</table>' +
                '</div>' +
              '</div>'
            )).join('') +
          '</div>' +
          (effectiveTab === 'schedule'
            ? '<div class="inter-foot-nav">' +
                '<button type="button" class="btn btn--quiet" data-inter-tab="npcs">← 查看后台偶遇 NPC</button>' +
                '<button type="button" class="btn btn--quiet" data-inter-tab="flow">回到撤到后台：结算与常驻</button>' +
              '</div>'
            : '') +
        '</section>';
    }

    dom.viewRoot.innerHTML =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            '<h1>关底事件</h1>' +
            '<span class="view-subtitle">按场景查阅：战斗中可选目标（VIP）、撤到后台结算与常驻设施、后台偶遇 NPC 及关卡索引</span>' +
          '</div>' +
          '<div class="view-header-tools">' +
            '<button type="button" class="btn btn--quiet" data-inter-tab="' + (state.interTab === 'all' ? 'flow' : 'all') + '" aria-pressed="' + (state.interTab === 'all' ? 'true' : 'false') + '">' +
              (state.interTab === 'all' ? '切换回按场景查阅' : '全部同屏展开') +
            '</button>' +
            '<button type="button" class="btn btn--quiet" data-nav="stages">返回普通关卡</button>' +
          '</div>' +
        '</div>' +
      '</section>' +
      renderEncounterNavBar('intermission') +
      '<div class="inter-stepper" role="group" aria-label="关底事件场景切换">' +
        steps.map((st) => (
          '<button type="button" class="inter-step-btn" data-inter-tab="' + st.id + '" aria-pressed="' + (effectiveTab === st.id ? 'true' : 'false') + '">' +
            '<span class="inter-step-num">' + st.num + '</span>' +
            '<span class="inter-step-body">' +
              '<span class="inter-step-title">' + esc(st.title) + '</span>' +
              '<span class="inter-step-sub">' + esc(st.sub) + '</span>' +
            '</span>' +
          '</button>'
        )).join('') +
      '</div>' +
      html;
  }

  // ==================== SIX EQUIPMENT SLOTS AND THEIR AUGMENTS ====================

  function buildAffixSummary(it, tier, detail) {
    const tpl = AFFIX_TEMPLATES[it.id];
    if (tpl) return tpl.statLabel + ' +' + gearNumber(socketDisplayValue(it.id, detail.effVal)) + tpl.unit;
    return (it.attrs || []).slice(0, 2).map(a => {
      const raw = getAffixRowTierString(a, tier);
      return a[0] + ' ' + (detail.boosted ? scaleNumberString(raw, detail.ampMult) : raw);
    }).join('，');
  }

  function computeBuildTotals(build = buildState) {
    const statTotals = new Map(); // flat and percentage bonuses must not share a bucket
    const otherEffects = [];
    const attackType = heroByName.get(build.hero).stats.attackType;
    const overviewMap = new Map(); // cat||groupName -> { category, name, iconKey, rows, carrierMap, propTotals }
    const eldritchList = [];
    let totalGold = 0;

    function ensureBuildGroup(cat, name, iconKey) {
      const gKey = cat + '||' + name;
      let g = overviewMap.get(gKey);
      if (!g) {
        g = {
          category: cat,
          name,
          iconKey: iconKey || '',
          rows: [],
          carrierMap: new Map(),
          propTotals: new Map(),
        };
        overviewMap.set(gKey, g);
      }
      return g;
    }

    build.slots.forEach((slot, sIdx) => {
      if (!slot) return;
      const eq = equipByKey.get(slot.itemKey);
      if (!eq) return;
      totalGold += eq.cost || 0;
      const calc = computeSlotCalc(slot);
      collectEquipmentStats(statTotals,otherEffects,eq,sIdx,calc,attackType,slot);

      slot.sockets.forEach((sock, kIdx) => {
        if (!sock) return;
        const it = itemById.get(sock.id);
        if (!it) return;
        const det = calc.socketDetails[kIdx] || { ampPct: 0, ampMult: 1, boosted: false, baseVal: 0, effVal: 0 };
        const rar = getRarityForSocket(it, sock.tier);

        if (it.cat === 'eldritch') {
          const eff = (it.attrs || []).slice(0, 2).map((a) => a[0] + ' ' + (a[1] || '')).join('，');
          eldritchList.push({
            name: it.name,
            summary: eff,
            slotIdx: sIdx,
            carrierName: eq.name,
            carrierIcon: eq.icon,
          });
          return;
        }

        const tpl = AFFIX_TEMPLATES[it.id];
        const attrSummary = buildAffixSummary(it, sock.tier, det);

        let cat = 'other';
        let gName = '物品与奇遇强化';
        let gIcon = (it.icons && it.icons[0]) || it.icon || '';
        if (it.cat === 'hero_skill') {
          cat = 'skill';
          gName = it.target || it.name;
        } else if (it.cat === 'souvenir_affix') {
          cat = 'souvenir';
          gName = it.target || it.name;
        } else if (it.cat === 'item_socket') {
          cat = 'other';
          gName = isSupportAffix(sock.id) ? '槽位增幅强化' : '装备自身强化';
        } else if (it.cat === 'event') {
          cat = 'other';
          gName = '奇遇强化';
        }

        const g = ensureBuildGroup(cat, gName, gIcon);
        g.rows.push({
          title: it.name,
          rarKey: rar.key,
          rankBadge: rar.label,
          bonusPct: Math.round(det.ampPct || 0),
          summary: attrSummary,
          boosted: det.boosted,
          slotIdx: sIdx,
          carrierName: eq.name,
        });
        const prevC = g.carrierMap.get(sIdx) || { slotIdx: sIdx, name: eq.name, iconKey: eq.icon, count: 0 };
        prevC.count += 1;
        g.carrierMap.set(sIdx, prevC);

        if (tpl) {
          const isPct = tpl.unit === '%';
          const pKey = tpl.statLabel + '||' + (isPct ? '1' : '0') + '||0';
          const prevP = g.propTotals.get(pKey) || { label: tpl.statLabel, sum: 0, isPct, isNeg: false };
          prevP.sum += socketDisplayValue(it.id, det.effVal);
          g.propTotals.set(pKey, prevP);
        } else if (Array.isArray(it.attrs)) {
          it.attrs.forEach((a) => {
            const rawV = String(getAffixRowTierString(a, sock.tier)).trim();
            const m = /^([+-]?)(\d*\.?\d+)(%?)$/.exec(rawV);
            if (!m) return;
            const num = parseFloat(m[2]) * (det.ampMult || 1);
            if (!Number.isFinite(num)) return;
            const isPct = m[3] === '%';
            const isNeg = m[1] === '-' || isNegativeReportProp('', a[0]);
            const pKey = a[0] + '||' + (isPct ? '1' : '0') + '||' + (isNeg ? '1' : '0');
            const prevP = g.propTotals.get(pKey) || { label: a[0], sum: 0, isPct, isNeg };
            prevP.sum += num;
            g.propTotals.set(pKey, prevP);
          });
        }
      });
    });

    const finalize = (cat) => Array.from(overviewMap.values())
      .filter((g) => g.category === cat)
      .map((g) => ({
        category: g.category,
        name: g.name,
        iconKey: g.iconKey,
        rows: g.rows,
        carrierLinks: Array.from(g.carrierMap.values()),
        totals: Array.from(g.propTotals.values()).map((pt) => ({
          label: pt.label,
          value: (pt.isNeg ? '-' : '+') + gearNumber(Math.abs(pt.sum)) + (pt.isPct ? '%' : ''),
        })),
      }))
      .sort((a, b) => (b.rows.length - a.rows.length) || a.name.localeCompare(b.name, 'zh-CN'));

    const mode = normalizeTreeMode(build.treeMode);
    let blessingPoints = 0;
    let blessingCount = 0;
    const missingBlessings = [];
    if (mode !== 'off' && BLESSING_TREE && Array.isArray(BLESSING_TREE.tracks)) {
      if (!BLESSING_TREE.tracks.length) missingBlessings.push('升级树');
      else if (missingTreeNodeCount) missingBlessings.push('资料中缺少的 ' + missingTreeNodeCount + ' 个节点');
      const unlockedNodes = [];
      const depthMap = build.treeDepth || treeDepth;
      BLESSING_TREE.tracks.forEach((tr) => {
        const d = mode === 'full' ? tr.nodes.length : (depthMap[tr.id] || 0);
        for (let i = 0; i < d && i < tr.nodes.length; i++) {
          const n = tr.nodes[i];
          const it = itemById.get(n.itemId);
          blessingPoints += n.cost || 0;
          blessingCount += 1;
          if (it) {
            unlockedNodes.push({
              key: n.key,
              itemId: n.itemId,
              type: n.type,
              value: n.value,
              name: it.name,
              desc: it.desc === ICU_LUCKY_RAW ? ICU_LUCKY_READABLE : (it.desc || ''),
              trackName: tr.name,
              col: n.col,
            });
          } else missingBlessings.push(n.name || tr.name + '第 ' + (i + 1) + ' 阶');
        }
      });
      if (unlockedNodes.length) {
        missingBlessings.push(...collectBlessingStats(statTotals, otherEffects, unlockedNodes, heroByName.get(build.hero).stats));
      }
    }

    finalizeEquipmentStats(statTotals);
    const cdr=statTotals.get('冷却时间减少%')?.sum;
    return {
      totalGold, statTotals, otherEffects, blessingPoints, blessingCount, missingBlessings,
      equipmentCdrSummary: cdr ? '装备与升级通用冷却缩减：' + gearNumber(cdr) + '%' : '',
      skillGroups: finalize('skill'),
      souvenirGroups: finalize('souvenir'),
      otherGroups: finalize('other'),
      eldritchList,
    };
  }

  function renderBuilderOverviewGroupHtml(grp) {
    const totalsHtml = grp.totals.length
      ? '<div class="report-total-pills">' +
          grp.totals.map((t) => (
            '<span class="report-total-pill">' +
              '<span>' + esc(t.label) + '</span>' +
              '<strong>' + esc(t.value) + '</strong>' +
              '<span>词条合计</span>' +
            '</span>'
          )).join('') +
        '</div>'
      : '';

    const carriersHtml = grp.carrierLinks.length
      ? '<div class="report-carrier-links">' +
          grp.carrierLinks.map((c) => (
            '<button type="button" class="report-carrier-btn" data-builder-jump-slot="' + c.slotIdx + '">' +
              (c.iconKey ? renderIconAsset(c.iconKey, '', '', 22, 16) : '') +
              '<span>槽' + (c.slotIdx + 1) + ' ' + esc(c.name) + (c.count > 1 ? ' ×' + c.count : '') + '</span>' +
            '</button>'
          )).join('') +
        '</div>'
      : '';

    const rowsHtml = grp.rows.map((r) => (
      '<div class="report-affix-row report-affix-row--' + r.rarKey + '">' +
        '<div class="report-affix-top">' +
          '<span class="report-affix-title">' + esc(r.title) + '</span>' +
          '<span>' + esc(r.rankBadge) + (r.bonusPct > 0 ? ' · 增幅 +' + r.bonusPct + '%' : '') + '</span>' +
        '</div>' +
        (r.summary ? '<div class="' + (r.boosted ? 'report-affix-boosted' : 'report-affix-vals') + '">' + esc(r.summary) + '</div>' : '') +
      '</div>'
    )).join('');

    return (
      '<article class="report-ov-card">' +
        '<div class="report-ov-head">' +
          '<div class="report-ov-head-top">' +
            '<div class="report-ov-head-left">' +
              (grp.iconKey ? renderIconAsset(grp.iconKey, '', '', 26, 26) : '') +
              '<span class="report-ov-name">' + esc(grp.name) + '</span>' +
            '</div>' +
            '<span class="section-meta">' + grp.rows.length + ' 条</span>' +
          '</div>' +
          totalsHtml +
          carriersHtml +
        '</div>' +
        '<div class="report-ov-rows">' + rowsHtml + '</div>' +
      '</article>'
    );
  }

  function renderBuilderLibraryHtml() {
    const heroCounts = new Map();
    savedBuilds.forEach((b) => heroCounts.set(b.hero, (heroCounts.get(b.hero) || 0) + 1));
    const filterHero = buildState.libraryHero && heroCounts.has(buildState.libraryHero) ? buildState.libraryHero : '';
    const filtered = filterHero ? savedBuilds.filter((b) => b.hero === filterHero) : savedBuilds;

    const filterBtns =
      '<button type="button" class="seg-btn" data-builder-lib-hero="" aria-pressed="' + (!filterHero ? 'true' : 'false') + '">全部（' + savedBuilds.length + '）</button>' +
      Array.from(heroCounts.entries()).map(([hn, cnt]) => (
        '<button type="button" class="seg-btn" data-builder-lib-hero="' + esc(hn) + '" aria-pressed="' + (filterHero === hn ? 'true' : 'false') + '">' +
          esc(hn) + '（' + cnt + '）' +
        '</button>'
      )).join('');

    const cardsHtml = filtered.length
      ? '<div class="builder-saved-grid">' +
          filtered.map((b) => {
            const isCur = buildState.activeBuildId && b.id === buildState.activeBuildId;
            let gold = 0;
            let equipCnt = 0;
            let sockCnt = 0;
            const iconsHtml = (b.slots || []).map((sl) => {
              if (!sl) return '';
              const eq = equipByKey.get(sl.itemKey);
              if (!eq) return '';
              equipCnt += 1;
              gold += eq.cost || 0;
              sockCnt += (sl.sockets || []).filter(Boolean).length;
              return renderIconAsset(eq.icon, '', '', 34, 25);
            }).join('');
            return (
              '<article class="builder-saved-card' + (isCur ? ' is-current' : '') + '">' +
                '<div class="report-ov-head-top">' +
                  '<div class="report-ov-head-left">' +
                    renderHeroAvatar(b.hero, 'hero-avatar-chip', 30, 17) +
                    '<strong>' + esc(b.name) + '</strong>' +
                  '</div>' +
                  '<span class="section-meta">' + esc(b.hero) + ' · ' + heroLevel(b.level) + ' 级</span>' +
                '</div>' +
                '<div class="builder-saved-icons">' + (iconsHtml || '<span class="section-meta">未添加装备</span>') + '</div>' +
                '<div class="section-meta">' + equipCnt + ' 件装备 · ' + sockCnt + ' 条强化' +
                  (Array.isArray(b.souvenirs) && b.souvenirs.length ? ' · ' + b.souvenirs.length + ' 件纪念品' : '') +
                  (b.treeMode && b.treeMode !== 'off' ? ' · ' + (b.treeMode === 'full' ? '满级升级树' : '含升级树') : '') +
                  ' · ' + formatNumber(gold) + ' 金</div>' +
                '<div class="aug-card-tools">' +
                  '<button type="button" class="btn btn--primary btn--compact" data-load-saved-build="' + esc(b.id) + '">载入</button>' +
                  '<button type="button" class="btn btn--quiet btn--compact" data-dup-saved-build="' + esc(b.id) + '">存副本</button>' +
                  '<button type="button" class="btn btn--quiet btn--compact" data-del-saved-build="' + esc(b.id) + '">删除</button>' +
                '</div>' +
              '</article>'
            );
          }).join('') +
        '</div>'
      : '<p class="section-meta">还没有保存的Build。保存当前Build后，可以在这里载入或复制。</p>';

    const isUpdating = Boolean(buildState.activeBuildId && savedBuilds.some((b) => b.id === buildState.activeBuildId));
    return (
      '<section class="builder-library-panel" aria-label="本地Build库">' +
        '<div class="report-ov-head-top">' +
          '<strong>本地Build库（' + savedBuilds.length + '）</strong>' +
          '<button type="button" class="btn btn--quiet btn--compact" data-builder-toggle-library="0">收起Build库</button>' +
        '</div>' +
        '<div class="builder-save-row">' +
          '<label for="builder-name-input" class="visually-hidden">Build名称</label>' +
          '<input id="builder-name-input" class="report-match-input" type="text" maxlength="48" value="' + esc(buildState.buildName || '') + '" placeholder="Build名称（留空自动命名）">' +
          '<button type="button" class="btn btn--primary btn--compact" id="builder-save-cur-btn">' + (isUpdating ? '覆盖当前Build' : '保存当前Build') + '</button>' +
          (isUpdating ? '<button type="button" class="btn btn--quiet btn--compact" id="builder-save-as-btn">另存为新Build</button>' : '') +
        '</div>' +
        (savedBuilds.length > 0 ? '<div class="seg-group" role="group" aria-label="按英雄筛选Build">' + filterBtns + '</div>' : '') +
        cardsHtml +
      '</section>'
    );
  }

  // ==================== 6-SLOT VIEWPORT-LOCKED BUILD WORKSHOP (CLICK-ONLY) ====================

  function heroPanelValues(hero, level, totals) {
    const s = hero.stats;
    const bonus = (label) => totals?.statTotals.get(label)?.sum || 0;
    const attr = {};
    const whole = {};
    for (const [key, label] of Object.entries(HERO_ATTRIBUTES)) {
      attr[key] = +(s[key] + (level - 1) * s[key + 'Gain'] + bonus('全属性') + bonus(label)).toFixed(3);
      whole[key] = Math.floor(attr[key]);
    }
    const attackAttr = s.primary === 'all' ? (whole.str + whole.agi + whole.int) * 0.45 : whole[s.primary];
    const baseAttackMin = Math.floor(s.attackMin + attackAttr);
    const baseAttackMax = Math.floor(s.attackMax + attackAttr);
    const attackAura=1+bonus('基础攻击力增幅%')/100;
    const attackMin=Math.floor((s.attackMin+attackAttr)*attackAura + bonus('攻击力'));
    const attackMax=Math.floor((s.attackMax+attackAttr)*attackAura + bonus('攻击力'));
    const bonusAttackMin = attackMin - baseAttackMin;
    const bonusAttackMax = attackMax - baseAttackMax;
    const asPctMult = 1 + bonus('攻击速度%') / 100;
    const attackPoints=Math.min(700,Math.max(s.attackSpeed-80,(s.attackSpeed+whole.agi+bonus('攻击速度'))*asPctMult));
    const armorExact=s.armor+whole.agi/6+bonus('护甲');
    const directMagic = bonus('直接魔法抗性%');
    const baseMagic=s.magicResistance==null?null:clampPercent(s.magicResistance+whole.int*.125+directMagic);
    const hpAmp=bonus('生命恢复增强%'), mpAmp=bonus('魔法恢复增强%');
    const mpBase=s.mp+whole.int*12+bonus('魔法值')+bonus('每级魔法值')*level;
    const mpPct=bonus('最大魔法值%');
    const mp=Math.floor(mpBase*(1+mpPct/100));
    const mpFlat=s.mpRegen+whole.int*.05+bonus('魔法恢复');
    const mpRegen=mpFlat*(1+mpAmp/100), conversion=bonus('魔力转为额外生命%')/100;
    const hpFlat=s.hpRegen+whole.str*.1+bonus('生命恢复')+mpRegen*conversion;
    const lifesteal=bonus('攻击吸血%')*(1+hpAmp/100), spellLifesteal=bonus('法术吸血%')*(1+hpAmp/100);
    return {
      attr, whole, attackAttr, baseAttackMin, baseAttackMax, bonusAttackMin, bonusAttackMax,
      attackMin, attackMax, attack:attackMin+'–'+attackMax,
      attackPoints, speed:Math.round(attackPoints), attackRate:attackPoints/(100*s.attackTime),
      interval:100*s.attackTime/attackPoints, range:s.range+bonus('攻击距离'),
      hp:Math.floor(s.hp+whole.str*20+bonus('生命值')+bonus('每级生命值')*level+mp*conversion), mp, hpFlat, mpFlat,
      hpRegen:hpFlat*(1+hpAmp/100), mpRegen, hpAmp, mpAmp,
      armorExact, armor:+armorExact.toFixed(1), physical:100*.06*armorExact/(1+.06*Math.abs(armorExact)),
      baseMagic, magic:baseMagic==null?null:remainingPercent([baseMagic,bonus('魔法抗性%')]),
      status:bonus('状态抗性%'), slow:bonus('减速抗性%'), evasion:bonus('闪避%'),
      spellAmp:bonus('技能增强%'), lifesteal, creepLife:lifesteal*.6, spellLifesteal, creepSpell:spellLifesteal*.2,
      castRange:bonus('施法距离'), aoe:bonus('作用范围'), cooldown:bonus('冷却时间减少%'),
      manaCost:bonus('魔法消耗降低%'), debuffAmp:bonus('负面状态持续时间%'),
      move:Math.min(550,Math.round((s.move+bonus('移动速度'))*(1+bonus('移动速度%')/100))),
    };
  }

  function renderHeroHud(hero, level, totals, gearLedger = '') {
    const s = hero.stats;
    const v = heroPanelValues(hero, level, totals);
    const icon = (key, size) => renderIconAsset('hud:' + key, 'hud-icon', '', size, size);
    const attributes = Object.entries(HERO_ATTRIBUTES).map(([key, label]) =>
      '<div class="hud-attribute' + (s.primary === key ? ' is-primary' : '') + '">' +
        icon(key, 24) + '<dt>' + label + '</dt><dd><b data-hud="' + key + '">' + v.attr[key] + '</b>' +
        '<small>+' + s[key + 'Gain'] + ' /级</small></dd></div>').join('');
    const combat = [['attack', '攻击力'], ['armor', '护甲'], ['speed', '攻击速度'], ['move', '移动速度']]
      .map(([key, label]) => '<div>' + icon(key, 21) + '<dt>' + label + '</dt><dd data-hud="' + key + '">' + v[key] + '</dd></div>').join('');
    const bar = (key, label) => '<div class="hud-resource hud-resource--' + key + '">' +
      '<span>' + label + '上限</span><strong data-hud="' + key + '">' + formatNumber(v[key]) + '</strong>' +
      '<small aria-label="' + label + '每秒恢复">+' + Number(v[key + 'Regen'].toFixed(2)) + '/秒</small></div>';
    const role = '<span class="hud-role">' + icon(s.primary, 17) + esc(hero.primaryAttr) + ' · ' + esc(s.attackType) + '</span>';
    const identity = totals ? '<label class="hud-portrait">' +
      '<select id="builder-hero-select" class="hud-hero-select" aria-label="选择英雄">' +
        DATA.heroes.map(h => '<option value="' + esc(h.name) + '"' + (h.name === hero.name ? ' selected' : '') + '>' + esc(h.name) + '</option>').join('') +
      '</select>' + renderHeroAvatar(hero.name, 'hud-portrait-img', 112, 66) +
      '<span class="hud-picker-hint" aria-hidden="true">更换英雄</span></label>' : '';
    const prefix = totals ? 'builder' : 'dossier';
    const editor = '<div class="hud-level-editor"><label class="hud-level"><span>等级</span><select id="' + prefix + '-level-select" aria-label="英雄等级">' +
      Array.from({ length: MAX_HERO_LEVEL }, (_, i) => '<option' + (i + 1 === level ? ' selected' : '') + '>' + (i + 1) + '</option>').join('') +
      '</select></label><div class="hud-range"><span aria-hidden="true">1</span><input type="range" min="1" max="' + MAX_HERO_LEVEL +
      '" step="1" value="' + level + '" id="' + prefix + '-level-range" aria-label="滑动预览英雄等级" aria-valuetext="' + level +
      ' 级" style="--level-fill:' + (level - 1) / (MAX_HERO_LEVEL - 1) * 100 + '%"><span aria-hidden="true">' + MAX_HERO_LEVEL + '</span></div></div>';
    const name = '<div class="hud-name-row"><strong>' + (totals ? '英雄状态' : '生命与魔法') + '</strong>' + role + '</div>';
    return '<section class="hero-hud' + (totals ? '' : ' hero-hud--dossier') + '" aria-label="英雄状态面板">' +
      '<div class="hud-overview"><div class="hud-core">' + identity +
        '<div class="hud-vitals">' + name + bar('hp', '生命') + bar('mp', '魔法') + '</div>' + editor +
        '<dl class="hud-attributes" aria-label="三维属性与每级成长">' + attributes + '</dl>' +
        '<dl class="hud-combat" aria-label="战斗属性">' + combat + '</dl>' +
      '</div>' +
      (totals ? '<div class="hud-loadout"><div class="hud-gear-head"><strong>装备加成</strong><span class="hud-cost" aria-label="装备总价">' + renderGoldSvg() +
        formatNumber(totals.totalGold) + ' 金</span>' +
        '<details class="hud-notes"><summary>计算说明</summary><p>穿装值包含装备固定属性、物品属性强化、作用于持有者的常驻被动和光环，以及在下方开启时的永久升级树常驻属性。' +
        '技能与天赋、纪念品主动/触发效果、奇遇、邪异、队友光环、主动及未确定的切换状态不计入。</p></details>' +
        '<a class="hud-dossier-link" href="#view=hero&amp;hero=' + encodeURIComponent(hero.name) + '&amp;hsec=stats">英雄资料 ↗</a></div>' +
        '<div class="hud-bonuses" aria-label="装备加成明细">' + (gearLedger || '<span class="section-meta">无装备加成</span>') + '</div></div>'
        : '<div class="hud-reference"><span>基础攻击距离 <b>' + s.range + '</b></span><span>基础攻击间隔 <b>' + s.attackTime + ' 秒</b></span>' +
          '<span>客户端版本 ' + esc(DATA.meta.heroStatsBuildId) + '</span></div>') + '</div>' +
      (totals ? renderHeroDetailSheet(hero,level,totals) : '') +
    '</section>';
  }

  function bindLevelPreview(hero, totals, setLevel) {
    const hud = dom.viewRoot.querySelector('.hero-hud');
    if (!hud) return;
    const select = hud.querySelector('.hud-level select'), range = hud.querySelector('input[type="range"]');
    function update(source, commit) {
      const level = heroLevel(source.value);
      range.value = select.value = String(level);
      range.setAttribute('aria-valuetext', level + ' 级');
      range.style.setProperty('--level-fill', (level - 1) / (MAX_HERO_LEVEL - 1) * 100 + '%');
      const v = heroPanelValues(hero, level, totals);
      hud.querySelectorAll('[data-hud]').forEach(el => {
        const key = el.dataset.hud;
        el.textContent = key === 'hp' || key === 'mp' ? formatNumber(v[key]) : (v.attr[key] ?? v[key]);
      });
      for (const key of ['hp', 'mp']) hud.querySelector('.hud-resource--' + key + ' small').textContent = '+' + Number(v[key + 'Regen'].toFixed(2)) + '/秒';
      setLevel(level, commit);
      if (totals) updateHeroDetailSheet(hud.querySelector('.hud-stat-sheet'),hero,level,totals,v);
    }
    select.addEventListener('change', () => update(select, true));
    range.addEventListener('input', () => update(range, false));
    range.addEventListener('change', () => update(range, true));
  }

  let expandGearSources = false;
  let scrollBeforeLibrary = 0;
  let libraryPage = 0, libraryFilterKey = '';
  function pageLibrary(items, key) {
    if (key !== libraryFilterKey) { libraryFilterKey=key; libraryPage=0; }
    const size=10, pages=Math.ceil(items.length/size);
    libraryPage=Math.max(0,Math.min(libraryPage,pages-1));
    const start=libraryPage*size, end=Math.min(start+size,items.length);
    const controls=pages<=1?'':'<div class="lib-pages" role="group" aria-label="物品或词条翻页"><span>'+ (start+1)+'–'+end+' / '+items.length+'</span>'+
      '<button type="button" class="btn btn--quiet btn--compact" data-lib-page="-1"'+(libraryPage===0?' disabled':'')+'>上一页</button>'+
      '<button type="button" class="btn btn--quiet btn--compact" data-lib-page="1"'+(libraryPage===pages-1?' disabled':'')+'>下一页</button></div>';
    return {items:items.slice(start,end),controls};
  }
  function jumpInBuilder(selector) {
    const target=dom.viewRoot.querySelector(selector), scroller=dom.viewRoot.querySelector('.builder-workarea');
    if (!target||!scroller) return;
    scroller.scrollTop+=target.getBoundingClientRect().top-scroller.getBoundingClientRect().top;
    target.tabIndex=-1; target.focus({preventScroll:true});
  }
  function gearNumber(value) { return String(+value.toFixed(2)); }
  function signedGear(value, unit = '') { return (value > 0 ? '+' : '') + gearNumber(value) + unit; }
  function renderGearLedger(totals, compact) {
    const rows = Array.from(totals.statTotals.values(), info => {
      const unit = info.isPct ? '%' : '';
      const sources = info.sources.map(s => sourceMarkup(s,info)).join('');
      return '<div class="gear-ledger-row"><dt>' + esc(info.label) + '</dt><dd><b' + (!info.applied?' class="muted"':'') + '>' + (info.applied?signedGear(info.sum,unit):'未计入') +
        '</b><span class="gear-origin">' + sources + '</span></dd></div>';
    });
    if (!rows.length) return '';
    const dl = r => '<dl class="gear-ledger">' + r.join('') + '</dl>';
    if (!compact || rows.length <= 3) return dl(rows);
    return dl(rows.slice(0,3)) + '<details class="gear-extra"' + (expandGearSources ? ' open' : '') + '><summary>其余 ' + (rows.length-3) +
      ' 项装备加成</summary>' + dl(rows.slice(3)) + '</details>';
  }

  function renderBuilderView() {
    // Native <details> queues its toggle event. Read the live state before replacing the editor.
    const oldSheet = dom.viewRoot.querySelector('.hud-stat-sheet');
    if (oldSheet) {
      heroSheetOpen = oldSheet.open;
      openHeroStatRows.clear();
      oldSheet.querySelectorAll('.sheet-stat[open]').forEach(row => openHeroStatRows.add(row.dataset.statKey));
    }
    const oldExtra = dom.viewRoot.querySelector('.gear-extra');
    if (oldExtra) expandGearSources = oldExtra.open;
    const scrollY=dom.viewRoot.querySelector('.builder-workarea')?.scrollTop || 0;
    const heroName = buildState.hero;
    const hp = HERO_POOLS[heroName] || { shopItems: [], antiques: [] };
    const equippedCount = getEquippedCount();
    const isFull = equippedCount >= MAX_BUILD_SLOTS;

    const activeSlot = buildState.slots[buildState.activeSlot];
    const activeEq = activeSlot ? equipByKey.get(activeSlot.itemKey) : null;
    const activeCalc = activeSlot ? computeSlotCalc(activeSlot) : null;
    const filledSocketCount = activeSlot ? activeSlot.sockets.filter(Boolean).length : 0;

    // Compact 6-slot inventory strip
    const invSlotsHtml = buildState.slots.map((sl, idx) => {
      const isActive = idx === buildState.activeSlot;
      if (!sl) {
        return (
          '<div class="inv-slot is-empty' + (isActive ? ' is-active' : '') + '" data-inv-slot="' + idx + '" tabindex="0" role="button" aria-label="槽位 ' + (idx + 1) + ' 空">' +
            '<span class="inv-slot-num">' + (idx + 1) + '</span>' +
            '<span>空槽</span>' +
          '</div>'
        );
      }
      const eq = equipByKey.get(sl.itemKey);
      const pips = sl.sockets.map((s) => {
        if (!s) return '<span class="inv-pip" aria-hidden="true"></span>';
        const it = itemById.get(s.id);
        const rar = it ? getRarityForSocket(it, s.tier) : { key: 'common' };
        return '<span class="inv-pip inv-pip--' + rar.key + '" aria-hidden="true"></span>';
      }).join('');

      const chosenTag = sl.itemKey === 'item_treads_of_ermacor' && HERO_ATTRIBUTES[sl.chosenStat]
        ? '（' + HERO_ATTRIBUTES[sl.chosenStat] + '）' : '';

      return (
        '<div class="inv-slot' + (isActive ? ' is-active' : '') + '" data-inv-slot="' + idx + '" tabindex="0" role="button" aria-label="槽位 ' + (idx + 1) + ' ' + esc((eq ? eq.name : '') + chosenTag) + '">' +
          '<span class="inv-slot-num">' + (idx + 1) + '</span>' +
          '<button type="button" class="inv-slot-remove" data-remove-slot="' + idx + '" title="移除" aria-label="移除装备">×</button>' +
          (eq ? renderIconAsset(eq.icon, 'inv-slot-img', '', 44, 32) : '') +
          '<span class="inv-slot-info">' +
            '<span class="inv-slot-name">' + esc((eq ? eq.name : '') + chosenTag) + '</span>' +
            '<span class="inv-socket-pips">' + pips + '</span>' +
          '</span>' +
        '</div>'
      );
    }).join('');

    // Compute 6-slot totals
    const totals = computeBuildTotals();

    // Pane 1: Live Dota 2 Item Tooltip OR Full 6-Slot Totals + Augment Overview
    let paneTooltipHtml = '';
    if (buildState.showTotalsPane) {
      const ovBlocks = [];
      if (totals.equipmentCdrSummary) {
        ovBlocks.push('<div class="report-cdr-banner">' + esc(totals.equipmentCdrSummary) + '</div>');
      }
      if (totals.skillGroups.length) {
        ovBlocks.push('<h3 class="report-sub-title">英雄技能强化总览</h3>' + totals.skillGroups.map(renderBuilderOverviewGroupHtml).join(''));
      }
      if (totals.souvenirGroups.length) {
        ovBlocks.push('<h3 class="report-sub-title">纪念品强化总览</h3>' + totals.souvenirGroups.map(renderBuilderOverviewGroupHtml).join(''));
      }
      if (totals.otherGroups.length) {
        ovBlocks.push('<h3 class="report-sub-title">装备与奇遇强化</h3>' + totals.otherGroups.map(renderBuilderOverviewGroupHtml).join(''));
      }
      if (totals.eldritchList.length) {
        ovBlocks.push(
          '<h3 class="report-sub-title">邪异（' + totals.eldritchList.length + ' 条）</h3>' +
          '<article class="report-ov-card"><div class="report-ov-rows">' +
            totals.eldritchList.map((el) => (
              '<div class="report-affix-row report-affix-row--eldritch">' +
                '<div class="report-affix-top">' +
                  '<span class="report-affix-title">' + esc(el.name) + '</span>' +
                  '<button type="button" class="report-carrier-btn" data-builder-jump-slot="' + el.slotIdx + '">槽' + (el.slotIdx + 1) + ' ' + esc(el.carrierName) + '</button>' +
                '</div>' +
                (el.summary ? '<div class="report-affix-vals">' + esc(el.summary) + '</div>' : '') +
              '</div>'
            )).join('') +
          '</div></article>'
        );
      }

      paneTooltipHtml =
        '<div class="build-totals-panel">' +
          '<div class="section-head">' +
            '<h2>六格总属性与强化总览</h2>' +
            '<button type="button" class="btn btn--quiet btn--compact" data-builder-toggle-totals="0">返回装备面板</button>' +
          '</div>' +
          '<div class="dt-gold">' + renderGoldSvg() + '总造价 ' + formatNumber(totals.totalGold) + ' 金</div>' +
          (totals.statTotals.size
            ? renderGearLedger(totals, false)
            : '<p class="ledger-desc">暂无基础属性加成。</p>') +
          (ovBlocks.length ? '<div class="report-col" style="margin-top:var(--space-sm)">' + ovBlocks.join('') + '</div>' : '') +
        '</div>';
    } else if (activeSlot && activeEq) {
      const curChosen = normalizeChosenStat(activeSlot.itemKey, activeSlot.chosenStat) || '';
      const chosenStatBar = activeSlot.itemKey === 'item_treads_of_ermacor'
        ? '<div class="builder-tree-row" id="builder-chosen-stat-row">' +
            '<span class="builder-sv-title">切换属性</span>' +
            '<div class="seg-group" role="group" aria-label="艾莫克之鞋切换属性">' +
              [['', '未选'], ['str', '力量'], ['agi', '敏捷'], ['int', '智力']].map(([val, lbl]) => (
                '<button type="button" class="seg-btn" data-slot-chosen-stat="' + val + '" aria-pressed="' + (curChosen === val ? 'true' : 'false') + '">' + lbl + '</button>'
              )).join('') +
            '</div>' +
          '</div>'
        : '';
      paneTooltipHtml = chosenStatBar + renderDotaItemTooltip(activeEq, activeCalc, { showRecipe: true });
    } else {
      paneTooltipHtml =
        '<div class="build-totals-panel">' +
          '<div class="empty-state">' +
            '<h2 class="empty-state-title">槽位 ' + (buildState.activeSlot + 1) + ' 为空</h2>' +
            '<p class="empty-state-desc">选择一件装备，加入当前Build。</p>' +
            '<div class="view-header-tools">' +
              '<button type="button" class="btn btn--primary btn--compact" data-builder-open-equip="1">选择装备</button>' +
              '<button type="button" class="btn btn--compact" id="builder-demo-preset-empty">载入代达罗斯示例</button>' +
            '</div>' +
          '</div>' +
        '</div>';
    }

    // Pane 2: Active Item Socket Stack (click-only targeting, no drag & drop)
    let paneSocketsHtml = '';
    if (activeSlot && activeEq) {
      const socketsHtml = activeSlot.sockets.map((sock, kIdx) => {
        if (!sock) {
          const targeted = buildState.targetSocket === kIdx;
          return (
            '<button type="button" class="socket-slot-empty' + (targeted ? ' is-targeted' : '') + '" data-target-socket="' + kIdx + '" aria-pressed="' + (targeted ? 'true' : 'false') + '">' +
              renderIconAsset(UI_ICONS.emptySocket, '', '', 28, 28) +
              '<span class="socket-empty-text">' +
                '<strong>空镶孔 #' + (kIdx + 1) + '</strong>' +
                '<span>' + (targeted ? '已选中，点击强化库“镶嵌”填入' : '点此选中目标镶孔') + '</span>' +
              '</span>' +
            '</button>'
          );
        }
        return renderAugmentCardHtml(sock, kIdx, activeCalc, { editable: true, totalSockets: activeSlot.maxSockets });
      }).join('');

      paneSocketsHtml =
        '<div class="socket-col-head">' +
          '<h2 class="socket-col-title">强化</h2>' +
          '<span class="section-meta">默认 ' + activeSlot.maxSockets + ' 孔（已镶 ' + filledSocketCount + ' / ' + activeSlot.maxSockets + '）</span>' +
        '</div>' +
        '<div class="socket-stack">' + socketsHtml + '</div>';
    } else {
      paneSocketsHtml =
        '<div class="socket-col-head"><h2 class="socket-col-title">强化</h2></div>' +
        '<p class="ledger-desc">先为当前槽位选择一件装备，系统将按装备真实孔位自动生成（1–8 孔）。</p>';
    }

    // Pane 3: Unified Library (Switch cleanly between 强化库 and 装备库)
    let libBodyHtml = '';
    if (buildState.libMode === 'equip') {
      const heroAntiqueKeys = Array.from(new Set([].concat(hp.antiques || [], (hp.extraAntiques || []).map((x) => x.key))));
      const ltoCount = EQUIPMENT.filter((e) => e.isLto).length;
      const pTabs = [
        ['hero_shop', '英雄商店（' + (hp.shopItems || []).length + '）'],
        ['hero_antique', '英雄古董（' + heroAntiqueKeys.length + '）'],
        ['lto', '限时特惠（' + ltoCount + '）'],
        ['all_shop', '全商店（' + EQUIPMENT.filter((e) => e.kind === 'shop').length + '）'],
        ['all_antique', '全古董（' + EQUIPMENT.filter((e) => e.kind === 'antique_pool' || e.kind === 'antique_extra').length + '）'],
      ];

      let pickerItems = [];
      if (buildState.pickerTab === 'hero_shop') {
        pickerItems = (hp.shopItems || []).map((k) => equipByKey.get(k)).filter(Boolean);
      } else if (buildState.pickerTab === 'hero_antique') {
        pickerItems = heroAntiqueKeys.map((k) => equipByKey.get(k)).filter(Boolean);
      } else if (buildState.pickerTab === 'lto') {
        pickerItems = EQUIPMENT.filter((e) => e.isLto);
      } else if (buildState.pickerTab === 'all_shop') {
        pickerItems = EQUIPMENT.filter((e) => e.kind === 'shop');
      } else {
        pickerItems = EQUIPMENT.filter((e) => e.kind === 'antique_pool' || e.kind === 'antique_extra');
      }

      // Deduplicate same-name DC/base variants (e.g. item_dc_boots_of_bearing vs item_boots_of_bearing)
      const dcNames = new Set(pickerItems.filter((e) => e.key.startsWith('item_dc_')).map((e) => e.name));
      pickerItems = pickerItems.filter((e) => e.key.startsWith('item_dc_') || !dcNames.has(e.name));

      const pkTokens = parseQueryTokens(buildState.pickerQuery);
      if (pkTokens.length) {
        pickerItems = pickerItems.filter((e) => pkTokens.every((t) => e._hay.includes(t)));
      }

      const page=pageLibrary(pickerItems,JSON.stringify(['equip',heroName,buildState.pickerTab,buildState.pickerQuery]));
      const pickerListHtml = page.items.length
        ? page.items.map((eq) => (
            '<div class="picker-row">' +
              '<div class="picker-row-left">' +
                renderIconAsset(eq.icon, 'picker-row-img', '', 40, 29) +
                '<div class="picker-row-info">' +
                  '<button type="button" class="table-link-btn picker-row-name" data-inspect-equip="' + esc(eq.key) + '">' + esc(eq.name) + '</button>' +
                  '<span class="picker-row-sub">' +
                    (eq.isLto ? '限时特惠 / ' : '') +
                    (eq.cost > 0 ? (referencePrice(eq) ? '配置标价 ' : '') + formatNumber(eq.cost) + ' 金' : '') +
                    (getEquipSocketCount(eq.key) > 0 ? (eq.cost > 0 ? ' · ' : '') + getEquipSocketCount(eq.key) + ' 孔' : '') +
                    (eq.stats && eq.stats.length ? ' / ' + eq.stats.slice(0, 2).map((s) => (s.prefix || '+') + s.value + ' ' + s.label.replace(/<[^>]+>/g, '')).join(' ') : '') +
                  '</span>' +
                '</div>' +
              '</div>' +
              '<div class="aug-card-tools">' +
                '<button type="button" class="btn btn--quiet btn--compact" data-builder-equip="' + esc(eq.key) + '"' + (isFull ? ' disabled' : '') + '>' + (isFull ? '已满' : '装备') + '</button>' +
                (activeSlot
                  ? '<button type="button" class="btn btn--quiet btn--compact" data-builder-replace="' + esc(eq.key) + '">替换</button>'
                  : '') +
              '</div>' +
            '</div>'
          )).join('')
        : '<p class="ledger-desc">无匹配装备。</p>';

      libBodyHtml =
        '<div class="lib-filters">' +
          '<div class="seg-group" role="group" aria-label="装备来源">' +
            pTabs.map(([val, lbl]) => (
              '<button type="button" class="seg-btn" data-builder-ptab="' + val + '" aria-pressed="' + (buildState.pickerTab === val ? 'true' : 'false') + '">' + lbl + '</button>'
            )).join('') +
          '</div>' +
          '<input id="builder-picker-q" class="sidebar-mini-input" type="search" value="' + esc(buildState.pickerQuery) + '" placeholder="筛选装备…">' +
        '</div>' +
        page.controls + '<div class="picker-scroll">' + pickerListHtml + '</div>';
    } else if (buildState.libMode === 'souvenir') {
      const resolveSv = (ref) => itemById.get(ref) || souvenirByName.get(ref) || null;
      const heroMainSvs = (hp.souvenirPool || []).map(resolveSv).filter(Boolean);
      const heroFlexSvs = (hp.flexSouvenirPool || []).map(resolveSv).filter(Boolean);
      const allSvs = itemsByCat.get('souvenir_effect') || [];
      const svTabs = [
        ['hero_main', '英雄核心池（' + heroMainSvs.length + '）'],
        ['hero_flex', '英雄弹性池（' + heroFlexSvs.length + '）'],
        ['all', '全部纪念品（' + allSvs.length + '）'],
      ];
      let svList = buildState.souvenirTab === 'hero_main'
        ? heroMainSvs
        : (buildState.souvenirTab === 'hero_flex' ? heroFlexSvs : allSvs);
      const svTokens = parseQueryTokens(buildState.souvenirQuery);
      if (svTokens.length) {
        svList = svList.filter((it) => svTokens.every((t) => it._hay.includes(t)));
      }
      const selectedSet = new Set(buildState.souvenirs || []);
      const page = pageLibrary(svList, JSON.stringify(['souvenir', heroName, buildState.souvenirTab, buildState.souvenirQuery]));
      const svRowsHtml = page.items.length
        ? page.items.map((sv) => {
            const picked = selectedSet.has(sv.id);
            const dispName = sv.locName || sv.name;
            const affCnt = (affixesBySouvenirId.get(sv.id) || []).length;
            return (
              '<div class="picker-row">' +
                '<div class="picker-row-left">' +
                  renderIconAsset(sv.icon, 'picker-row-img picker-row-img--sq', '', 34, 34) +
                  '<div class="picker-row-info">' +
                    '<button type="button" class="table-link-btn picker-row-name" data-inspect="' + esc(sv.id) + '">' + esc(dispName) + '</button>' +
                    '<span class="picker-row-sub">' +
                      (affCnt ? affCnt + ' 条词条 · ' : '') +
                      esc((sv.desc || '').slice(0, 44)) +
                    '</span>' +
                  '</div>' +
                '</div>' +
                '<button type="button" class="btn btn--quiet btn--compact" data-builder-' + (picked ? 'remove' : 'add') + '-souvenir="' + esc(sv.id) + '"' + (!picked && selectedSet.size >= 12 ? ' disabled' : '') + '>' +
                  (picked ? '已选 ×' : '添加') +
                '</button>' +
              '</div>'
            );
          }).join('')
        : '<p class="ledger-desc">无匹配纪念品。</p>';
      libBodyHtml =
        '<div class="lib-filters">' +
          '<div class="seg-group" role="group" aria-label="纪念品来源">' +
            svTabs.map(([val, lbl]) => (
              '<button type="button" class="seg-btn" data-builder-svtab="' + val + '" aria-pressed="' + (buildState.souvenirTab === val ? 'true' : 'false') + '">' + lbl + '</button>'
            )).join('') +
          '</div>' +
          '<input id="builder-souvenir-q" class="sidebar-mini-input" type="search" value="' + esc(buildState.souvenirQuery) + '" placeholder="筛选纪念品…">' +
        '</div>' +
        page.controls + '<div class="picker-scroll">' + svRowsHtml + '</div>';
    } else {
      const palTabs = [
        ['item_socket', '物品（5）'],
        ['hero_skill', '技能'],
        ['souvenir_affix', '纪念品'],
        ['event', '奇遇'],
        ['eldritch', '邪异'],
      ];

      let palItems = [];
      if (buildState.paletteTab === 'item_socket') {
        palItems = itemsByCat.get('item_socket') || [];
      } else if (buildState.paletteTab === 'hero_skill') {
        palItems = (itemsByCat.get('hero_skill') || []).filter((it) => it.hero === heroName);
      } else if (buildState.paletteTab === 'souvenir_affix') {
        const selectedSvSet = new Set(buildState.souvenirs || []);
        if (buildState.onlySelectedSouvenirAffixes && selectedSvSet.size > 0) {
          palItems = (itemsByCat.get('souvenir_affix') || []).filter((it) => it.ref && selectedSvSet.has(it.ref));
        } else {
          palItems = (itemsByCat.get('souvenir_affix') || []).filter((it) => isHeroInSouvenirAffixPool(it, heroName));
        }
      } else if (buildState.paletteTab === 'event') {
        palItems = itemsByCat.get('event') || [];
      } else {
        palItems = itemsByCat.get('eldritch') || [];
      }

      const palTokens = parseQueryTokens(buildState.paletteQuery);
      if (palTokens.length) {
        palItems = palItems.filter((it) => palTokens.every((t) => it._hay.includes(t)));
      }

      const page=pageLibrary(palItems,JSON.stringify(['affix',heroName,buildState.paletteTab,buildState.paletteQuery,buildState.onlySelectedSouvenirAffixes ? buildState.souvenirs : '']));
      const palListHtml = page.items.length
        ? page.items.map((it) => {
            const iconKey = (it.icons && it.icons[0]) || it.icon;
            const t = normalizeAffixTier(it, buildState.paletteTier);
            const tpl = AFFIX_TEMPLATES[it.id];
            let previewVal = '';
            if (tpl) {
              previewVal = tpl.statLabel + ' +' + getItemAffixBaseValue(it.id, t) + tpl.unit;
            } else if (it.attrs && it.attrs.length) {
              previewVal = it.attrs.slice(0, 2).map((a) => a[0] + ' ' + getAffixRowTierString(a, t)).join('，');
            } else if (it.desc) {
              previewVal = it.desc.slice(0, 42);
            }

            return (
              '<div class="picker-row">' +
                '<div class="picker-row-left">' +
                  renderIconAsset(iconKey, 'picker-row-img picker-row-img--sq', 'picker-row-img picker-row-img--sq', 34, 34) +
                  '<div class="picker-row-info">' +
                    '<span class="picker-row-name">' + esc(it.target ? it.target + ' - ' + it.name : it.name) + (it.dropDisabled ? '（常规掉落已禁用）' : '') + '</span>' +
                    '<span class="picker-row-sub">' + esc(previewVal) + '</span>' +
                  '</div>' +
                '</div>' +
                '<button type="button" class="btn btn--quiet btn--compact" data-quick-socket="' + esc(it.id) + '" data-quick-tier="' + t + '"' + (!activeSlot ? ' disabled' : '') + '>镶嵌</button>' +
              '</div>'
            );
          }).join('')
        : '<p class="ledger-desc">无匹配词条。</p>';

      libBodyHtml =
        '<div class="lib-filters">' +
          '<div class="seg-group" role="group" aria-label="强化品质">' +
            RARITY_TIERS.map((rt) => (
              '<button type="button" class="seg-btn" data-builder-ptier="' + rt.tier + '" aria-pressed="' + (buildState.paletteTier === rt.tier ? 'true' : 'false') + '">' +
                '<span class="tier-th-inner">' + renderTierCog(rt.tier) + rt.label + '</span>' +
              '</button>'
            )).join('') +
          '</div>' +
          '<div class="seg-group" role="group" aria-label="强化分类">' +
            palTabs.map(([val, lbl]) => (
              '<button type="button" class="seg-btn" data-builder-paltab="' + val + '" aria-pressed="' + (buildState.paletteTab === val ? 'true' : 'false') + '">' + lbl + '</button>'
            )).join('') +
          '</div>' +
          (buildState.paletteTab === 'souvenir_affix' && (buildState.souvenirs || []).length > 0
            ? '<button type="button" class="btn btn--quiet btn--compact" data-builder-sv-only="1" aria-pressed="' + (buildState.onlySelectedSouvenirAffixes ? 'true' : 'false') + '">' +
                (buildState.onlySelectedSouvenirAffixes ? '已筛选：仅已选纪念品词条' : '仅看已选纪念品词条') +
              '</button>'
            : '') +
          '<input id="builder-palette-q" class="sidebar-mini-input" type="search" value="' + esc(buildState.paletteQuery) + '" placeholder="筛选词条…">' +
        '</div>' +
        page.controls + '<div class="picker-scroll" id="builder-palette-list">' + palListHtml + '</div>';
    }

    const customTreeTotals = computeTreeTotals();
    const curTreeMode = normalizeTreeMode(buildState.treeMode);
    const svAffixCounts = new Map();
    buildState.slots.forEach((sl) => {
      if (!sl) return;
      (sl.sockets || []).forEach((s) => {
        if (!s) return;
        const it = itemById.get(s.id);
        if (it && it.cat === 'souvenir_affix' && it.ref) {
          svAffixCounts.set(it.ref, (svAffixCounts.get(it.ref) || 0) + 1);
        }
      });
    });
    const selectedSouvenirChips = (buildState.souvenirs || []).map((sid) => {
      const sv = itemById.get(sid);
      if (!sv) return '';
      const cnt = svAffixCounts.get(sid) || 0;
      const dispName = sv.locName || sv.name;
      return (
        '<span class="builder-sv-chip">' +
          '<button type="button" class="builder-sv-chip-main" data-inspect="' + esc(sv.id) + '" title="查看纪念品详情">' +
            renderIconAsset(sv.icon, '', '', 22, 22) +
            '<span>' + esc(dispName) + '</span>' +
            (cnt > 0 ? '<span class="builder-sv-badge">×' + cnt + '</span>' : '') +
          '</button>' +
          '<button type="button" class="builder-sv-chip-filter" data-builder-focus-souvenir="' + esc(sv.id) + '" title="在强化库筛选该纪念品词条">词条</button>' +
          '<button type="button" class="builder-sv-chip-del" data-builder-remove-souvenir="' + esc(sv.id) + '" aria-label="移除' + esc(dispName) + '">×</button>' +
        '</span>'
      );
    }).join('');

    const blessingCogMini = UI_ICONS.blessingCog && ASSETS[UI_ICONS.blessingCog]
      ? '<img class="dc-inline-badge" src="' + ASSETS[UI_ICONS.blessingCog] + '" width="18" height="18" alt="" decoding="async">'
      : '';

    const enhancementsBarHtml =
      '<section class="builder-souvenir-strip" aria-label="纪念品与永久升级">' +
        '<div class="builder-sv-row">' +
          '<span class="builder-sv-title">纪念品（' + (buildState.souvenirs || []).length + '/12）</span>' +
          '<div class="builder-sv-chips">' +
            selectedSouvenirChips +
            '<button type="button" class="btn btn--quiet btn--compact" data-builder-open-souvenir="1">+ 选择纪念品</button>' +
          '</div>' +
        '</div>' +
        '<div class="builder-tree-row">' +
          '<span class="builder-sv-title">' + blessingCogMini + '永久升级</span>' +
          '<div class="seg-group" role="group" aria-label="Build 计入永久升级">' +
            '<button type="button" class="seg-btn" data-builder-tree-mode="off" aria-pressed="' + (curTreeMode === 'off' ? 'true' : 'false') + '">不计入</button>' +
            '<button type="button" class="seg-btn" data-builder-tree-mode="custom" aria-pressed="' + (curTreeMode === 'custom' ? 'true' : 'false') + '">当前升级树（' + customTreeTotals.spent + '点）</button>' +
            '<button type="button" class="seg-btn" data-builder-tree-mode="full" aria-pressed="' + (curTreeMode === 'full' ? 'true' : 'false') + '">满级升级树（' + TOTAL_TREE_COST + '点）</button>' +
          '</div>' +
          '<button type="button" class="btn btn--quiet btn--compact" data-jump-cat="blessing">编辑升级树</button>' +
        '</div>' +
        (totals.missingBlessings.length ? '<p class="status-banner" role="status">永久升级资料不完整，未计入：' +
          esc([...new Set(totals.missingBlessings)].join('、')) + '。已保留你的升级选择和配装。</p>' : '') +
      '</section>';

    const mPane = buildState.mobilePane || 'tooltip';

    dom.viewRoot.innerHTML =
      '<div class="builder-studio">' +
        '<header class="builder-bar">' +
          '<div class="builder-bar-left">' +
            '<h1 class="builder-bar-title">自组Build</h1>' +
            '<div class="builder-jumps" role="group" aria-label="定位Build区域"><button type="button" data-jump-build-area="hud"><span class="jump-long">英雄</span>面板</button>'+
              '<button type="button" data-jump-build-area="edit">装备<span class="jump-long">编辑</span> <span class="inv-cap-badge' + (isFull ? ' is-full' : '') + '">' + equippedCount + '/' + MAX_BUILD_SLOTS + '</span></button></div>' +
            '<button type="button" class="btn btn--primary btn--compact" data-open-share="builder" aria-haspopup="dialog">分享Build</button>' +
          '</div>' +
          '<div class="builder-bar-actions">' +
            '<button type="button" class="btn btn--quiet btn--compact" data-builder-toggle-library="' + (buildState.showLibraryPane ? '0' : '1') + '" aria-pressed="' + (buildState.showLibraryPane ? 'true' : 'false') + '">Build库（' + savedBuilds.length + '）</button>' +
            '<button type="button" class="btn btn--quiet btn--compact" id="builder-quick-save-btn">保存Build</button>' +
            '<button type="button" class="btn btn--quiet btn--compact" data-builder-toggle-totals="' + (buildState.showTotalsPane ? '0' : '1') + '" aria-pressed="' + (buildState.showTotalsPane ? 'true' : 'false') + '">六格汇总</button>' +
            '<button type="button" class="btn btn--quiet btn--compact" id="builder-preset-daedalus">示例</button>' +
            '<button type="button" class="btn btn--quiet btn--compact" id="builder-clear-btn">清空</button>' +
          '</div>' +
        '</header><div class="builder-workarea" role="region" aria-label="Build工作区" tabindex="0">' +

        renderHeroHud(heroByName.get(heroName), buildState.level, totals, renderGearLedger(totals, true)) +
        (buildState.showLibraryPane ? renderBuilderLibraryHtml() : '') +

        (buildNotice
          ? '<div class="status-banner" role="status"><span>' + esc(buildNotice) + '</span><span class="view-header-tools">' +
              (pendingUndoBuildDraft
                ? '<button type="button" class="btn btn--quiet btn--compact" id="builder-undo-import">恢复原草稿</button>'
                : '') +
              '<button type="button" class="btn btn--quiet btn--compact" id="builder-dismiss-notice">关闭</button>' +
            '</span></div>'
          : '') +

        '<section class="inv-strip" id="builder-inv-strip" aria-label="六格装备栏">' + invSlotsHtml + '</section>' +
        enhancementsBarHtml +

        '<div class="builder-mobile-tabs">' +
          '<div class="seg-group" role="group" aria-label="切换Build区域">' +
            '<button type="button" class="seg-btn" data-builder-mpane="tooltip" aria-pressed="' + (mPane === 'tooltip' ? 'true' : 'false') + '">装备面板</button>' +
            '<button type="button" class="seg-btn" data-builder-mpane="sockets" aria-pressed="' + (mPane === 'sockets' ? 'true' : 'false') + '">强化（' + filledSocketCount + '/' + (activeSlot ? activeSlot.maxSockets : 0) + '）</button>' +
            '<button type="button" class="seg-btn" data-builder-mpane="library" aria-pressed="' + (mPane === 'library' ? 'true' : 'false') + '">' + (buildState.libMode === 'equip' ? '装备库' : (buildState.libMode === 'souvenir' ? '纪念品库' : '强化库')) + '</button>' +
          '</div>' +
        '</div>' +

        '<section class="builder-panes" aria-label="Build编辑区">' +
          '<div class="builder-pane builder-pane--tooltip' + (mPane === 'tooltip' ? ' is-mobile-active' : '') + '">' +
            paneTooltipHtml +
          '</div>' +
          '<div class="builder-pane builder-pane--sockets' + (mPane === 'sockets' ? ' is-mobile-active' : '') + '">' +
            paneSocketsHtml +
          '</div>' +
          '<div class="builder-pane builder-pane--library' + (mPane === 'library' ? ' is-mobile-active' : '') + '">' +
            '<div class="lib-head-row">' +
              '<div class="seg-group" role="group" aria-label="切换强化库、装备库或纪念品库">' +
                '<button type="button" class="seg-btn" data-builder-libmode="affix" aria-pressed="' + (buildState.libMode === 'affix' ? 'true' : 'false') + '">强化库</button>' +
                '<button type="button" class="seg-btn" data-builder-libmode="equip" aria-pressed="' + (buildState.libMode === 'equip' ? 'true' : 'false') + '">装备库</button>' +
                '<button type="button" class="seg-btn" data-builder-libmode="souvenir" aria-pressed="' + (buildState.libMode === 'souvenir' ? 'true' : 'false') + '">纪念品库</button>' +
              '</div>' +
              '<span class="section-meta">' + (buildState.libMode === 'affix' ? '槽位 ' + (buildState.activeSlot + 1) : esc(heroName) + ' 物品池') + '</span>' +
            '</div>' +
            libBodyHtml +
          '</div>' +
        '</section>' +
      '</div></div>';

    bindBuilderEvents(totals);
    if (scrollY) dom.viewRoot.querySelector('.builder-workarea').scrollTop=scrollY;
  }

  function bindBuilderEvents(totals) {
    dom.viewRoot.querySelectorAll('[data-jump-build-area]').forEach(b=>b.addEventListener('click',()=>jumpInBuilder(b.dataset.jumpBuildArea==='hud'?'.hero-hud':'.inv-strip')));
    dom.viewRoot.querySelectorAll('[data-lib-page]').forEach(b=>b.addEventListener('click',()=>{
      libraryPage+=Number(b.dataset.libPage);
      renderBuilderView();
      const nav=dom.viewRoot.querySelector('.lib-pages');
      (nav?.querySelector('[data-lib-page="'+b.dataset.libPage+'"]:not(:disabled)') || nav?.querySelector('button:not(:disabled)'))?.focus({preventScroll:true});
    }));
    bindHeroDetailSheet(heroByName.get(buildState.hero),totals);
    const extra = dom.viewRoot.querySelector('.gear-extra');
    extra?.addEventListener('toggle', () => { if (extra.isConnected) expandGearSources = extra.open; });
    const heroSel = document.getElementById('builder-hero-select');
    if (heroSel) {
      heroSel.addEventListener('change', () => {
        buildState.hero = heroSel.value;
        saveBuildState();
        renderBuilderView();
        document.getElementById('builder-hero-select').focus({ preventScroll: true });
      });
    }
    bindLevelPreview(heroByName.get(buildState.hero), totals, (level, commit) => {
      buildState.level = level;
      if (commit) saveBuildState();
    });

    const presetBtn = document.getElementById('builder-preset-daedalus');
    const presetEmpty = document.getElementById('builder-demo-preset-empty');
    const applyPreset = () => {
      const def = createDefaultShowcaseBuild();
      buildState.slots = def.slots;
      buildState.activeSlot = 0;
      buildState.targetSocket = null;
      buildState.showTotalsPane = false;
      pendingUndoBuildDraft = null;
      buildNotice = '';
      saveBuildState();
      renderBuilderView();
    };
    if (presetBtn) presetBtn.addEventListener('click', applyPreset);
    if (presetEmpty) presetEmpty.addEventListener('click', applyPreset);

    const clearBtn = document.getElementById('builder-clear-btn');
    if (clearBtn) {
      clearBtn.addEventListener('click', () => {
        buildState.slots = [null, null, null, null, null, null];
        buildState.souvenirs = [];
        buildState.treeMode = 'off';
        buildState.activeSlot = 0;
        buildState.targetSocket = null;
        buildState.libMode = 'equip';
        buildState.showTotalsPane = false;
        pendingUndoBuildDraft = null;
        buildNotice = '';
        saveBuildState();
        renderBuilderView();
      });
    }

    const quickSaveBtn = document.getElementById('builder-quick-save-btn');
    if (quickSaveBtn) {
      quickSaveBtn.addEventListener('click', () => {
        saveCurrentToLibrary();
        renderBuilderView();
      });
    }

    const nameInput = document.getElementById('builder-name-input');
    if (nameInput) {
      nameInput.addEventListener('input', () => { buildState.buildName = nameInput.value; });
      nameInput.addEventListener('keydown', (e) => {
        if (e.key === 'Enter') {
          e.preventDefault();
          saveCurrentToLibrary(nameInput.value);
          renderBuilderView();
        }
      });
    }

    const saveCurBtn = document.getElementById('builder-save-cur-btn');
    if (saveCurBtn) {
      saveCurBtn.addEventListener('click', () => {
        saveCurrentToLibrary(nameInput ? nameInput.value : buildState.buildName);
        renderBuilderView();
      });
    }

    const saveAsBtn = document.getElementById('builder-save-as-btn');
    if (saveAsBtn) {
      saveAsBtn.addEventListener('click', () => {
        buildState.activeBuildId = null;
        saveCurrentToLibrary(nameInput ? nameInput.value : buildState.buildName);
        renderBuilderView();
      });
    }

    const undoImportBtn = document.getElementById('builder-undo-import');
    if (undoImportBtn) {
      undoImportBtn.addEventListener('click', () => {
        if (restoreBuildDraft(pendingUndoBuildDraft)) renderBuilderView();
      });
    }

    const dismissBtn = document.getElementById('builder-dismiss-notice');
    if (dismissBtn) {
      dismissBtn.addEventListener('click', () => {
        pendingUndoBuildDraft = null;
        buildNotice = '';
        renderBuilderView();
      });
    }

    const pkInput = document.getElementById('builder-picker-q');
    if (pkInput) {
      pkInput.addEventListener('input', () => {
        const pos = pkInput.selectionStart;
        buildState.pickerQuery = pkInput.value;
        renderBuilderView();
        const refocused = document.getElementById('builder-picker-q');
        if (refocused) {
          refocused.focus();
          if (pos != null) refocused.setSelectionRange(pos, pos);
        }
      });
    }

    const palInput = document.getElementById('builder-palette-q');
    if (palInput) {
      palInput.addEventListener('input', () => {
        const pos = palInput.selectionStart;
        buildState.paletteQuery = palInput.value;
        renderBuilderView();
        const refocused = document.getElementById('builder-palette-q');
        if (refocused) {
          refocused.focus();
          if (pos != null) refocused.setSelectionRange(pos, pos);
        }
      });
    }

    const svInput = document.getElementById('builder-souvenir-q');
    if (svInput) {
      svInput.addEventListener('input', () => {
        const pos = svInput.selectionStart;
        buildState.souvenirQuery = svInput.value;
        renderBuilderView();
        const refocused = document.getElementById('builder-souvenir-q');
        if (refocused) {
          refocused.focus();
          if (pos != null) refocused.setSelectionRange(pos, pos);
        }
      });
    }
  }

  // ==================== ALL / BLESSING TREE / CATEGORY / DETAILS ====================

  function scoreEquipSearch(eq, tokens) {
    const nameL = (eq.name || '').toLowerCase();
    const enL = (eq.en || '').toLowerCase();
    const pyToks = (eq.py || '').toLowerCase().split(/\s+/).filter(Boolean);
    let score = 0;
    for (const t of tokens) {
      if (nameL === t || enL === t || pyToks.includes(t)) score += 40;
      else if (nameL.includes(t) || enL.includes(t)) score += 20;
      else if (pyToks.some((p) => p.startsWith(t))) score += 14;
      else score += 2;
    }
    return score;
  }

  function renderAllView() {
    const tokens = parseQueryTokens(state.q);
    const base = state.allCat === 'all' ? DATA.items : (itemsByCat.get(state.allCat) || []);
    const matched = filterItems(base, tokens);

    // Unified site-wide grouped results when searching from top bar
    let crossGroupsHtml = '';
    let crossMatchCount = 0;
    if (tokens.length > 0 && state.allCat === 'all') {
      const mHeroes = DATA.heroes.filter((h) => {
        const hay = (h.name + ' ' + (h.py || '') + ' ' + (h.skills || []).join(' ')).toLowerCase();
        return tokens.every((t) => hay.includes(t));
      });
      const mEquip = EQUIPMENT
        .filter((eq) => tokens.every((t) => eq._hay.includes(t)))
        .sort((a, b) => (scoreEquipSearch(b, tokens) - scoreEquipSearch(a, tokens)) || (b.cost - a.cost));
      const mBosses = BOSSES.filter((b) => tokens.every((t) => b._hay.includes(t)));
      const mStages = STAGES.filter((s) => tokens.every((t) => s._hay.includes(t)));
      const mBonus = BONUS_ROUNDS.filter((br) => tokens.every((t) => br._hay.includes(t)));
      const mNpcs = (INTERMISSION.airlockNpcs || []).concat(INTERMISSION.vipNpcs || []).filter((n) => tokens.every((t) => n._hay.includes(t)));
      const mUnits = Object.values(ENEMY_UNITS).filter((u) => tokens.every((t) => u._hay.includes(t)));
      const mAchs = ACHIEVEMENTS.filter((a) => tokens.every((t) => a._hay.includes(t)));

      const groupBlocks = [];
      if (mHeroes.length) {
        crossMatchCount += mHeroes.length;
        groupBlocks.push(
          '<div class="global-search-group">' +
            '<div class="global-search-group-head"><h2>英雄专题</h2><span class="section-meta">' + mHeroes.length + ' 名</span></div>' +
            '<div class="ledger-chips">' +
              mHeroes.slice(0, 12).map((h) => (
                '<button type="button" class="jump-chip jump-chip--hero" data-jump-hero="' + esc(h.name) + '">' +
                  renderHeroAvatar(h.name, 'hero-avatar-chip', 22, 13) +
                  '<span>' + highlightText(h.name, tokens) + '</span>' +
                '</button>'
              )).join('') +
            '</div>' +
          '</div>'
        );
      }

      if (mEquip.length) {
        crossMatchCount += mEquip.length;
        groupBlocks.push(
          '<div class="global-search-group">' +
            '<div class="global-search-group-head"><h2>装备与配方</h2><span class="section-meta">' + mEquip.length + ' 件</span></div>' +
            '<div class="global-search-grid">' +
              mEquip.slice(0, 12).map((eq) => (
                '<button type="button" class="pool-item-btn" data-inspect-equip="' + esc(eq.key) + '">' +
                  renderIconAsset(eq.icon, '', '', 40, 29) +
                  '<span class="pool-item-meta">' +
                    '<span class="pool-item-name">' + highlightText(eq.name, tokens) + '</span>' +
                    '<span class="recipe-node-cost">' + esc(EQUIP_KIND_LABELS[eq.kind] || '') + (eq.isLto ? ' / 限时特惠' : '') + (eq.cost ? ' / ' + (referencePrice(eq) ? '配置标价 ' : '') + formatNumber(eq.cost) + ' 金' : '') + '</span>' +
                  '</span>' +
                '</button>'
              )).join('') +
            '</div>' +
          '</div>'
        );
      }

      const encCount = mBosses.length + mStages.length + mBonus.length + mNpcs.length;
      if (encCount > 0) {
        crossMatchCount += encCount;
        const encCards = []
          .concat(mStages.slice(0, 10).map((s) => (
            '<button type="button" class="relation-btn" data-jump-encounter="stages:' + esc(s.name) + ':' + (s.archived ? '1' : '0') + '">' +
              '<span class="relation-btn-head">' +
                '<span class="relation-btn-title">' + highlightText(s.name, tokens) + '</span>' +
                '<span class="relation-btn-meta">普通关卡 / ' + esc(s.roundName) + '</span>' +
              '</span>' +
              '<span class="relation-btn-desc">' + esc(s.faction) + (s.duration ? ' / ' + s.duration + ' 秒' : '') + (s.archived ? ' / 未入轮换' : '') + '</span>' +
            '</button>'
          )))
          .concat(mBosses.slice(0, 8).map((b) => (
            '<button type="button" class="relation-btn" data-jump-encounter="bosses:' + esc(b.name) + ':' + (b.archived ? '1' : '0') + '">' +
              '<span class="relation-btn-head">' +
                '<span class="relation-btn-title">' + highlightText(b.name + '（' + b.bossName + '）', tokens) + '</span>' +
                '<span class="relation-btn-meta">首领关卡 / ' + esc(b.roundName) + '</span>' +
              '</span>' +
              '<span class="relation-btn-desc">' + esc(b.faction) + (b.archived ? ' / 未入轮换' : '') + '</span>' +
            '</button>'
          )))
          .concat(mBonus.slice(0, 6).map((br) => (
            '<button type="button" class="relation-btn" data-jump-encounter="bonus:' + esc(br.name) + ':' + (br.archived ? '1' : '0') + '">' +
              '<span class="relation-btn-head">' +
                '<span class="relation-btn-title">' + highlightText(br.name, tokens) + '</span>' +
                '<span class="relation-btn-meta">奖励关卡 / ' + esc(br.roundName) + '</span>' +
              '</span>' +
              '<span class="relation-btn-desc">' + (br.duration ? br.duration + ' 秒' : '杂耍表演') + (br.archived ? ' / 未入轮换' : '') + '</span>' +
            '</button>'
          )))
          .concat(mNpcs.slice(0, 8).map((n) => (
            '<button type="button" class="relation-btn" data-jump-encounter="intermission:' + esc(n.name) + ':0">' +
              '<span class="relation-btn-head">' +
                '<span class="relation-btn-title">' + highlightText(n.name, tokens) + '</span>' +
                '<span class="relation-btn-meta">关底事件 / ' + esc(n.categoryLabel || '营救 VIP') + '</span>' +
              '</span>' +
              '<span class="relation-btn-desc">' + esc(n.roundsText || n.role || '') + '</span>' +
            '</button>'
          )));

        groupBlocks.push(
          '<div class="global-search-group">' +
            '<div class="global-search-group-head"><h2>关卡、首领与后台 NPC</h2><span class="section-meta">' + encCount + ' 项</span></div>' +
            '<div class="global-search-grid">' + encCards.join('') + '</div>' +
          '</div>'
        );
      }

      if (mUnits.length) {
        crossMatchCount += mUnits.length;
        groupBlocks.push(
          '<div class="global-search-group">' +
            '<div class="global-search-group-head"><h2>怪物单位</h2><span class="section-meta">' + mUnits.length + ' 种</span></div>' +
            '<div class="ledger-chips">' +
              mUnits.slice(0, 12).map((u) => (
                '<button type="button" class="jump-chip" data-inspect-unit="' + esc(u.key) + '">' +
                  highlightText(u.name, tokens) + '（' + esc(u.role) + '）' +
                '</button>'
              )).join('') +
            '</div>' +
          '</div>'
        );
      }

      if (mAchs.length) {
        crossMatchCount += mAchs.length;
        groupBlocks.push(
          '<div class="global-search-group">' +
            '<div class="global-search-group-head"><h2>成就</h2><span class="section-meta">' + mAchs.length + ' 项</span></div>' +
            '<div class="global-search-grid">' +
              mAchs.slice(0, 6).map((a) => (
                '<button type="button" class="relation-btn" data-jump-ach-search="' + esc(a.desc) + '">' +
                  '<span class="relation-btn-head">' +
                    '<span class="relation-btn-title">' + highlightText(a.desc, tokens) + '</span>' +
                    '<span class="relation-btn-meta">#' + a.id + '</span>' +
                  '</span>' +
                '</button>'
              )).join('') +
            '</div>' +
          '</div>'
        );
      }

      const mHidden = searchHiddenMechanics(tokens);
      if (mHidden.length) {
        crossMatchCount += mHidden.length;
        groupBlocks.push(
          '<div class="global-search-group">' +
            '<div class="global-search-group-head"><h2>隐藏机制</h2><span class="section-meta">' + mHidden.length + ' 项</span></div>' +
            '<div class="global-search-grid">' +
              mHidden.map((h) => (
                '<button type="button" class="relation-btn" data-jump-hm-cat="' + esc(h.sectionId) + '">' +
                  '<span class="relation-btn-head">' +
                    '<span class="relation-btn-title">' + highlightText(h.cardTitle, tokens) + '</span>' +
                    '<span class="relation-btn-meta">' + esc(h.sectionTitle) + '</span>' +
                  '</span>' +
                  '<span class="relation-btn-desc">' + highlightText(h.summary, tokens) + '</span>' +
                '</button>'
              )).join('') +
            '</div>' +
          '</div>'
        );
      }

      if (groupBlocks.length) {
        crossGroupsHtml = '<section class="global-search-groups" aria-label="全站匹配结果">' + groupBlocks.join('') + '</section>';
      }
    }

    const totalFound = matched.length + crossMatchCount;
    const catPillsHtml =
      '<button type="button" class="seg-btn" data-all-cat="all" aria-pressed="' + (state.allCat === 'all' ? 'true' : 'false') + '">全部（' + DATA.items.length + '）</button>' +
      DATA.categories.map((c) => (
        '<button type="button" class="seg-btn" data-all-cat="' + esc(c.id) + '" aria-pressed="' + (state.allCat === c.id ? 'true' : 'false') + '">' +
          esc(c.name) + '（' + c.count + '）' +
        '</button>'
      )).join('');

    const subText = tokens.length > 0 && state.allCat === 'all'
      ? '全站匹配 ' + formatNumber(totalFound) + ' 项（图鉴条目 ' + formatNumber(matched.length) + ' / ' + formatNumber(DATA.items.length) + ' 条）'
      : '匹配 ' + formatNumber(matched.length) + ' / ' + formatNumber(DATA.items.length) + ' 条';

    dom.viewRoot.innerHTML =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            '<h1>全部图鉴条目</h1>' +
            '<span class="view-subtitle">' + subText + '</span>' +
          '</div>' +
        '</div>' +
        '<div class="filter-bar">' +
          '<div class="seg-group" role="group" aria-label="按分类筛选">' + catPillsHtml + '</div>' +
          renderTierFocusControl() +
        '</div>' +
      '</section>' +
      crossGroupsHtml +
      (matched.length
        ? (crossGroupsHtml ? '<div class="section-head"><h2>图鉴条目匹配（' + formatNumber(matched.length) + ' 条）</h2></div>' : '') +
          '<div class="ledger-list" id="chunked-list"></div><div class="load-more-bar" id="chunked-footer"></div>'
        : (crossMatchCount > 0
          ? '<p class="section-meta">图鉴条目列表中无直接匹配项，上方已列出全站匹配结果。</p>'
          : renderEmptyState(
              '未找到匹配结果',
              '全站范围内没有符合当前关键词的内容。',
              '重置筛选',
              'data-reset-all="1"'
            )));

    if (matched.length) {
      mountChunkedList(
        document.getElementById('chunked-list'),
        document.getElementById('chunked-footer'),
        matched,
        (it) => renderLedgerRow(it, tokens, { showCatBadge: state.allCat === 'all' })
      );
    }
  }

  function computeTreeTotals() {
    let spent = 0;
    let unlockedCount = 0;
    const groupedEffects = new Map();

    BLESSING_TREE.tracks.forEach((tr) => {
      const depth = treeDepth[tr.id] || 0;
      for (let i = 0; i < depth && i < tr.nodes.length; i++) {
        const node = tr.nodes[i];
        if (!node) continue;
        spent += Number(node.cost) || 0;
        unlockedCount += 1;
        const it = itemById.get(node.itemId);
        if (it) {
          const prev = groupedEffects.get(it.name) || { count: 0, descs: [] };
          prev.count += 1;
          prev.descs.push(it.desc === ICU_LUCKY_RAW ? '更多运气' : it.desc);
          groupedEffects.set(it.name, prev);
        }
      }
    });
    return { spent, unlockedCount, groupedEffects };
  }

  function renderBlessingDetailCardHtml(itemId) {
    const it = itemById.get(itemId);
    const meta = blessingNodeByItemId.get(itemId);
    if (!it || !meta) return '';
    const depth = treeDepth[meta.trackId] || 0;
    const isUnlocked = meta.col < depth;
    const statusText = isUnlocked ? '已解锁' : (meta.col === depth ? '可解锁' : '需先解锁前置节点');
    const descText = it.desc === ICU_LUCKY_RAW ? ICU_LUCKY_READABLE : it.desc;

    return (
      '<div class="blessing-detail-icon">' +
        renderIconAsset(meta.icon, '', '', 34, 34) +
      '</div>' +
      '<div class="blessing-detail-info">' +
        '<div class="blessing-detail-head">' +
          '<h2 class="blessing-detail-title">' + esc(it.name) + '</h2>' +
          '<span class="blessing-detail-meta">点数消耗：' + meta.cost + '</span>' +
          '<span class="tag-static">分支：' + esc(meta.trackName) + ' 第 ' + (meta.col + 1) + ' 阶</span>' +
          '<span class="tag-static">' + statusText + '</span>' +
        '</div>' +
        '<p class="ledger-desc">' + esc(descText) + '</p>' +
      '</div>' +
      '<div class="view-header-tools">' +
        '<button type="button" class="btn" data-tree-toggle="' + esc(meta.trackId) + ':' + meta.col + '">' +
          (isUnlocked ? '取消此阶及后续' : '解锁至此节点') +
        '</button>' +
        '<button type="button" class="btn btn--quiet" data-inspect="' + esc(it.id) + '">条目详情</button>' +
      '</div>'
    );
  }

  function renderBlessingTreeView(headerHtml, tokens) {
    const { spent, unlockedCount, groupedEffects } = computeTreeTotals();
    const hasSearch = tokens.length > 0;
    let searchHitCount = 0;

    const tracksHtml = BLESSING_TREE.tracks.map((tr) => {
      const depth = treeDepth[tr.id] || 0;
      const trackSpent = tr.nodes.slice(0, depth).reduce((acc, n) => acc + n.cost, 0);

      const slotsHtml = tr.nodes.map((node) => {
        const it = itemById.get(node.itemId);
        const isUnlocked = node.col < depth;
        const isAvail = node.col === depth;
        const isActive = activeBlessingItemId === node.itemId;
        const isHit = hasSearch && it && tokens.every((t) => it._hay.includes(t));
        if (isHit) searchHitCount += 1;

        const slotCls = ['blessing-slot'];
        if (isUnlocked) slotCls.push('is-unlocked-slot');
        else if (isAvail) slotCls.push('is-avail-slot');
        if (node.col > 0) {
          if (node.col < depth) slotCls.push('edge-lit');
          else if (node.col === depth) slotCls.push('edge-avail');
        }

        const btnCls = ['blessing-node-btn'];
        if (node.size >= 8) btnCls.push('is-cap');
        else if (node.size >= 5.5) btnCls.push('is-mid');
        if (isUnlocked) btnCls.push('is-unlocked');
        else if (isAvail) btnCls.push('is-available');
        if (isActive) btnCls.push('is-active');
        if (hasSearch) btnCls.push(isHit ? 'is-search-hit' : 'is-dimmed');

        const iconHtml = renderIconAsset(node.icon, 'blessing-node-img', 'blessing-node-svg', 26, 26);
        const BLESSING_SHORT_NAMES = {
          '初始强化升级': '初始升级',
          '额外最大生命数': '最大生命',
          '强力攻击速度': '强力攻速',
          '冷却时间减少': '冷却缩减',
          '额外限时优惠': '额外特惠',
          '额外商店栏位': '商店栏位',
        };
        const fullName = it ? it.name : '';
        const shortName = BLESSING_SHORT_NAMES[fullName] || fullName;
        const tipText = fullName + (it && it.desc ? ' — ' + it.desc : '') + '（消耗 ' + node.cost + ' 点）';

        return (
          '<div class="' + slotCls.join(' ') + '">' +
            '<div class="blessing-node-stage">' +
              '<button type="button" class="' + btnCls.join(' ') + '" ' +
                'data-tree-node="' + esc(node.itemId) + '" ' +
                'data-tree-track="' + esc(tr.id) + '" ' +
                'data-tree-col="' + node.col + '" ' +
                'aria-pressed="' + (isUnlocked ? 'true' : 'false') + '" ' +
                'title="' + esc(tipText) + '" ' +
                'aria-label="' + esc(tr.name + ' 第' + (node.col + 1) + '阶 ' + fullName + '，消耗' + node.cost + '点') + '">' +
                iconHtml +
              '</button>' +
            '</div>' +
            '<span class="blessing-node-label">' + esc(shortName) + '</span>' +
            '<span class="blessing-node-cost">' + node.cost + '</span>' +
          '</div>'
        );
      }).join('');

      return (
        '<div class="blessing-track">' +
          '<div class="blessing-track-label">' +
            '<span class="blessing-track-name">' + esc(tr.name) + '</span>' +
            '<span class="blessing-track-pts">' + trackSpent + ' / ' + tr.totalCost + '</span>' +
          '</div>' +
          '<div class="blessing-nodes-rail">' + slotsHtml + '</div>' +
        '</div>'
      );
    }).join('');

    const summaryChips = Array.from(groupedEffects.entries()).map(([name, info]) => (
      '<span class="scalar-item">' +
        '<span class="scalar-key">' + esc(name) + '</span>' +
        '<span class="scalar-val">' + (info.count > 1 ? '×' + info.count : '已激活') + '</span>' +
      '</span>'
    )).join('');

    const cogImg = (UI_ICONS.cogs && ASSETS[UI_ICONS.cogs])
      ? '<img class="blessing-cog-img" src="' + ASSETS[UI_ICONS.cogs] + '" width="24" height="24" alt="" decoding="async">'
      : (UI_ICONS.blessingCog && ASSETS[UI_ICONS.blessingCog]
        ? '<img class="blessing-cog-img" src="' + ASSETS[UI_ICONS.blessingCog] + '" width="26" height="26" alt="" decoding="async">'
        : '');
    const cogliacciHtml = UI_ICONS.cogliacciFigure && ASSETS[UI_ICONS.cogliacciFigure]
      ? '<div class="blessing-cogliacci-art" aria-hidden="true">' +
          '<img src="' + ASSETS[UI_ICONS.cogliacciFigure] + '" width="317" height="360" alt="" decoding="async">' +
        '</div>'
      : '';

    dom.viewRoot.innerHTML =
      headerHtml +
      '<div class="blessing-tree-wrap">' +
        (hasSearch
          ? '<div class="status-banner"><span>技能树中共有 ' + searchHitCount + ' 个节点命中“' + esc(state.q.trim()) + '”（高亮显示）。</span><button type="button" class="btn btn--quiet" data-clear-search="1">清空搜索</button></div>'
          : '') +
        '<div class="blessing-detail-card" id="blessing-detail-card">' +
          renderBlessingDetailCardHtml(activeBlessingItemId) +
        '</div>' +
        '<div class="enc-callout">' +
          '节点消耗<strong>升级点数</strong>（满树共 ' + TOTAL_TREE_COST + ' 点）；' +
          '局内获得的<strong>齿轮</strong>用于解锁英雄或提升升级点数上限（初始 ' + (BLESSING_TREE.baseLevelCost || 0) + ' 齿轮，每点递增 ' + (BLESSING_TREE.costPerLevel || 0) + ' 齿轮）。' +
        '</div>' +
        '<p class="blessing-mobile-hint">可左右滑动查看全部 8 阶节点</p>' +
        '<div class="blessing-stage-wrap' + (cogliacciHtml ? ' has-cogliacci' : '') + '">' +
          '<section class="blessing-tree-board" id="blessing-tree-board" aria-label="永久升级 8 路技能树">' +
            tracksHtml +
          '</section>' +
          cogliacciHtml +
        '</div>' +
        '<div class="blessing-sim-bar">' +
          '<div class="blessing-pts-display">' +
            cogImg +
            '<span>模拟消耗升级点数</span>' +
            '<span class="blessing-pts-num">' + spent + ' / ' + TOTAL_TREE_COST + '</span>' +
            '<span class="section-meta">已模拟点亮 ' + unlockedCount + ' / 64</span>' +
          '</div>' +
          '<div class="view-header-tools">' +
            '<button type="button" class="btn btn--quiet" data-nav="hidden-mechanics">比较升级收益</button>' +
            '<button type="button" class="btn btn--quiet" id="tree-unlock-all-btn"' + (unlockedCount === 64 ? ' disabled' : '') + '>全部解锁</button>' +
            '<button type="button" class="btn" id="tree-reset-btn"' + (unlockedCount === 0 ? ' disabled' : '') + '>重置点数</button>' +
          '</div>' +
        '</div>' +
        (summaryChips
          ? '<div class="content-section"><h2 class="nav-section-title">已解锁加成汇总</h2><div class="blessing-summary-list">' + summaryChips + '</div></div>'
          : '') +
      '</div>';

    const board = document.getElementById('blessing-tree-board');
    const detailCard = document.getElementById('blessing-detail-card');
    if (board && detailCard) {
      const previewNode = (btn) => {
        const id = btn.getAttribute('data-tree-node');
        if (!id || id === activeBlessingItemId) return;
        activeBlessingItemId = id;
        board.querySelectorAll('.blessing-node-btn.is-active').forEach((b) => b.classList.remove('is-active'));
        btn.classList.add('is-active');
        detailCard.innerHTML = renderBlessingDetailCardHtml(id);
      };
      board.addEventListener('pointerover', (e) => {
        const btn = e.target.closest('[data-tree-node]');
        if (btn) previewNode(btn);
      });
      board.addEventListener('focusin', (e) => {
        const btn = e.target.closest('[data-tree-node]');
        if (btn) previewNode(btn);
      });
      let pressTimer = 0;
      let suppressClick = false;
      board.addEventListener('touchstart', (e) => {
        const btn = e.target.closest('[data-tree-node]');
        if (!btn) return;
        clearTimeout(pressTimer);
        suppressClick = false;
        pressTimer = setTimeout(() => {
          previewNode(btn);
          suppressClick = true;
        }, 380);
      }, { passive: true });
      const cancelPress = () => clearTimeout(pressTimer);
      board.addEventListener('touchmove', cancelPress, { passive: true });
      board.addEventListener('touchend', cancelPress, { passive: true });
      board.addEventListener('touchcancel', cancelPress, { passive: true });
      board.addEventListener('click', (e) => {
        if (suppressClick) {
          suppressClick = false;
          e.preventDefault();
          e.stopPropagation();
        }
      }, true);
    }

    const resetBtn = document.getElementById('tree-reset-btn');
    if (resetBtn) {
      resetBtn.addEventListener('click', () => {
        BLESSING_TREE.tracks.forEach((tr) => { treeDepth[tr.id] = 0; });
        saveTreeDepth();
        renderApp();
      });
    }
    const allBtn = document.getElementById('tree-unlock-all-btn');
    if (allBtn) {
      allBtn.addEventListener('click', () => {
        BLESSING_TREE.tracks.forEach((tr) => { treeDepth[tr.id] = tr.nodes.length; });
        saveTreeDepth();
        renderApp();
      });
    }
  }

  function toggleBlessingNode(trackId, col) {
    const cur = treeDepth[trackId] || 0;
    if (col + 1 === cur) treeDepth[trackId] = col;
    else if (col < cur) treeDepth[trackId] = col;
    else treeDepth[trackId] = col + 1;
    saveTreeDepth();
    renderApp();
  }

  function renderCategoryView() {
    const catObj = catById.get(state.cat) || DATA.categories[0];
    state.cat = catObj.id;
    const tokens = parseQueryTokens(state.q);
    let list = itemsByCat.get(catObj.id) || [];

    if (catObj.id === 'hero_skill') {
      if (state.hero) list = list.filter((it) => it.hero === state.hero);
      if (state.skill) list = list.filter((it) => it.target === state.skill);
    } else if (catObj.id === 'souvenir_effect') {
      if (state.scope === 'generic') list = list.filter((it) => !it.hero);
      else if (state.scope === 'hero') list = list.filter((it) => Boolean(it.hero));
      if (state.hero) list = list.filter((it) => isHeroInSouvenirPool(it, state.hero));
    } else if (catObj.id === 'souvenir_affix') {
      if (state.scope === 'generic') list = list.filter((it) => !it.refHero);
      else if (state.scope === 'hero') list = list.filter((it) => Boolean(it.refHero));
      if (state.hero) list = list.filter((it) => isHeroInSouvenirAffixPool(it, state.hero));
    } else if (catObj.id === 'tarot') {
      if (state.tarotMode === 'known') list = list.filter((it) => it.desc !== PENDING_TAROT_TEXT);
      else if (state.tarotMode === 'pending') list = list.filter((it) => it.desc === PENDING_TAROT_TEXT);
    } else if (catObj.id === 'antique') {
      if (state.antiqueScope === 'ach') {
        list = list.filter((it) => it.equipKey && ACHIEVEMENT_ANTIQUE_KEYS.has(it.equipKey));
      } else if (state.antiqueScope === 'pool') {
        list = list.filter((it) => { const e = equipByKey.get(it.equipKey); return e && e.kind === 'antique_pool'; });
      } else if (state.antiqueScope === 'extra') {
        list = list.filter((it) => { const e = equipByKey.get(it.equipKey); return e && e.kind === 'antique_extra'; });
      }
      if (state.hero) {
        list = list.filter((it) => {
          const e = equipByKey.get(it.equipKey);
          if (!e) return false;
          const acc = getAntiqueHeroAccess(e);
          return acc.own.includes(state.hero);
        });
      }
      if (state.antiqueOwned === 'unowned') {
        list = list.filter((it) => !isAntiqueOwned(it.equipKey));
      } else if (state.antiqueOwned === 'owned') {
        list = list.filter((it) => isAntiqueOwned(it.equipKey));
      }
    }

    const matched = filterItems(list, tokens);
    const antCounts = catObj.id === 'antique' ? getOwnedAntiqueCounts() : null;

    const filterParts = [];
    if (['hero_skill', 'souvenir_effect', 'souvenir_affix'].includes(catObj.id)) {
      if (catObj.id !== 'hero_skill') {
        const scopes = [['all', '全部'], ['generic', '通用'], ['hero', '英雄专属']];
        filterParts.push(
          '<div class="filter-group">' +
            '<span class="filter-label">归属</span>' +
            '<div class="seg-group" role="group" aria-label="按归属筛选">' +
              scopes.map(([val, lbl]) => (
                '<button type="button" class="seg-btn" data-set-scope="' + val + '" aria-pressed="' + (state.scope === val ? 'true' : 'false') + '">' + lbl + '</button>'
              )).join('') +
            '</div>' +
          '</div>'
        );
      }

      const heroOpts = '<option value="">全部 ' + DATA.heroes.length + ' 名英雄</option>' + DATA.heroes.map((h) => {
        const svTotal = (h.souvenirMainCount || 0) + (h.souvenirFlexCount || 0);
        const suffix = catObj.id === 'souvenir_effect' && svTotal
          ? '（池 ' + svTotal + ' 件）'
          : '';
        return '<option value="' + esc(h.name) + '"' + (state.hero === h.name ? ' selected' : '') + '>' + esc(h.name) + suffix + '</option>';
      }).join('');

      filterParts.push(
        '<div class="filter-group">' +
          '<label for="cat-hero-select" class="filter-label">' + (catObj.id === 'hero_skill' ? '英雄' : '可用英雄') + '</label>' +
          '<select id="cat-hero-select" class="select-control">' + heroOpts + '</select>' +
        '</div>'
      );

      if (catObj.id === 'hero_skill' && state.hero) {
        const hObj = heroByName.get(state.hero);
        const skills = hObj ? hObj.skills : [];
        const skillOpts = '<option value="">全部技能（' + skills.length + '）</option>' + skills.map((s) => (
          '<option value="' + esc(s) + '"' + (state.skill === s ? ' selected' : '') + '>' + esc(s) + '</option>'
        )).join('');
        filterParts.push(
          '<div class="filter-group">' +
            '<label for="cat-skill-select" class="filter-label">技能</label>' +
            '<select id="cat-skill-select" class="select-control">' + skillOpts + '</select>' +
          '</div>' +
          '<div class="filter-group">' +
            '<div class="seg-group" role="group" aria-label="视图模式">' +
              '<button type="button" class="seg-btn" data-set-group="1" aria-pressed="' + (state.group ? 'true' : 'false') + '">按技能分组</button>' +
              '<button type="button" class="seg-btn" data-set-group="0" aria-pressed="' + (!state.group ? 'true' : 'false') + '">平铺列表</button>' +
            '</div>' +
          '</div>'
        );
      }
    }

    if (catObj.id === 'blessing') {
      filterParts.push(
        '<div class="filter-group">' +
          '<span class="filter-label">展示模式</span>' +
          '<div class="seg-group" role="group" aria-label="永久升级视图切换">' +
            '<button type="button" class="seg-btn" data-set-bview="tree" aria-pressed="' + (state.blessingView === 'tree' ? 'true' : 'false') + '">技能树视图</button>' +
            '<button type="button" class="seg-btn" data-set-bview="list" aria-pressed="' + (state.blessingView === 'list' ? 'true' : 'false') + '">列表视图（64 项）</button>' +
          '</div>' +
        '</div>'
      );
    }

    if (catObj.id === 'tarot') {
      const tModes = [['all', '全部（22）'], ['known', '已收录（16）'], ['pending', '效果暂缺（6）']];
      filterParts.push(
        '<div class="filter-group">' +
          '<span class="filter-label">状态</span>' +
          '<div class="seg-group" role="group" aria-label="塔罗牌筛选">' +
            tModes.map(([val, lbl]) => (
              '<button type="button" class="seg-btn" data-set-tarot="' + val + '" aria-pressed="' + (state.tarotMode === val ? 'true' : 'false') + '">' + lbl + '</button>'
            )).join('') +
          '</div>' +
        '</div>'
      );
    }

    if (catObj.id === 'antique') {
      const allAntItems = itemsByCat.get('antique') || [];
      let scopeBase = allAntItems;
      if (state.antiqueScope === 'ach') scopeBase = scopeBase.filter((it) => it.equipKey && ACHIEVEMENT_ANTIQUE_KEYS.has(it.equipKey));
      else if (state.antiqueScope === 'pool') scopeBase = scopeBase.filter((it) => { const e = equipByKey.get(it.equipKey); return e && e.kind === 'antique_pool'; });
      else if (state.antiqueScope === 'extra') scopeBase = scopeBase.filter((it) => { const e = equipByKey.get(it.equipKey); return e && e.kind === 'antique_extra'; });
      if (state.hero) {
        scopeBase = scopeBase.filter((it) => {
          const e = equipByKey.get(it.equipKey);
          return e && getAntiqueHeroAccess(e).own.includes(state.hero);
        });
      }
      const ownedInScope = scopeBase.filter((it) => isAntiqueOwned(it.equipKey)).length;
      const unownedInScope = scopeBase.length - ownedInScope;

      const ownedTabs = [
        ['all', '全部（' + scopeBase.length + '）'],
        ['unowned', '未获取（' + unownedInScope + '）'],
        ['owned', '已获取（' + ownedInScope + '）'],
      ];
      const scopeTabs = [
        ['all', '全部古董（' + allAntItems.length + '）'],
        ['ach', '成就古董（' + antCounts.achTotal + '）'],
        ['pool', '英雄池（' + antCounts.poolTotal + '）'],
        ['extra', '其他（' + (antCounts.totalAll - antCounts.poolTotal) + '）'],
      ];
      const antHeroOpts = '<option value="">全部英雄（按可用英雄筛选）</option>' + DATA.heroes.map((h) => {
        const hp = HERO_POOLS[h.name];
        const poolKeys = (hp && hp.antiques) || [];
        const extraKeys = ((hp && hp.extraAntiques) || []).map((x) => x.key);
        const allKeys = Array.from(new Set(poolKeys.concat(extraKeys)));
        const unownedCnt = allKeys.filter((k) => !isAntiqueOwned(k)).length;
        return (
          '<option value="' + esc(h.name) + '"' + (state.hero === h.name ? ' selected' : '') + '>' +
            esc(h.name) + '（池 ' + poolKeys.length + (extraKeys.length ? '+' + extraKeys.length : '') + '，未获取 ' + unownedCnt + '）' +
          '</option>'
        );
      }).join('');

      filterParts.push(
        '<div class="filter-group">' +
          '<span class="filter-label">获取状态</span>' +
          '<div class="seg-group" role="group" aria-label="按获取状态筛选">' +
            ownedTabs.map(([val, lbl]) => (
              '<button type="button" class="seg-btn" data-set-aowned="' + val + '" aria-pressed="' + (state.antiqueOwned === val ? 'true' : 'false') + '">' + lbl + '</button>'
            )).join('') +
          '</div>' +
        '</div>' +
        '<div class="filter-group">' +
          '<span class="filter-label">古董范围</span>' +
          '<div class="seg-group" role="group" aria-label="按古董范围筛选">' +
            scopeTabs.map(([val, lbl]) => (
              '<button type="button" class="seg-btn" data-set-ascope="' + val + '" aria-pressed="' + (state.antiqueScope === val ? 'true' : 'false') + '">' + lbl + '</button>'
            )).join('') +
          '</div>' +
        '</div>' +
        '<div class="filter-group">' +
          '<label for="cat-hero-select" class="filter-label">可用英雄</label>' +
          '<select id="cat-hero-select" class="select-control">' + antHeroOpts + '</select>' +
        '</div>'
      );
    }

    if (catObj.hasTiers) filterParts.push(renderTierFocusControl());

    if (state.q.trim() && !(catObj.id === 'blessing' && state.blessingView === 'tree')) {
      filterParts.push(
        '<button type="button" class="btn btn--quiet" data-widen-search="1">全局搜索“' + esc(state.q.trim()) + '”</button>'
      );
    }

    const antiqueProgressHtml = catObj.id === 'antique'
      ? '<div class="ach-progress-strip" aria-label="古董收集进度">' +
          '<div class="ach-progress-top">' +
            '<div class="ach-progress-main">' +
              '<span class="ach-progress-num">已获取 ' + antCounts.totalOwned + ' / ' + antCounts.totalAll + '</span>' +
              '<span class="ach-progress-pct">' + Math.round((antCounts.totalOwned / antCounts.totalAll) * 100) + '%</span>' +
            '</div>' +
            '<div class="ach-progress-cats">' +
              '<span>打造古董成就 ' + antCounts.achOwned + '/' + antCounts.achTotal + '</span>' +
              '<span>英雄池古董 ' + antCounts.poolOwned + '/' + antCounts.poolTotal + '</span>' +
              '<span>未获取 ' + (antCounts.totalAll - antCounts.totalOwned) + ' 件</span>' +
            '</div>' +
          '</div>' +
          '<div class="ach-progress-track" role="progressbar" aria-valuenow="' + antCounts.totalOwned + '" aria-valuemin="0" aria-valuemax="' + antCounts.totalAll + '" aria-label="古董收集进度">' +
            '<div class="ach-progress-fill" style="width:' + Math.round((antCounts.totalOwned / antCounts.totalAll) * 100) + '%"></div>' +
          '</div>' +
        '</div>'
      : '';

    const antiqueUndoBanner = catObj.id === 'antique' && lastClearedAntiques && lastClearedAntiques.length
      ? '<div class="status-banner" role="status"><span>已清空 ' + lastClearedAntiques.length + ' 件古董获取标记。</span><button type="button" class="btn btn--quiet btn--compact" id="antique-undo-clear-btn">撤销</button></div>'
      : '';

    const headerHtml =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            '<h1>' + esc(catObj.name) + '</h1>' +
            '<span class="view-subtitle">' +
              (catObj.id === 'blessing' && state.blessingView === 'tree'
                ? '8 路分支，共 64 节点（总计 146 点）'
                : (catObj.id === 'antique'
                  ? '当前显示 ' + formatNumber(matched.length) + ' / ' + formatNumber(catObj.count) + ' 件，已获取 ' + antCounts.totalOwned + ' 件'
                  : '共 ' + formatNumber(matched.length) + ' / ' + formatNumber(catObj.count) + ' 条')) +
            '</span>' +
          '</div>' +
          (catObj.id === 'antique'
            ? '<div class="view-header-tools">' +
                (state.hero ? '<button type="button" class="btn btn--quiet" data-jump-hero="' + esc(state.hero) + '">' + esc(state.hero) + '专题</button>' : '') +
                '<button type="button" class="btn btn--quiet" data-nav="achievements">成就页</button>' +
                '<button type="button" class="btn btn--quiet" data-nav="equipment">装备与配方</button>' +
                '<button type="button" class="btn btn--quiet" id="antique-clear-owned-btn"' + (antCounts.totalOwned === 0 ? ' disabled' : '') + '>清空标记</button>' +
              '</div>'
            : (state.hero
              ? '<div class="view-header-tools"><button type="button" class="btn btn--quiet" data-jump-hero="' + esc(state.hero) + '">' + esc(state.hero) + '专题</button></div>'
              : '')) +
        '</div>' +
        antiqueProgressHtml +
        (filterParts.length ? '<div class="filter-bar">' + filterParts.join('') + '</div>' : '') +
      '</section>' +
      antiqueUndoBanner;

    if (catObj.id === 'blessing' && state.blessingView === 'tree') {
      renderBlessingTreeView(headerHtml, tokens);
      return;
    }

    if (!matched.length) {
      dom.viewRoot.innerHTML = headerHtml + renderEmptyState(
        '无匹配条目',
        '当前筛选条件下没有符合的强化。',
        '重置筛选',
        'data-reset-cat="1"'
      );
      bindCatControls();
      return;
    }

    if (catObj.id === 'hero_skill' && state.hero && state.group) {
      const bySkill = new Map();
      matched.forEach((it) => {
        const k = it.target || '其他';
        if (!bySkill.has(k)) bySkill.set(k, []);
        bySkill.get(k).push(it);
      });
      const groupsHtml = Array.from(bySkill.entries()).map(([skillName, items]) => (
        '<div class="ledger-group">' +
          '<div class="ledger-group-head">' +
            '<h2 class="ledger-group-title">' +
              renderSkillGroupIcons(state.hero, skillName) +
              '<span>' + highlightText(skillName, tokens) + '</span>' +
            '</h2>' +
            '<span class="ledger-group-count">' + items.length + ' 条</span>' +
          '</div>' +
          '<div class="ledger-list">' +
            items.map((it) => renderLedgerRow(it, tokens, { hideHeroChip: true, hideTargetChip: true })).join('') +
          '</div>' +
        '</div>'
      )).join('');

      dom.viewRoot.innerHTML = headerHtml + groupsHtml;
      bindCatControls();
      return;
    }

    if (catObj.id === 'antique' && state.antiqueScope === 'extra') {
      dom.viewRoot.innerHTML = headerHtml + renderExtraGroups(matched, it => equipByKey.get(it.equipKey), it => renderAntiqueEquipCard(it, tokens), 'antique-catalog');
      bindCatControls();
      return;
    }

    if (catObj.id === 'antique') {
      dom.viewRoot.innerHTML =
        headerHtml +
        '<div class="antique-catalog" id="chunked-list"></div>' +
        '<div class="load-more-bar" id="chunked-footer"></div>';

      bindCatControls();
      mountChunkedList(
        document.getElementById('chunked-list'),
        document.getElementById('chunked-footer'),
        matched,
        (it) => renderAntiqueEquipCard(it, tokens)
      );
      return;
    }

    const catNoticeHtml = catObj.id === 'tarot'
      ? '<div class="enc-callout">标注「本局持续」的 7 张牌整局生效，其余作用于下一关或单次触发；22 张配置中 6 张无完整效果文本。</div>'
      : (catObj.id === 'eldritch'
        ? '<div class="enc-callout">上方 11 项为物品镶嵌的强化类邪异代价（随强化稀有度递增）；页面底部另列随挑战难度变化的邪异代价表。</div>'
        : (catObj.id === 'event'
          ? '<div class="enc-callout">以下标有「游戏内原文」的 16 条奇遇强化，客户端实际生效配置与游戏内简中选项说明不一致（其中深潜、浅溅的同版英文说明与配置一致）；本页统一按客户端实际生效配置显示。</div>'
          : ''));

    const eldritchAscSectionHtml = catObj.id === 'eldritch' && (MECHANICS.eldritchAscension || []).length
      ? '<section class="content-section" aria-labelledby="eldritch-asc-h">' +
          '<div class="section-head">' +
            '<h2 id="eldritch-asc-h">随挑战难度变化的邪异代价</h2>' +
            '<span class="section-meta">' + esc(difficultyLabel(Math.min(...MECHANICS.eldritchAscension.map((ea) => ea.requiredAscension)))) + '起生效</span>' +
          '</div>' +
          '<div class="data-table-wrap">' +
            '<table class="data-table">' +
              '<thead>' +
                '<tr>' +
                  '<th scope="col">受影响属性</th>' +
                  '<th scope="col" class="num">基础值</th>' +
                  '<th scope="col" class="num">每级难度增量</th>' +
                  '<th scope="col" class="num">生效难度门槛</th>' +
                '</tr>' +
              '</thead>' +
              '<tbody>' +
                MECHANICS.eldritchAscension.map((ea) => (
                  '<tr>' +
                    '<td>' + esc(ea.label) + '</td>' +
                    '<td class="num">' + esc(ea.base + (ea.unit || '')) + '</td>' +
                    '<td class="num">' + esc(ea.perAscension + (ea.unit || '')) + '</td>' +
                    '<td class="num">' + esc(difficultyLabel(ea.requiredAscension)) + '起</td>' +
                  '</tr>'
                )).join('') +
              '</tbody>' +
            '</table>' +
          '</div>' +
        '</section>'
      : '';

    dom.viewRoot.innerHTML =
      headerHtml +
      catNoticeHtml +
      '<div class="ledger-list" id="chunked-list"></div>' +
      '<div class="load-more-bar" id="chunked-footer"></div>' +
      eldritchAscSectionHtml;

    bindCatControls();
    mountChunkedList(
      document.getElementById('chunked-list'),
      document.getElementById('chunked-footer'),
      matched,
      (it) => renderLedgerRow(it, tokens, { inEventCat: catObj.id === 'event' })
    );
  }

  function bindCatControls() {
    const heroSel = document.getElementById('cat-hero-select');
    if (heroSel) {
      heroSel.addEventListener('change', () => {
        state.hero = heroSel.value;
        state.skill = '';
        writeHash(false);
        renderApp();
      });
    }
    const skillSel = document.getElementById('cat-skill-select');
    if (skillSel) {
      skillSel.addEventListener('change', () => {
        state.skill = skillSel.value;
        writeHash(false);
        renderApp();
      });
    }
    const clearOwnedBtn = document.getElementById('antique-clear-owned-btn');
    if (clearOwnedBtn) {
      clearOwnedBtn.addEventListener('click', () => {
        if (!ownedAntiques.size) return;
        lastClearedAntiques = Array.from(ownedAntiques);
        ownedAntiques.clear();
        saveOwnedAntiques();
        renderApp();
      });
    }
    const undoOwnedBtn = document.getElementById('antique-undo-clear-btn');
    if (undoOwnedBtn) {
      undoOwnedBtn.addEventListener('click', () => {
        (lastClearedAntiques || []).forEach((k) => ownedAntiques.add(k));
        lastClearedAntiques = null;
        saveOwnedAntiques();
        renderApp();
      });
    }
  }

  function renderDetailsMatrixView() {
    const tokens = parseQueryTokens(state.q);
    let rows = detailRows;
    if (state.allCat !== 'all') rows = rows.filter((r) => r.catId === state.allCat);
    if (state.hero) rows = rows.filter((r) => r.hero === state.hero);
    if (state.onlyTiers) rows = rows.filter((r) => r.hasTiers);
    if (tokens.length) rows = rows.filter((r) => tokens.every((t) => r._hay.includes(t)));

    if (state.detailSort === 'attr') {
      rows = rows.slice().sort((a, b) => a.attr.localeCompare(b.attr, 'zh-CN'));
    } else if (state.detailSort === 't4desc') {
      rows = rows.slice().sort((a, b) => (b.sortNum - a.sortNum) || (a.idx - b.idx));
    }

    const catOpts = '<option value="all">全部分类</option>' +
      DATA.categories.filter((c) => !['blessing', 'tarot'].includes(c.id)).map((c) => (
        '<option value="' + esc(c.id) + '"' + (state.allCat === c.id ? ' selected' : '') + '>' + esc(c.name) + '</option>'
      )).join('');

    const heroOpts = '<option value="">全部英雄</option>' + DATA.heroes.map((h) => (
      '<option value="' + esc(h.name) + '"' + (state.hero === h.name ? ' selected' : '') + '>' + esc(h.name) + '</option>'
    )).join('');

    const headerHtml =
      '<section class="view-header">' +
        '<div class="view-header-top">' +
          '<div class="view-title-wrap">' +
            '<h1>属性明细</h1>' +
            '<span class="view-subtitle">匹配 ' + formatNumber(rows.length) + ' / ' + formatNumber(detailRows.length) + ' 行</span>' +
          '</div>' +
        '</div>' +
        '<div class="filter-bar">' +
          '<div class="filter-group">' +
            '<label for="det-cat-select" class="filter-label">分类</label>' +
            '<select id="det-cat-select" class="select-control">' + catOpts + '</select>' +
          '</div>' +
          '<div class="filter-group">' +
            '<label for="det-hero-select" class="filter-label">英雄</label>' +
            '<select id="det-hero-select" class="select-control">' + heroOpts + '</select>' +
          '</div>' +
          '<div class="filter-group">' +
            '<button type="button" class="seg-btn" id="det-only-tiers-btn" aria-pressed="' + (state.onlyTiers ? 'true' : 'false') + '">仅看 1~5 档</button>' +
          '</div>' +
          '<div class="filter-group">' +
            '<label for="det-sort-select" class="filter-label">排序</label>' +
            '<select id="det-sort-select" class="select-control">' +
              '<option value="default"' + (state.detailSort === 'default' ? ' selected' : '') + '>表格原序</option>' +
              '<option value="attr"' + (state.detailSort === 'attr' ? ' selected' : '') + '>按属性名</option>' +
              '<option value="t4desc"' + (state.detailSort === 't4desc' ? ' selected' : '') + '>按最高档降序</option>' +
            '</select>' +
          '</div>' +
        '</div>' +
      '</section>';

    if (!rows.length) {
      dom.viewRoot.innerHTML = headerHtml + renderEmptyState(
        '未找到匹配的属性明细行',
        '请尝试放宽分类、英雄或档位筛选条件。',
        '重置筛选',
        'data-reset-details="1"'
      );
      bindDetailControls();
      return;
    }

    dom.viewRoot.innerHTML =
      headerHtml +
      '<div class="data-table-wrap">' +
        '<table class="data-table detail-table">' +
          '<thead>' +
            '<tr>' +
              '<th scope="col">分类</th>' +
              '<th scope="col">条目名称</th>' +
              '<th scope="col">英雄与作用目标</th>' +
              '<th scope="col">属性</th>' +
              '<th scope="col" class="num"><span class="tier-th-inner">' + renderTierCog(1) + '普通</span></th>' +
              '<th scope="col" class="num"><span class="tier-th-inner">' + renderTierCog(2) + '罕见</span></th>' +
              '<th scope="col" class="num"><span class="tier-th-inner">' + renderTierCog(3) + '稀有</span></th>' +
              '<th scope="col" class="num"><span class="tier-th-inner">' + renderTierCog(4) + '传说</span></th>' +
              '<th scope="col" class="num"><span class="tier-th-inner">' + renderTierCog(5) + '远古</span></th>' +
            '</tr>' +
          '</thead>' +
          '<tbody id="detail-tbody"></tbody>' +
        '</table>' +
      '</div>' +
      '<div class="load-more-bar" id="chunked-footer"></div>';

    bindDetailControls();

    mountChunkedList(
      document.getElementById('detail-tbody'),
      document.getElementById('chunked-footer'),
      rows,
      (r) => {
        const who = [r.hero, r.target].filter(Boolean).join(' / ') || '-';
        const valueCells = r.hasTiers
          ? '<td data-label="普通" class="num">' + esc(r.t1 || '-') + '</td>' +
            '<td data-label="罕见" class="num">' + esc(r.t2 || '-') + '</td>' +
            '<td data-label="稀有" class="num">' + esc(r.t3 || '-') + '</td>' +
            '<td data-label="传说" class="num">' + esc(r.t4 || '-') + '</td>' +
            '<td data-label="远古" class="num">' + esc(r.t5 || '-') + '</td>'
          : '<td data-label="固定值" class="num detail-single-val" colspan="5">' +
              esc(r.t1 || '-') +
              '<span class="detail-single-tag">无分档</span>' +
            '</td>';
        return (
          '<tr class="detail-tr table-row-interactive" data-inspect="' + esc(r.item.id) + '">' +
            '<td data-label="分类">' + esc(r.catName) + '</td>' +
            '<td data-label="条目名称">' +
              '<button type="button" class="table-link-btn" data-inspect="' + esc(r.item.id) + '">' +
                highlightText(r.item.name, tokens) +
              '</button>' +
            '</td>' +
            '<td data-label="英雄与作用目标">' + highlightText(who, tokens) + '</td>' +
            '<td data-label="属性">' + highlightText(r.attr, tokens) + '</td>' +
            valueCells +
          '</tr>'
        );
      }
    );
  }

  function bindDetailControls() {
    const cSel = document.getElementById('det-cat-select');
    if (cSel) cSel.addEventListener('change', () => { state.allCat = cSel.value; writeHash(false); renderApp(); });
    const hSel = document.getElementById('det-hero-select');
    if (hSel) hSel.addEventListener('change', () => { state.hero = hSel.value; writeHash(false); renderApp(); });
    const tBtn = document.getElementById('det-only-tiers-btn');
    if (tBtn) tBtn.addEventListener('click', () => { state.onlyTiers = !state.onlyTiers; writeHash(false); renderApp(); });
    const sSel = document.getElementById('det-sort-select');
    if (sSel) sSel.addEventListener('change', () => { state.detailSort = sSel.value; writeHash(false); renderApp(); });
  }

  // ==================== INSPECTOR DRAWER (EXCEL ITEMS + UNPACKED EQUIPMENT) ====================

  function buildItemPlainSummary(item) {
    const catObj = catById.get(item.cat);
    const lines = [];
    lines.push('[' + (catObj ? catObj.name : item.cat) + ' #' + item.seq + '] ' + item.name);
    const heroName = item.hero || item.refHero;
    if (heroName) lines.push('英雄：' + heroName);
    if (item.target) lines.push('作用目标：' + item.target);
    if (item.desc) lines.push('说明：' + (item.desc === ICU_LUCKY_RAW ? ICU_LUCKY_READABLE : item.desc));
    if (item.attrs && item.attrs.length) {
      lines.push('属性：');
      item.attrs.forEach((a) => {
        if (a.length > 2) lines.push('  - ' + a[0] + '：' + a.slice(1).join(' / '));
        else lines.push('  - ' + a[0] + '：' + (a[1] || ''));
      });
    }
    return lines.join('\n');
  }

  function buildEquipPlainSummary(eq) {
    const lines = [];
    lines.push('[' + (extraAntiqueGroups[eq.antiqueAvailability]?.[0] || EQUIP_KIND_LABELS[eq.kind] || '装备') + '] ' + eq.name + (eq.cost ? ' (' + (referencePrice(eq) ? '配置标价 ' : '') + eq.cost + ' 金)' : ''));
    if (eq.stats && eq.stats.length) {
      eq.stats.forEach((s) => lines.push((s.prefix || '+') + s.value + (s.isPct ? '%' : '') + ' ' + s.label.replace(/<[^>]+>/g, '')));
    }
    if (eq.recipe && eq.recipe.components) {
      const fmtRoute = (r) => {
        const parts = r.map((k) => { const c = equipByKey.get(k); return c ? c.name : k; });
        if (eq.recipe.scrollCost > 0) parts.push('卷轴(' + eq.recipe.scrollCost + ')');
        return parts.join(' + ');
      };
      const allRoutes = [eq.recipe.components].concat(eq.recipe.altRoutes || []);
      lines.push('合成配方：' + allRoutes.map(fmtRoute).join(' / '));
    }
    if (isAntiqueEquip(eq)) {
      const acc = getAntiqueHeroAccess(eq);
      if (acc.direct.length) lines.push('古董池直出（' + acc.direct.length + '）：' + acc.direct.join('、'));
      if (acc.sub.length) lines.push('前置必经合成（' + acc.sub.length + '）：' + acc.sub.join('、'));
      if (acc.cross.length) lines.push('跨池组件可合（' + acc.cross.length + '）：' + acc.cross.join('、'));
    } else if (eq.heroPools && eq.heroPools.length) {
      lines.push('所属英雄池（' + eq.heroPools.length + '）：' + eq.heroPools.join('、'));
    }
    return lines.join('\n');
  }

  function openEquipmentInspector(eqKey, pushToHistory) {
    hideHoverPreview();
    const eq = equipByKey.get(eqKey);
    if (!eq) return;
    if (pushToHistory) {
      if (state.item) inspectorHistory.push({ kind: 'item', id: state.item });
      else if (state.equip && state.equip !== eqKey) inspectorHistory.push({ kind: 'equip', key: state.equip });
      else if (inspectorExtra) inspectorHistory.push(inspectorExtra);
    }
    state.item = '';
    state.equip = eqKey;
    inspectorExtra = null;
    writeHash(false);

    dom.inspectorTitle.textContent = eq.name;
    dom.inspectorBackBtn.hidden = inspectorHistory.length === 0;
    dom.inspectorPinBtn.hidden = !eq.excelId;
    if (eq.excelId) {
      const pinned = pinnedIds.has(eq.excelId);
      dom.inspectorPinBtn.setAttribute('aria-pressed', pinned ? 'true' : 'false');
      dom.inspectorPinBtn.textContent = pinned ? '已收藏' : '收藏';
    }
    dom.inspectorCopyBtn.textContent = '复制';

    let html = '';
    if (isAntiqueEquip(eq)) {
      html += renderAntiqueInspectorStatusBar(eq);
    }
    html += renderDotaItemTooltip(eq, null, { showAddBtn: isEquippableInBuild(eq) });

    if (isAntiqueEquip(eq)) {
      html += renderAntiqueHeroBlockHtml(eq);
    }

    if (eq.recipe) {
      const decomp = decomposeLeafComponents(eq.key);
      const renderLeafRow = (leaves, label) => (
        '<div class="equip-decomp-row">' +
          '<span class="equip-decomp-label">' + esc(label) + '（共 ' + leaves.length + ' 件，不含卷轴）：</span>' +
          '<span class="equip-decomp-chips">' +
            leaves.map((lf) => (
              '<button type="button" class="recipe-inline-chip" data-inspector-jump-equip="' + esc(lf.key) + '">' +
                renderIconAsset(lf.icon, '', '', 20, 15) +
                '<span>' + esc(lf.name) + '</span>' +
                (lf.cost > 0 ? '<span class="recipe-node-cost">' + formatNumber(lf.cost) + '</span>' : '') +
              '</button>'
            )).join('<span aria-hidden="true">+</span>') +
          '</span>' +
        '</div>'
      );
      const decompHtml = decomp && decomp.count > 0
        ? '<div class="equip-decomp-box">' +
            renderLeafRow(decomp.leaves, '拆到底基础配件') +
            decomp.altDecomps.map((alt, idx) => renderLeafRow(alt, '路线 ' + (idx + 2) + ' 基础配件')).join('') +
          '</div>'
        : '';
      html +=
        '<div class="inspector-block">' +
          '<h3 class="inspector-block-title">合成配方</h3>' +
          renderRecipeTreeHtml(eq.key) +
          decompHtml +
        '</div>';
    }

    if (eq.buildsInto && eq.buildsInto.length) {
      html +=
        '<div class="inspector-block">' +
          '<h3 class="inspector-block-title">可向上合成（' + eq.buildsInto.length + ' 件）</h3>' +
          '<div class="pool-grid">' +
            eq.buildsInto.map((bk) => {
              const bEq = equipByKey.get(bk);
              if (!bEq) return '';
              return (
                '<button type="button" class="pool-item-btn" data-inspector-jump-equip="' + esc(bEq.key) + '">' +
                  renderIconAsset(bEq.icon, '', '', 44, 32) +
                  '<span class="pool-item-meta">' +
                    '<span class="pool-item-name">' + esc(bEq.name) + '</span>' +
                    '<span class="recipe-node-cost">' + formatNumber(bEq.cost) + '</span>' +
                  '</span>' +
                '</button>'
              );
            }).join('') +
          '</div>' +
        '</div>';
    }

    if (!isAntiqueEquip(eq) && eq.heroPools && eq.heroPools.length) {
      html +=
        '<div class="inspector-block">' +
          '<h3 class="inspector-block-title">可刷新英雄池（' + eq.heroPools.length + ' / ' + DATA.heroes.length + ' 名英雄）</h3>' +
          '<div class="ledger-chips">' +
            eq.heroPools.map((hn) => (
              '<button type="button" class="jump-chip jump-chip--hero" data-inspector-jump-hero="' + esc(hn) + '">' +
                renderHeroAvatar(hn, 'hero-avatar-chip', 22, 13) +
                '<span>' + esc(hn) + '</span>' +
              '</button>'
            )).join('') +
          '</div>' +
        '</div>';
    }

    if (eq.excelId && itemById.has(eq.excelId)) {
      html +=
        '<div class="inspector-block">' +
          '<button type="button" class="btn btn--quiet" data-inspector-jump-item="' + esc(eq.excelId) + '">查看完整参数</button>' +
        '</div>';
    }

    dom.inspectorBody.innerHTML = html;
    if (!dom.inspectorDialog.open) dom.inspectorDialog.showModal();
  }

  function openInspector(itemId, pushToHistory) {
    hideHoverPreview();
    const item = itemById.get(itemId);
    if (!item) return;
    if (pushToHistory) {
      if (state.item && state.item !== itemId) inspectorHistory.push({ kind: 'item', id: state.item });
      else if (state.equip) inspectorHistory.push({ kind: 'equip', key: state.equip });
      else if (inspectorExtra) inspectorHistory.push(inspectorExtra);
    }
    state.item = itemId;
    state.equip = '';
    inspectorExtra = null;
    writeHash(false);

    const catObj = catById.get(item.cat);
    const heroName = item.hero || item.refHero || '';
    const pinned = pinnedIds.has(item.id);
    const bMeta = blessingNodeByItemId.get(item.id);
    const eqObj = item.equipKey ? equipByKey.get(item.equipKey) : null;

    dom.inspectorTitle.textContent = item.locName ? item.locName + '（' + item.name + '）' : item.name;
    dom.inspectorBackBtn.hidden = inspectorHistory.length === 0;
    dom.inspectorPinBtn.hidden = false;
    dom.inspectorPinBtn.setAttribute('aria-pressed', pinned ? 'true' : 'false');
    dom.inspectorPinBtn.textContent = pinned ? '已收藏' : '收藏';
    dom.inspectorCopyBtn.textContent = '复制';

    const metaRows = [];
    metaRows.push(['所属分类', '<button type="button" class="jump-chip" data-inspector-jump-cat="' + esc(catObj.id) + '">' + esc(catObj.name) + '</button>']);
    metaRows.push(['条目编号', '<span class="mono-code">#' + item.seq + '</span>']);
    if (bMeta) {
      metaRows.push(['技能树位置', esc(bMeta.trackName) + ' 第 ' + (bMeta.col + 1) + ' 阶（消耗 ' + bMeta.cost + ' 点）']);
    }
    if (heroName) {
      metaRows.push([
        '关联英雄',
        '<button type="button" class="jump-chip jump-chip--hero" data-inspector-jump-hero="' + esc(heroName) + '">' +
          renderHeroAvatar(heroName, 'hero-avatar-chip', 22, 13) +
          '<span>' + esc(heroName) + '</span>' +
        '</button>',
      ]);
    }
    if (item.target) {
      if (item.cat === 'souvenir_affix' && item.ref) {
        metaRows.push(['所属纪念品', '<button type="button" class="jump-chip jump-chip--souvenir" data-inspector-jump-item="' + esc(item.ref) + '">' + esc(item.target) + '</button>']);
        if (item.refSkillHero && item.refSkillName) {
          metaRows.push(['同时作用技能', '<button type="button" class="jump-chip" data-inspector-jump-skill="' + esc(item.refSkillHero + '||' + item.refSkillName) + '">' + esc(item.refSkillHero + ' / ' + item.refSkillName) + '</button>']);
        }
      } else {
        metaRows.push(['作用目标', esc(item.target)]);
      }
    }
    if (item.scepterPool) {
      metaRows.push(['强化来源', '<span class="tag-static tag-static--gold">神杖池强化</span>']);
    }
    if (item.dropDisabled) {
      metaRows.push(['掉落状态', '<span class="faction-pill faction-pill--warn">常规掉落已禁用</span>']);
    }
    if (item.cat === 'tarot') {
      metaRows.push(['生效周期', item.permanent ? '<span class="tag-static tag-static--gold">本局持续</span>' : '<span class="tag-static">下一关 / 单次生效</span>']);
      if (item.artStatus === 'temp') {
        metaRows.push(['牌面贴图', '临时贴图']);
      } else if (item.artStatus === 'missing') {
        metaRows.push(['牌面贴图', '无配置贴图']);
      }
    }
    if (item.cat === 'eldritch' && item.perRarity) {
      metaRows.push(['随稀有度增量', '<span class="mono-code">' + esc(item.perRarity) + '</span>（随强化稀有度逐档叠加）']);
    }

    let html = '';

    // Game-authentic Dota 2 Card Preview right at the top!
    if (eqObj) {
      if (isAntiqueEquip(eqObj)) {
        html += renderAntiqueInspectorStatusBar(eqObj);
      }
      html += renderDotaItemTooltip(eqObj, null, { showAddBtn: true });
      if (isAntiqueEquip(eqObj)) {
        html += renderAntiqueHeroBlockHtml(eqObj);
      }
      if (eqObj.recipe) {
        html +=
          '<div class="inspector-block">' +
            '<h3 class="inspector-block-title">合成配方树</h3>' +
            renderRecipeTreeHtml(eqObj.key) +
          '</div>';
      }
      if (!isAntiqueEquip(eqObj) && eqObj.heroPools && eqObj.heroPools.length) {
        html +=
          '<div class="inspector-block">' +
            '<h3 class="inspector-block-title">所属英雄古董池（' + eqObj.heroPools.length + ' / ' + DATA.heroes.length + ' 名）</h3>' +
            '<div class="ledger-chips">' +
              eqObj.heroPools.map((hn) => (
                '<button type="button" class="jump-chip jump-chip--hero" data-inspector-jump-hero="' + esc(hn) + '">' +
                  renderHeroAvatar(hn, 'hero-avatar-chip', 22, 13) +
                  '<span>' + esc(hn) + '</span>' +
                '</button>'
              )).join('') +
            '</div>' +
          '</div>';
      }
    } else if (['hero_skill', 'souvenir_affix', 'item_socket', 'event', 'eldritch'].includes(item.cat)) {
      const hasTiers = item.attrs && item.attrs.some((a) => a.length > 2);
      const previewTier = normalizeAffixTier(item, inspectorTierPreview);
      html +=
        '<div class="inspector-block">' +
          '<h3 class="inspector-block-title">强化效果</h3>' +
          (hasTiers && item.cat !== 'eldritch'
            ? '<div class="seg-group" role="group" aria-label="预览强化品质">' +
                RARITY_TIERS.map((rt) => (
                  '<button type="button" class="seg-btn" data-inspector-preview-tier="' + rt.tier + '" aria-pressed="' + (previewTier === rt.tier ? 'true' : 'false') + '"' + (!isAffixTierAllowed(item, rt.tier) ? ' disabled' : '') + '>' +
                    '<span class="tier-th-inner">' + renderTierCog(rt.tier) + rt.label + '</span>' +
                  '</button>'
                )).join('') +
              '</div>'
            : '') +
          renderAugmentCardHtml({ id: item.id, tier: previewTier }, 0, null, { editable: false }) +
        '</div>';
    }

    html +=
      '<div class="inspector-hero-media">' +
        renderEntryMedia(item, true) +
        '<dl class="inspector-meta-dl">' +
          metaRows.map(([k, v]) => '<dt>' + esc(k) + '</dt><dd>' + v + '</dd>').join('') +
        '</dl>' +
      '</div>';

    if (item.desc) {
      html +=
        '<div class="inspector-block">' +
          '<h3 class="inspector-block-title">效果说明</h3>' +
          renderDescriptionHtml(item, []) +
          (item.conflictNote ? '<div class="inline-cal-note is-warn">' + esc(item.conflictNote) + '</div>' : '') +
          (item.calNote ? '<div class="inline-cal-note">' + esc(item.calNote) + '</div>' : '') +
        '</div>';
    } else if (item.conflictNote || item.calNote) {
      html +=
        '<div class="inspector-block">' +
          (item.conflictNote ? '<div class="inline-cal-note is-warn">' + esc(item.conflictNote) + '</div>' : '') +
          (item.calNote ? '<div class="inline-cal-note">' + esc(item.calNote) + '</div>' : '') +
        '</div>';
    }

    if (item.cat === 'souvenir_effect') {
      html += renderSouvenirHeroBlockHtml(item);
      const linked = affixesBySouvenirId.get(item.id) || [];
      if (linked.length) {
        html +=
          '<div class="inspector-block">' +
            '<h3 class="inspector-block-title">关联纪念品镶嵌词条（' + linked.length + '）</h3>' +
            '<div class="relation-list">' +
              linked.map((aff) => {
                const summary = (aff.attrs || []).map((a) => a[0] + '：' + a.slice(1).join('/')).join('；');
                return (
                  '<button type="button" class="relation-btn" data-inspector-jump-item="' + esc(aff.id) + '">' +
                    '<span class="relation-btn-head">' +
                      '<span class="relation-btn-title">' + esc(aff.name) + '</span>' +
                      '<span class="relation-btn-meta">#' + aff.seq + '</span>' +
                    '</span>' +
                    '<span class="relation-btn-desc">' + esc(summary) + '</span>' +
                  '</button>'
                );
              }).join('') +
            '</div>' +
          '</div>';
      }
    }

    if (item.cat === 'souvenir_affix' && item.ref) {
      const parent = itemById.get(item.ref);
      if (parent) {
        html +=
          '<div class="inspector-block">' +
            '<h3 class="inspector-block-title">' + (item.refSkillHero && item.refSkillName ? '关联纪念品与英雄技能' : '所属纪念品本体') + '</h3>' +
            '<div class="relation-list">' +
              '<button type="button" class="relation-btn" data-inspector-jump-item="' + esc(parent.id) + '">' +
                '<span class="relation-btn-head">' +
                  '<span class="rel-head-left">' +
                    renderIconAsset(parent.icon, 'rel-icon', '', 28, 28) +
                    '<span class="relation-btn-title">' + esc(parent.name) + '</span>' +
                  '</span>' +
                  '<span class="relation-btn-meta">' + (parent.hero ? esc(parent.hero) : '通用') + '</span>' +
                '</span>' +
                '<span class="relation-btn-desc">' + esc(parent.desc || '') + '</span>' +
              '</button>' +
              (item.refSkillHero && item.refSkillName
                ? '<button type="button" class="relation-btn" data-inspector-jump-skill="' + esc(item.refSkillHero + '||' + item.refSkillName) + '">' +
                    '<span class="relation-btn-head">' +
                      '<span class="relation-btn-title">同时作用技能：' + esc(item.refSkillHero + ' / ' + item.refSkillName) + '</span>' +
                      '<span class="relation-btn-meta">查看该技能强化</span>' +
                    '</span>' +
                    '<span class="relation-btn-desc">此词条同时作用于对应纪念品与英雄技能。</span>' +
                  '</button>'
                : '') +
            '</div>' +
          '</div>';
      }
    }

    if (item.cat === 'hero_skill' && item.hero && item.target) {
      const sibs = (siblingsByHeroSkill.get(item.hero + '||' + item.target) || []).filter((x) => x.id !== item.id);
      if (sibs.length) {
        html +=
          '<div class="inspector-block">' +
            '<h3 class="inspector-block-title">「' + esc(item.target) + '」同技能其他强化（' + sibs.length + '）</h3>' +
            '<div class="relation-list">' +
              sibs.map((s) => {
                const summary = (s.attrs || []).map((a) => a[0] + '：' + a.slice(1).join('/')).join('；');
                return (
                  '<button type="button" class="relation-btn" data-inspector-jump-item="' + esc(s.id) + '">' +
                    '<span class="relation-btn-head">' +
                      '<span class="relation-btn-title">' + esc(s.name) + '</span>' +
                      '<span class="relation-btn-meta">#' + s.seq + '</span>' +
                    '</span>' +
                    '<span class="relation-btn-desc">' + esc(summary) + '</span>' +
                  '</button>'
                );
              }).join('') +
            '</div>' +
          '</div>';
      }
    }

    if (item.attrs && item.attrs.length) {
      const hasTiered = item.attrs.some((a) => a.length > 2);
      const tableHead = hasTiered
        ? '<tr><th scope="col">属性</th><th scope="col" class="num">普通</th><th scope="col" class="num">罕见</th><th scope="col" class="num">稀有</th><th scope="col" class="num">传说</th></tr>'
        : '<tr><th scope="col">参数名</th><th scope="col" class="num">数值</th></tr>';
      const tableRows = item.attrs.map((a) => {
        if (hasTiered) {
          return (
            '<tr>' +
              '<td>' + esc(a[0]) + '</td>' +
              '<td class="num">' + esc(a[1] || '-') + '</td>' +
              '<td class="num">' + esc(a[2] || '-') + '</td>' +
              '<td class="num">' + esc(a[3] || '-') + '</td>' +
              '<td class="num">' + esc(a[4] || '-') + '</td>' +
            '</tr>'
          );
        }
        return '<tr><td>' + esc(a[0]) + '</td><td class="num">' + esc(a[1] || '-') + '</td></tr>';
      }).join('');

      html +=
        '<div class="inspector-block">' +
          '<h3 class="inspector-block-title">完整属性参数（' + item.attrs.length + ' 项）</h3>' +
          '<div class="data-table-wrap"><table class="data-table"><thead>' + tableHead + '</thead><tbody>' + tableRows + '</tbody></table></div>' +
        '</div>';
    }

    dom.inspectorBody.innerHTML = html;

    document.querySelectorAll('.ledger-row.is-selected, .antique-tooltip.is-selected').forEach((el) => el.classList.remove('is-selected'));
    const activeRow = document.querySelector('[data-item-id="' + CSS.escape(itemId) + '"]');
    if (activeRow) activeRow.classList.add('is-selected');

    if (!dom.inspectorDialog.open) dom.inspectorDialog.showModal();
  }

  function openMapInspector(mapKey, pushToHistory) {
    const m = MAPS[mapKey];
    if (!m) return;
    if (pushToHistory) {
      if (state.item) inspectorHistory.push({ kind: 'item', id: state.item });
      else if (state.equip) inspectorHistory.push({ kind: 'equip', key: state.equip });
      else if (inspectorExtra && !(inspectorExtra.kind === 'map' && inspectorExtra.key === mapKey)) inspectorHistory.push(inspectorExtra);
    }
    state.item = '';
    state.equip = '';
    inspectorExtra = { kind: 'map', key: mapKey };

    dom.inspectorTitle.textContent = m.name;
    dom.inspectorBackBtn.hidden = inspectorHistory.length === 0;
    dom.inspectorPinBtn.hidden = true;
    dom.inspectorCopyBtn.textContent = '复制';

    const uses = mapUsages.get(mapKey) || [];
    let html =
      '<div class="inspector-block">' +
        renderIconAsset(m.icon, 'inspector-map-hero', '', 300, 300) +
      '</div>' +
      '<dl class="inspector-meta-dl">' +
        '<dt>场地主题</dt><dd>' + esc(m.theme) + '</dd>' +
        '<dt>关联关卡</dt><dd>' + uses.length + ' 场</dd>' +
      '</dl>';

    if (uses.length) {
      html +=
        '<div class="inspector-block">' +
          '<h3 class="inspector-block-title">使用该地图的关卡</h3>' +
          '<div class="relation-list">' +
            uses.map((u) => {
              const tv = u.kind === 'boss' ? 'bosses' : (u.kind === 'bonus' ? 'bonus' : 'stages');
              return (
                '<button type="button" class="relation-btn" data-inspector-jump-enc="' + tv + ':' + esc(u.name) + ':' + (u.archived ? '1' : '0') + '">' +
                  '<span class="relation-btn-head">' +
                    '<span class="relation-btn-title">' + esc(u.name) + '</span>' +
                    '<span class="relation-btn-meta">' + esc(u.roundName) + '</span>' +
                  '</span>' +
                '</button>'
              );
            }).join('') +
          '</div>' +
        '</div>';
    }

    dom.inspectorBody.innerHTML = html;
    if (!dom.inspectorDialog.open) dom.inspectorDialog.showModal();
  }

  function openUnitInspector(unitKey, pushToHistory) {
    hideHoverPreview();
    const u = ENEMY_UNITS[unitKey];
    if (!u) return;
    if (pushToHistory) {
      if (state.item) inspectorHistory.push({ kind: 'item', id: state.item });
      else if (state.equip) inspectorHistory.push({ kind: 'equip', key: state.equip });
      else if (inspectorExtra && !(inspectorExtra.kind === 'unit' && inspectorExtra.key === unitKey)) inspectorHistory.push(inspectorExtra);
    }
    state.item = '';
    state.equip = '';
    inspectorExtra = { kind: 'unit', key: unitKey };

    dom.inspectorTitle.textContent = u.name;
    dom.inspectorBackBtn.hidden = inspectorHistory.length === 0;
    dom.inspectorPinBtn.hidden = true;
    dom.inspectorCopyBtn.textContent = '复制';

    const uses = unitUsages.get(unitKey) || [];
    let html =
      '<div class="boss-stats-bar">' +
        '<div class="boss-stat-cell"><span class="boss-stat-label">定位</span><span class="boss-stat-val">' + esc(u.role) + '</span></div>' +
        '<div class="boss-stat-cell"><span class="boss-stat-label">基础生命</span><span class="boss-stat-val">' + formatNumber(u.hp) + '</span></div>' +
        '<div class="boss-stat-cell"><span class="boss-stat-label">攻击力</span><span class="boss-stat-val">' + esc(formatUnitAttack(u)) + '</span></div>' +
        '<div class="boss-stat-cell"><span class="boss-stat-label">护甲 / 魔抗</span><span class="boss-stat-val">' + u.armor + ' / ' + u.magicResist + '%</span></div>' +
        '<div class="boss-stat-cell"><span class="boss-stat-label">移动速度</span><span class="boss-stat-val">' + (u.ms ? u.ms : '固定 / 位移') + '</span></div>' +
        '<div class="boss-stat-cell"><span class="boss-stat-label">控制抗性</span><span class="boss-stat-val">' + (u.ccImmune ? '免疫常规控制' : '可被常规控制') + '</span></div>' +
      '</div>';

    if ((u.abilities || []).length) {
      html +=
        '<div class="inspector-block">' +
          '<h3 class="inspector-block-title">怪物技能（' + u.abilities.length + ' 项）</h3>' +
          '<div class="unit-list">' +
            u.abilities.map((ab) => renderBossSkillCardHtml(ab, [])).join('') +
          '</div>' +
        '</div>';
    } else {
      html += '<div class="enc-callout">该单位为常规近战杂兵，无特殊主动技能。</div>';
    }

    if (uses.length) {
      html +=
        '<div class="inspector-block">' +
          '<h3 class="inspector-block-title">出没关卡（' + uses.length + ' 场）</h3>' +
          '<div class="relation-list">' +
            uses.map((rec) => {
              const tv = rec.kind === 'boss' ? 'bosses' : 'stages';
              return (
                '<button type="button" class="relation-btn" data-inspector-jump-enc="' + tv + ':' + esc(rec.name.replace(/（.*$/, '')) + ':' + (rec.archived ? '1' : '0') + '">' +
                  '<span class="relation-btn-head">' +
                    '<span class="relation-btn-title">' + esc(rec.name) + '</span>' +
                    '<span class="relation-btn-meta">' + esc(rec.roundName) + '</span>' +
                  '</span>' +
                '</button>'
              );
            }).join('') +
          '</div>' +
        '</div>';
    }

    dom.inspectorBody.innerHTML = html;
    if (!dom.inspectorDialog.open) dom.inspectorDialog.showModal();
  }

  function closeInspector() {
    if (dom.inspectorDialog.open) dom.inspectorDialog.close();
    state.item = '';
    state.equip = '';
    inspectorExtra = null;
    inspectorHistory = [];
    writeHash(false);
    document.querySelectorAll('.ledger-row.is-selected, .antique-tooltip.is-selected').forEach((el) => el.classList.remove('is-selected'));
  }

  // ==================== COMMAND PALETTE ====================

  function openCmdPalette() {
    if (!dom.cmdDialog.open) dom.cmdDialog.showModal();
    dom.cmdInput.value = '';
    renderCmdResults('');
    dom.cmdInput.focus();
  }

  function renderCmdResults(rawQuery) {
    const tokens = parseQueryTokens(rawQuery);
    cmdListItems = [];
    cmdActiveIndex = 0;

    const groups = [];

    const matchedHeroes = DATA.heroes.filter((h) => {
      if (!tokens.length) return true;
      const hay = (h.name + ' ' + h.py).toLowerCase();
      return tokens.every((t) => hay.includes(t));
    }).slice(0, tokens.length ? 6 : 5);

    if (matchedHeroes.length) {
      groups.push({
        title: '英雄专题与专属物品池',
        entries: matchedHeroes.map((h) => ({
          type: 'hero',
          value: h.name,
          title: h.name,
          sub: '商店池 ' + (h.shopPoolCount || 0) + '，古董池 ' + (h.antiquePoolCount || 0) + '，' + h.skillCount + ' 项技能强化',
          tag: '英雄',
          iconHtml: renderHeroAvatar(h.name, 'hero-avatar-xs', 28, 16),
        })),
      });
    }

    const viewEntries = [
      { type: 'nav', value: 'updates', title: '内容更新', sub: '按版本查看迷乱奇境的变化', tag: '视图', hay: '内容更新 版本历史 更新日志 游戏更新 改动 差异 patch notes updates gengxin' },
      { type: 'nav', value: 'overlay-guide', title: '奇境工具箱使用指南', sub: '启动工具箱、查看配方、使用挂件和游戏联动', tag: '工具', hay: '奇境工具箱 使用指南 overlay midwayoverlay 下载 软件 说明 挂件 游戏联动 gsi 快捷键' },
      { type: 'nav', value: 'overview', title: '英雄总览', sub: DATA.heroes.length + ' 名英雄、解锁条件与专属物品池', tag: '视图', hay: '英雄总览 总览 英雄与物品池 英雄和物品池 英雄图谱 overview heroes yingxiong zonglan' },
      { type: 'nav', value: 'builder', title: '自组Build', sub: '6 格装备与强化搭配计算', tag: '工具', hay: '自组build 自组 build 工坊 构筑 builder gouzhu 模拟' },
      { type: 'nav', value: 'report', title: '对局战报', sub: '导入比赛号或 JSON，展开强化总览、装备镶嵌与输出构成', tag: '工具', hay: '对局战报 战报 复盘 opendota report zhanbao' },
      { type: 'nav', value: 'stages', title: '普通关卡', sub: '常规战斗、坚守波次、怪物技能与地图', tag: '关卡', hay: '普通关卡 关卡 怪物 地图 stages guanka' },
      { type: 'nav', value: 'bosses', title: '首领关卡', sub: '终章机关首领、木偶王与安可二阶段', tag: '关卡', hay: '首领关卡 boss关卡 首领 终章 木偶王 安可 科里奥克奇 bosses shouling' },
      { type: 'nav', value: 'bonus', title: '奖励关卡', sub: '杂耍表演 1 / 2 赛道地图与专属技能', tag: '关卡', hay: '奖励关卡 杂耍表演 独轮车 平衡表演 英雄炮弹 bonus jiangli' },
      { type: 'nav', value: 'intermission', title: '关底事件', sub: '关底结算、后台 NPC、战斗可选目标与营救 VIP', tag: '事件', hay: '关底事件 npc 后台 气闸 奖励 商店 vip 蛋叔 老滑头 老铁 炸毛怪 intermission shijian' },
      { type: 'nav', value: 'achievements', title: '成就', sub: ACHIEVEMENTS.length + ' 项成就与完成进度追踪', tag: '视图', hay: '成就 achievement chengjiu 进度 挑战' },
      { type: 'unowned_antiques', value: 'all', title: '未获取古董速查', sub: '筛选尚未获取的古董与可用英雄', tag: '古董', hay: '未获取 古董 未收集 antique weihuoqu gudong' },
      { type: 'nav', value: 'equipment', title: '装备与配方', sub: EQUIPMENT.length + ' 件装备与合成树', tag: '视图', hay: '装备 合成 配方 限时特惠 equipment peifang' },
      { type: 'nav', value: 'mechanics', title: '机制与词缀', sub: '难度、稀有度、工具与 ' + (MECHANICS.elites || []).length + ' 种邪异精英词缀', tag: '视图', hay: '机制 邪异精英 精英 词缀 难度 mechanics jizhi' },
      { type: 'nav', value: 'hidden-mechanics', title: '隐藏机制', sub: '隐藏机制、进阶攻略与黑科技套路 · 最新客户端核验', tag: '视图', hay: '隐藏机制 进阶攻略 黑科技 商店控池 退货 质变奇点 极限输出 首领盲区 hidden mechanics yincang' },
      { type: 'nav', value: 'all', title: '全部图鉴条目', sub: formatNumber(DATA.items.length) + ' 条图鉴条目与全站搜索', tag: '强化分类', hay: '全部图鉴条目 全部强化 all quanbu' },
      { type: 'nav', value: 'details', title: '属性明细', sub: formatNumber(detailRows.length) + ' 行属性参数', tag: '强化分类', hay: '属性明细 details shuxing' },
    ].concat(DATA.categories.map((c) => ({
      type: 'cat',
      value: c.id,
      title: c.name,
      sub: c.count + ' 条',
      tag: c.id === 'blessing' ? '视图' : '强化分类',
      hay: (c.name + ' ' + c.en).toLowerCase(),
    })));

    const matchedViews = viewEntries.filter((v) => !tokens.length || tokens.every((t) => v.hay.includes(t))).slice(0, tokens.length ? 8 : 8);
    if (matchedViews.length) {
      groups.push({ title: '页面与工具', entries: matchedViews });
    }

    if (tokens.length) {
      const matchedHidden = searchHiddenMechanics(tokens).slice(0, 6);
      if (matchedHidden.length) {
        groups.push({
          title: '隐藏机制',
          entries: matchedHidden.map((h) => ({
            type: 'hm',
            value: h.sectionId,
            query: rawQuery,
            title: h.cardTitle,
            sub: h.sectionTitle,
            tag: '隐藏机制',
          })),
        });
      }

      const matchedBosses = BOSSES.filter((b) => tokens.every((t) => b._hay.includes(t))).slice(0, 5);
      const matchedStages = STAGES.filter((s) => tokens.every((t) => s._hay.includes(t))).slice(0, 6);
      const matchedBonus = BONUS_ROUNDS.filter((br) => tokens.every((t) => br._hay.includes(t))).slice(0, 4);
      const matchedNpcs = (INTERMISSION.airlockNpcs || []).concat(INTERMISSION.vipNpcs || []).filter((n) => tokens.every((t) => n._hay.includes(t))).slice(0, 6);
      const encCmdEntries = []
        .concat(matchedBosses.map((b) => ({
          type: 'enc',
          view: 'bosses',
          archived: b.archived,
          value: b.name,
          title: b.name + '（' + b.bossName + '）',
          sub: b.roundName + ' / ' + b.faction,
          tag: '首领',
          iconHtml: renderIconAsset(b.icon, 'cmd-mini-icon', '', 26, 16),
        })))
        .concat(matchedStages.map((s) => ({
          type: 'enc',
          view: 'stages',
          archived: s.archived,
          value: s.name,
          title: s.name,
          sub: s.roundName + ' / ' + s.faction + ' / ' + s.duration + ' 秒',
          tag: '普通关卡',
        })))
        .concat(matchedBonus.map((br) => ({
          type: 'enc',
          view: 'bonus',
          archived: br.archived,
          value: br.name,
          title: br.name,
          sub: br.roundName + ' / ' + br.duration + ' 秒',
          tag: '奖励关卡',
          iconHtml: renderIconAsset(br.icon, 'cmd-mini-icon', '', 24, 24),
        })))
        .concat(matchedNpcs.map((n) => ({
          type: 'enc',
          view: 'intermission',
          archived: false,
          value: n.name,
          title: n.name,
          sub: n.categoryLabel ? n.categoryLabel + ' / ' + n.roundsText : '可选目标营救 VIP',
          tag: 'NPC',
          iconHtml: renderIconAsset(n.icon, 'cmd-mini-icon', 'cmd-mini-svg', 24, 24),
        })));
      if (encCmdEntries.length) {
        groups.push({ title: '关卡、首领与关底事件', entries: encCmdEntries });
      }

      const matchedUnits = Object.values(ENEMY_UNITS).filter((u) => tokens.every((t) => u._hay.includes(t))).slice(0, 6);
      if (matchedUnits.length) {
        groups.push({
          title: '怪物单位',
          entries: matchedUnits.map((u) => ({
            type: 'unit',
            value: u.key,
            title: u.name,
            sub: u.role + ' / 生命 ' + formatNumber(u.hp) + ' / ' + (u.abilities ? u.abilities.length : 0) + ' 项技能',
            tag: '怪物',
          })),
        });
      }
      const matchedAchs = ACHIEVEMENTS.filter((a) => tokens.every((t) => a._hay.includes(t))).slice(0, 6);
      if (matchedAchs.length) {
        groups.push({
          title: '成就',
          entries: matchedAchs.map((a) => ({
            type: 'ach',
            value: a.desc,
            title: a.desc,
            sub: '#' + a.id + ' ' + (ACH_GROUP_LABELS[a.group] || '') + ' / ' + (completedAchievements.has(a.key) ? '已完成' : '未完成'),
            tag: '成就',
          })),
        });
      }

      const matchedEquip = EQUIPMENT
        .filter((eq) => tokens.every((t) => eq._hay.includes(t)))
        .sort((a, b) => (scoreEquipSearch(b, tokens) - scoreEquipSearch(a, tokens)) || (b.cost - a.cost))
        .slice(0, 10);
      const hasStrongEquipHit = matchedEquip.length > 0 && scoreEquipSearch(matchedEquip[0], tokens) >= 40;
      const equipGroupObj = matchedEquip.length ? {
        title: '装备与合成配方',
        entries: matchedEquip.map((eq) => {
          const sub = equipmentVariantSubtitle(eq);
          return {
            type: 'equip',
            value: eq.key,
            title: sub ? eq.name + '（' + sub + '）' : eq.name,
            sub: (EQUIP_KIND_LABELS[eq.kind] || '') + (eq.cost ? ' / ' + (referencePrice(eq) ? '配置标价 ' : '') + formatNumber(eq.cost) + ' 金' : '') + (eq.heroPools && eq.heroPools.length ? ' / ' + eq.heroPools.length + ' 英雄池' : ''),
            tag: '装备',
            iconHtml: renderIconAsset(eq.icon, 'cmd-mini-icon', '', 26, 20),
          };
        }),
      } : null;
      if (equipGroupObj && hasStrongEquipHit) {
        groups.unshift(equipGroupObj);
      } else if (equipGroupObj) {
        groups.push(equipGroupObj);
      }

      const scored = [];
      for (let i = 0; i < DATA.items.length; i++) {
        const it = DATA.items[i];
        if (!tokens.every((t) => it._hay.includes(t))) continue;
        let score = 0;
        const nameLower = (it.name + ' ' + (it.en || '')).toLowerCase();
        if (tokens.every((t) => nameLower.includes(t))) score += 20;
        if (it.cat === 'souvenir_effect') score += 12;
        else if (['antique', 'tarot', 'event', 'blessing', 'item_socket'].includes(it.cat)) score += 8;
        else if (it.cat === 'hero_skill') score += 4;
        scored.push({ it, score, idx: i });
      }
      scored.sort((a, b) => b.score - a.score || a.idx - b.idx);
      const matchedItems = scored.slice(0, 20).map((x) => x.it);

      if (matchedItems.length) {
        groups.push({
          title: '强化与纪念品条目',
          entries: matchedItems.map((it) => {
            const catObj = catById.get(it.cat);
            const hName = it.hero || it.refHero || '';
            const subParts = [];
            if (hName) subParts.push(hName);
            if (it.target) subParts.push(it.target);
            return {
              type: 'item',
              value: it.id,
              title: it.name,
              sub: subParts.join(' / ') || (it.desc ? (it.desc === ICU_LUCKY_RAW ? ICU_LUCKY_READABLE : it.desc).slice(0, 48) : ''),
              tag: catObj ? catObj.name : it.cat,
              iconHtml: renderMiniItemIcon(it),
            };
          }),
        });
      }
    }

    if (!groups.length) {
      dom.cmdResults.innerHTML = '<p class="empty-state-desc">无匹配结果。</p>';
      dom.cmdStatus.textContent = '0 条';
      return;
    }

    let flatIdx = 0;
    dom.cmdResults.innerHTML = groups.map((g) => {
      const listHtml = g.entries.map((e) => {
        const idx = flatIdx++;
        cmdListItems.push(e);
        return (
          '<li>' +
            '<button type="button" class="cmd-item' + (idx === 0 ? ' is-active' : '') + '" role="option" aria-selected="' + (idx === 0 ? 'true' : 'false') + '" data-cmd-idx="' + idx + '">' +
              '<span class="cmd-item-left">' +
                (e.iconHtml || '') +
                '<span class="cmd-item-main">' +
                  '<span class="cmd-item-title">' + highlightText(e.title, tokens) + '</span>' +
                  (e.sub ? '<span class="cmd-item-sub">' + highlightText(e.sub, tokens) + '</span>' : '') +
                '</span>' +
              '</span>' +
              '<span class="cmd-item-tag">' + esc(e.tag) + '</span>' +
            '</button>' +
          '</li>'
        );
      }).join('');
      return '<div><p class="cmd-group-title">' + esc(g.title) + '</p><ul class="cmd-list">' + listHtml + '</ul></div>';
    }).join('');

    dom.cmdStatus.textContent = '共 ' + cmdListItems.length + ' 条候选';
  }

  function updateCmdActive(nextIdx) {
    if (!cmdListItems.length) return;
    cmdActiveIndex = (nextIdx + cmdListItems.length) % cmdListItems.length;
    const btns = dom.cmdResults.querySelectorAll('[data-cmd-idx]');
    btns.forEach((b, idx) => {
      const active = idx === cmdActiveIndex;
      b.classList.toggle('is-active', active);
      b.setAttribute('aria-selected', active ? 'true' : 'false');
      if (active) b.scrollIntoView({ block: 'nearest' });
    });
  }

  function executeCmdEntry(entry) {
    if (!entry) return;
    if (dom.cmdDialog.open) dom.cmdDialog.close();
    if (entry.type === 'nav') {
      state.view = entry.value;
      if (state.view === 'overview') { state.rosterFilter = ''; state.q = ''; }
      if (state.view === 'hidden-mechanics') { setHiddenMechanicsCategory(); state.q = ''; }
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
    } else if (entry.type === 'cat') {
      state.view = 'cat';
      state.cat = entry.value;
      state.hero = '';
      state.skill = '';
      state.scope = 'all';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
    } else if (entry.type === 'hero') {
      state.view = 'hero';
      state.hero = entry.value;
      state.heroSection = 'all';
      state.q = '';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
    } else if (entry.type === 'unowned_antiques') {
      state.view = 'cat';
      state.cat = 'antique';
      state.antiqueOwned = 'unowned';
      state.antiqueScope = entry.value === 'ach' ? 'ach' : 'all';
      state.hero = '';
      state.q = '';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
    } else if (entry.type === 'hm') {
      openHiddenMechanicsResult(entry.value, entry.query);
    } else if (entry.type === 'ach') {
      state.view = 'achievements';
      state.achStatus = 'all';
      state.achGroup = 'all';
      state.q = entry.value;
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
    } else if (entry.type === 'enc') {
      state.view = entry.view;
      state.stageAct = 'all';
      state.stageFaction = 'all';
      state.bossAct = 'all';
      state.bonusAct = 'all';
      state.interTab = 'all';
      if (entry.archived) {
        if (entry.view === 'stages') state.stageArchived = true;
        else if (entry.view === 'bosses') state.bossArchived = true;
        else if (entry.view === 'bonus') state.bonusArchived = true;
      }
      state.q = entry.value;
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
    } else if (entry.type === 'unit') {
      openUnitInspector(entry.value, false);
    } else if (entry.type === 'equip') {
      openEquipmentInspector(entry.value, false);
    } else if (entry.type === 'item') {
      const it = itemById.get(entry.value);
      if (!it) return;
      state.view = 'cat';
      state.cat = it.cat;
      state.hero = it.hero || '';
      state.skill = '';
      state.scope = 'all';
      state.q = '';
      if (it.cat === 'blessing') activeBlessingItemId = it.id;
      writeHash(true);
      renderApp();
      openInspector(it.id, false);
    }
  }

  // ==================== PINNED BUILD TRAY ====================

  function renderPinsBody() {
    const items = Array.from(pinnedIds).map((id) => itemById.get(id)).filter(Boolean);
    dom.pinsCopyBtn.disabled = items.length === 0;
    dom.pinsClearBtn.disabled = items.length === 0;

    if (!items.length) {
      dom.pinsBody.innerHTML =
        (lastClearedPins && lastClearedPins.length
          ? '<div class="status-banner"><span>已清空 ' + lastClearedPins.length + ' 条收藏。</span><button type="button" class="btn btn--quiet" id="pins-undo-btn">撤销</button></div>'
          : '') +
        '<div class="empty-state">' +
          '<h3 class="empty-state-title">暂无收藏</h3>' +
          '<p class="empty-state-desc">在条目上点击“收藏”即可加入清单。</p>' +
        '</div>';
      const undoBtn = document.getElementById('pins-undo-btn');
      if (undoBtn) {
        undoBtn.addEventListener('click', () => {
          lastClearedPins.forEach((id) => pinnedIds.add(id));
          lastClearedPins = null;
          savePins();
          renderPinsBody();
          syncPinButtonsInDom();
        });
      }
      return;
    }

    dom.pinsBody.innerHTML =
      '<div class="relation-list">' +
        items.map((it) => {
          const catObj = catById.get(it.cat);
          const hName = it.hero || it.refHero || '';
          const metaParts = [catObj ? catObj.name : it.cat];
          if (hName) metaParts.push(hName);
          if (it.target) metaParts.push(it.target);
          return (
            '<div class="relation-btn">' +
              '<div class="relation-btn-head">' +
                '<span class="rel-head-left">' +
                  renderMiniItemIcon(it) +
                  '<button type="button" class="table-link-btn" data-pins-jump="' + esc(it.id) + '">' + esc(it.name) + '</button>' +
                '</span>' +
                '<button type="button" class="btn btn--quiet" data-pins-remove="' + esc(it.id) + '">移除</button>' +
              '</div>' +
              '<span class="relation-btn-desc">' + esc(metaParts.join(' / ')) + '</span>' +
            '</div>'
          );
        }).join('') +
      '</div>';
  }

  function syncPinButtonsInDom() {
    document.querySelectorAll('[data-pin]').forEach((btn) => {
      const id = btn.getAttribute('data-pin');
      const on = pinnedIds.has(id);
      btn.setAttribute('aria-pressed', on ? 'true' : 'false');
      btn.textContent = on ? '已收藏' : '收藏';
    });
    const activePinId = state.item || (state.equip && equipByKey.get(state.equip) ? equipByKey.get(state.equip).excelId : '');
    if (activePinId) {
      const on = pinnedIds.has(activePinId);
      dom.inspectorPinBtn.setAttribute('aria-pressed', on ? 'true' : 'false');
      dom.inspectorPinBtn.textContent = on ? '已收藏' : '收藏';
    }
  }

  function togglePin(id) {
    if (!itemById.has(id)) return;
    if (pinnedIds.has(id)) pinnedIds.delete(id);
    else pinnedIds.add(id);
    lastClearedPins = null;
    savePins();
    syncPinButtonsInDom();
    if (dom.pinsDialog.open) renderPinsBody();
  }

  // ==================== MAIN RENDER ====================

  let updateSizeObserver;
  const updateKinds = {added:'新增', changed:'调整', removed:'移出'};
  const selectedUpdateKinds = new Map();
  function renderGameUpdates() {
    function changeRow(c) {
      if (c.before != null) return '<div class="delta-values"><span>' + esc(c.label) + '</span><span class="delta-pair"><span>' +
        esc(c.before) + '</span> → <b>' + esc(c.after) + '</b></span></div>';
      return '<div class="delta-note"><small>' + esc(c.label) + '</small>' + (c.terms
        ? '<ul>' + c.terms.map(t => '<li>' + esc(t) + '</li>').join('') + '</ul>'
        : '<span>' + esc(c.text) + '</span>') + '</div>';
    }
    function changeTable(e, s, kind) {
      const objects = s.objects.map(o => ({...o, changes:o.changes.filter(c => c.kind === kind)})).filter(o => o.changes.length);
      if (!objects.length) return '';
      const id = 'delta-' + e.build + '-' + kind + '-' + s.id, isHeroes = s.id === 'heroes';
      const owners = isHeroes ? [...new Set(objects.map(o => o.owner))] : [];
      return '<p>' + esc(s.intro[kind]) + '</p>' + (kind === 'added' && isHeroes && e.heroes?.length ? '<div class="update-heroes">' + e.heroes.map(h =>
          '<a href="#view=hero&amp;hero=' + encodeURIComponent(h.name) + '">' + renderIconAsset(h.icon, 'update-portrait', '', 80, 45) +
          '<span><strong>' + esc(h.name) + '</strong><small>' + esc(h.info) + '</small></span></a>').join('') + '</div>' : '') +
        (owners.length ? '<div class="delta-section-head"><label>筛选英雄 <select><option value="">全部英雄</option>' +
          owners.map(h=>'<option>'+esc(h)+'</option>').join('') + '</select></label><span>数值顺序：普通 / 罕见 / 稀有 / 传说</span></div>' : '') +
        '<table class="delta-table" id="' + esc(id) + '" aria-label="' + esc(s.title) + '：' + updateKinds[kind] + '"><thead><tr><th scope="col">' +
        esc(({heroes:'英雄 / 技能',souvenirs:'纪念品',equipment:'装备 / 成就',events:'关卡 / 奇遇'})[s.id] || '项目') +
        '</th><th scope="col">本次改动</th></tr></thead><tbody>' + objects.map(o => '<tr data-owner="' + esc(o.owner) + '"><th scope="row"><div class="delta-object">' +
          renderIconAsset(o.icon,'delta-icon','',30,30) + '<span>' + (o.owner ? '<small>' + esc(o.owner) + '</small>' : '') +
          (o.bossDetails ? '<a href="#view=bosses&amp;q=' + encodeURIComponent(o.name) + '">' + esc(o.name) + ' ↗</a>' : esc(o.name)) + '</span></div></th><td>' + o.changes.map(changeRow).join('') +
          '</td></tr>').join('') + '</tbody></table><div class="delta-controls" hidden><span aria-live="polite"></span><button type="button" ' +
        'aria-controls="' + esc(id) + '" aria-expanded="false">展开全部</button></div>';
    }
    function section(e,s) {
      const panels = Object.keys(updateKinds).map(k => ({k,html:changeTable(e,s,k)})).filter(p=>p.html);
      const key = e.build + '-' + s.id, id = k => 'changes-' + key + '-' + k;
      const switchable = s.objects.length > 5 && panels.length > 1;
      const current = selectedUpdateKinds.get(key) || panels[0].k;
      return '<section class="update-section" data-delta="' + esc(s.id) + '" data-key="' + esc(key) + '"><h3>' + esc(s.title) + '</h3>' +
        (switchable ? '<div class="delta-kinds" role="group" aria-label="' + esc(s.title) + '的改动类别">' + panels.map(({k}) =>
          '<button type="button" data-kind="' + k + '" aria-pressed="' + (k === current) + '" aria-controls="' + esc(id(k)) + '">' +
          updateKinds[k] + '</button>').join('') + '</div>' : '') +
        panels.map(({k,html}) => '<div class="delta-panel" id="' + esc(id(k)) + '" data-kind="' + k +
          '" role="region" aria-label="' + esc(s.title) + '：' + updateKinds[k] + '"' + (switchable && k !== current ? ' hidden' : '') + '>' +
          (switchable ? '' : '<h4>' + updateKinds[k] + '</h4>') + html + '</div>').join('') + '</section>';
    }
    dom.viewRoot.innerHTML = '<header class="view-header"><h1>内容更新</h1></header>' +
      '<div class="update-history">' + DATA.gameUpdates.map(e => '<article class="update-entry" data-build="' + esc(e.build) + '">' +
        '<header><div class="update-dateline"><time datetime="' + esc(e.date) + '">' + esc(e.date) + '</time><span>Build ' + esc(e.build) + '</span></div>' +
        '<h2>' + esc(e.title) + '</h2><p class="update-intro">' + esc(e.intro) + '</p></header>' +
        (e.totals?.length ? '<dl class="update-totals">' + e.totals.map(([label, before, after]) =>
          '<div><dt>' + esc(label) + '</dt><dd><span>' + esc(String(before)) + '</span> → <strong>' + esc(String(after)) + '</strong></dd></div>').join('') + '</dl>' : '') +
        (e.affixSummary ? '<p class="delta-summary">' + esc(e.affixSummary) + '</p>' : '') +
        e.sections.map(s => section(e,s)).join('') +
        '<footer class="update-source"><a href="' + esc(e.source) + '" target="_blank" rel="noopener noreferrer">Valve 更新公告 ↗</a><p>' +
        esc(e.comparison) + '</p></footer></article>').join('') + '</div>';

    // 按实际行高保留完整的技能或物品；换屏宽或筛选后重新计算，不在一项改动中间截断。
    const layouts = new Map();
    updateSizeObserver = new ResizeObserver(entries => {
      for (const {target, contentRect} of entries) layouts.get(target)?.resize(contentRect.width);
    });
    for (const block of dom.viewRoot.querySelectorAll('.delta-panel')) {
      const table = block.querySelector('table'), rows = Array.from(table.tBodies[0].rows);
      const controls = block.querySelector('.delta-controls'), button = controls.querySelector('button'), select = block.querySelector('select');
      let expanded = false, width = 0;
      function layout() {
        const visible = rows.filter(r => !select?.value || r.dataset.owner === select.value);
        for (const r of rows) r.hidden = !!select?.value && r.dataset.owner !== select.value;
        const top = table.getBoundingClientRect().top;
        const end = visible.length <= 5 ? -1 : visible.findIndex(r => r.getBoundingClientRect().bottom - top > 320);
        const count = end < 0 ? visible.length : Math.max(1, end);
        if (!expanded) for (const r of visible.slice(count)) r.hidden = true;
        controls.hidden = count >= visible.length;
        controls.querySelector('span').textContent = '已显示 ' + (expanded ? visible.length : count) + ' / ' + visible.length + ' 项';
        button.setAttribute('aria-expanded', String(expanded));
        button.textContent = expanded ? '收起表格 ↑' : '展开全部 ' + visible.length + ' 项 ↓';
      }
      button.onclick = () => {
        expanded = !expanded; layout();
        if (!expanded && table.getBoundingClientRect().top < 0) block.scrollIntoView({block:'start'});
      };
      if (select) select.onchange = () => { expanded = false; layout(); };
      layouts.set(block,{resize(w) { if (w > 0 && w !== width) { width = w; layout(); } }});
      layouts.get(block).resize(block.getBoundingClientRect().width);
      updateSizeObserver.observe(block);
    }
    for (const group of dom.viewRoot.querySelectorAll('.update-section')) {
      const buttons = group.querySelectorAll('.delta-kinds button');
      for (const button of buttons) button.onclick = () => {
        const kind = button.dataset.kind;
        selectedUpdateKinds.set(group.dataset.key, kind);
        for (const b of buttons) b.setAttribute('aria-pressed', String(b === button));
        for (const panel of group.querySelectorAll('.delta-panel')) {
          panel.hidden = panel.dataset.kind !== kind;
          if (!panel.hidden) layouts.get(panel).resize(panel.getBoundingClientRect().width);
        }
      };
    }
  }

  function renderApp() {
    updateSizeObserver?.disconnect();
    updateSizeObserver = null;
    clearChunkObserver();
    syncNavCurrent();
    const incoming = incomingShare();
    document.body.classList.toggle('is-builder-view', state.view === 'builder' && !incoming);
    if (state.view === 'builder') dom.backTopBtn.hidden = true;

    if (incoming) renderSharedPreview(incoming);
    else if (state.view === 'updates') renderGameUpdates();
    else if (state.view === 'overview') renderHeroOverview();
    else if (state.view === 'overlay-guide') dom.viewRoot.replaceChildren(document.getElementById('overlay-guide').content.cloneNode(true));
    else if (state.view === 'plaza') renderPlaza();
    else if (state.view === 'report') renderReportView();
    else if (state.view === 'builder') renderBuilderView();
    else if (state.view === 'equipment') renderEquipmentView();
    else if (state.view === 'all') renderAllView();
    else if (state.view === 'hero') renderHeroDossierView();
    else if (state.view === 'details') renderDetailsMatrixView();
    else if (state.view === 'achievements') renderAchievementsView();
    else if (state.view === 'mechanics') renderMechanicsView();
    else if (state.view === 'hidden-mechanics') renderHiddenMechanicsView();
    else if (state.view === 'stages') renderStagesView();
    else if (state.view === 'bosses') renderBossesView();
    else if (state.view === 'bonus') renderBonusView();
    else if (state.view === 'intermission') renderIntermissionView();
    else renderCategoryView();

    if (state.item && itemById.has(state.item)) {
      openInspector(state.item, false);
    } else if (state.equip && equipByKey.has(state.equip)) {
      openEquipmentInspector(state.equip, false);
    } else if (dom.inspectorDialog.open) {
      dom.inspectorDialog.close();
      inspectorHistory = [];
    }
  }

  // ==================== EVENT WIRING ====================

  dom.sidebar.addEventListener('click', (e) => {
    const viewBtn = e.target.closest('[data-nav]');
    if (viewBtn) {
      state.view = viewBtn.getAttribute('data-nav');
      state.item = '';
      state.equip = '';
      if (['updates', 'overview', 'overlay-guide', 'hidden-mechanics', 'builder', 'stages', 'bosses', 'bonus', 'intermission'].includes(state.view)) state.q = '';
      if (state.view === 'overview') state.rosterFilter = '';
      if (state.view === 'hidden-mechanics') setHiddenMechanicsCategory();
      writeHash(true);
      renderApp();
      closeMobileSidebar();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const catBtn = e.target.closest('[data-cat-nav]');
    if (catBtn) {
      state.view = 'cat';
      state.cat = catBtn.getAttribute('data-cat-nav');
      state.hero = '';
      state.skill = '';
      state.scope = 'all';
      state.antiqueOwned = 'all';
      state.antiqueScope = 'all';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      closeMobileSidebar();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const heroBtn = e.target.closest('[data-hero-nav]');
    if (heroBtn) {
      state.view = 'hero';
      state.hero = heroBtn.getAttribute('data-hero-nav');
      state.heroSection = 'all';
      state.q = '';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      closeMobileSidebar();
      window.scrollTo({ top: 0, behavior: 'auto' });
    }
  });

  dom.heroRailFilter.addEventListener('input', () => renderHeroRail(dom.heroRailFilter.value));

  dom.brandHome.addEventListener('click', (e) => {
    e.preventDefault();
    state.view = 'overview';
    state.rosterFilter = '';
    state.q = '';
    state.item = '';
    state.equip = '';
    writeHash(true);
    renderApp();
    window.scrollTo({ top: 0, behavior: 'auto' });
  });

  dom.viewRoot.addEventListener('click', (e) => {
    // Builder interactive controls
    const removeSlotBtn = e.target.closest('[data-remove-slot]');
    if (removeSlotBtn) {
      e.stopPropagation();
      removeBuildSlot(parseInt(removeSlotBtn.getAttribute('data-remove-slot'), 10));
      renderBuilderView();
      return;
    }

    const invSlotEl = e.target.closest('[data-inv-slot]');
    if (invSlotEl) {
      const sIdx = parseInt(invSlotEl.getAttribute('data-inv-slot'), 10);
      buildState.activeSlot = sIdx;
      buildState.targetSocket = null;
      buildState.showTotalsPane = false;
      if (!buildState.slots[sIdx]) {
        buildState.libMode = 'equip';
        if (!isDesktopLayout()) buildState.mobilePane = 'library';
      }
      saveBuildState();
      renderBuilderView();
      return;
    }

    const targetSockBtn = e.target.closest('[data-target-socket]');
    if (targetSockBtn) {
      const kIdx = parseInt(targetSockBtn.getAttribute('data-target-socket'), 10);
      buildState.targetSocket = buildState.targetSocket === kIdx ? null : kIdx;
      buildState.libMode = 'affix';
      renderBuilderView();
      return;
    }

    const openEquipBtn = e.target.closest('[data-builder-open-equip]');
    if (openEquipBtn) {
      buildState.libMode = 'equip';
      buildState.mobilePane = 'library';
      renderBuilderView();
      return;
    }

    const openSvBtn = e.target.closest('[data-builder-open-souvenir]');
    if (openSvBtn) {
      buildState.libMode = 'souvenir';
      buildState.mobilePane = 'library';
      renderBuilderView();
      return;
    }

    const treeModeBtn = e.target.closest('[data-builder-tree-mode]');
    if (treeModeBtn) {
      buildState.treeMode = normalizeTreeMode(treeModeBtn.getAttribute('data-builder-tree-mode'));
      saveBuildState();
      renderBuilderView();
      return;
    }

    const chosenStatBtn = e.target.closest('[data-slot-chosen-stat]');
    if (chosenStatBtn) {
      const sl = buildState.slots[buildState.activeSlot];
      if (sl && sl.itemKey === 'item_treads_of_ermacor') {
        const next = normalizeChosenStat(sl.itemKey, chosenStatBtn.getAttribute('data-slot-chosen-stat'));
        if (next) sl.chosenStat = next;
        else delete sl.chosenStat;
        saveBuildState();
        renderBuilderView();
      }
      return;
    }

    const addSvBtn = e.target.closest('[data-builder-add-souvenir]');
    if (addSvBtn) {
      const sid = addSvBtn.getAttribute('data-builder-add-souvenir');
      if (sid && itemById.get(sid)?.cat === 'souvenir_effect') {
        const cur = normalizeBuildSouvenirs(buildState.souvenirs);
        if (!cur.includes(sid) && cur.length < 12) {
          cur.push(sid);
          buildState.souvenirs = cur;
          saveBuildState();
          renderBuilderView();
        }
      }
      return;
    }

    const remSvBtn = e.target.closest('[data-builder-remove-souvenir]');
    if (remSvBtn) {
      const sid = remSvBtn.getAttribute('data-builder-remove-souvenir');
      buildState.souvenirs = normalizeBuildSouvenirs(buildState.souvenirs).filter((x) => x !== sid);
      if (!buildState.souvenirs.length) buildState.onlySelectedSouvenirAffixes = false;
      saveBuildState();
      renderBuilderView();
      return;
    }

    const focusSvBtn = e.target.closest('[data-builder-focus-souvenir]');
    if (focusSvBtn) {
      const sid = focusSvBtn.getAttribute('data-builder-focus-souvenir');
      const sv = itemById.get(sid);
      buildState.libMode = 'affix';
      buildState.paletteTab = 'souvenir_affix';
      buildState.onlySelectedSouvenirAffixes = true;
      buildState.paletteQuery = sv ? (sv.locName || sv.name) : '';
      buildState.mobilePane = 'library';
      renderBuilderView();
      return;
    }

    const svTabBtn = e.target.closest('[data-builder-svtab]');
    if (svTabBtn) {
      buildState.souvenirTab = svTabBtn.getAttribute('data-builder-svtab') || 'hero_main';
      renderBuilderView();
      return;
    }

    if (e.target.closest('[data-builder-sv-only]')) {
      buildState.onlySelectedSouvenirAffixes = !buildState.onlySelectedSouvenirAffixes;
      renderBuilderView();
      return;
    }

    const libModeBtn = e.target.closest('[data-builder-libmode]');
    if (libModeBtn) {
      buildState.libMode = libModeBtn.getAttribute('data-builder-libmode');
      renderBuilderView();
      return;
    }

    const mpaneBtn = e.target.closest('[data-builder-mpane]');
    if (mpaneBtn) {
      buildState.mobilePane = mpaneBtn.getAttribute('data-builder-mpane');
      renderBuilderView();
      return;
    }

    const totalsToggle = e.target.closest('[data-builder-toggle-totals]');
    if (totalsToggle) {
      buildState.showTotalsPane = totalsToggle.getAttribute('data-builder-toggle-totals') === '1';
      if (buildState.showTotalsPane && !isDesktopLayout()) buildState.mobilePane = 'tooltip';
      renderBuilderView();
      if (buildState.showTotalsPane) jumpInBuilder('.builder-pane--tooltip');
      return;
    }

    const libToggle = e.target.closest('[data-builder-toggle-library]');
    if (libToggle) {
      buildState.showLibraryPane = libToggle.getAttribute('data-builder-toggle-library') === '1';
      if (buildState.showLibraryPane) scrollBeforeLibrary=dom.viewRoot.querySelector('.builder-workarea').scrollTop;
      renderBuilderView();
      if (buildState.showLibraryPane) jumpInBuilder('.builder-library-panel');
      else {
        dom.viewRoot.querySelector('.builder-workarea').scrollTop=scrollBeforeLibrary;
        dom.viewRoot.querySelector('.builder-bar [data-builder-toggle-library]')?.focus({preventScroll:true});
      }
      return;
    }

    const libHeroBtn = e.target.closest('[data-builder-lib-hero]');
    if (libHeroBtn) {
      buildState.libraryHero = libHeroBtn.getAttribute('data-builder-lib-hero') || '';
      renderBuilderView();
      return;
    }

    const loadSavedBtn = e.target.closest('[data-load-saved-build]');
    if (loadSavedBtn) {
      const id = loadSavedBtn.getAttribute('data-load-saved-build');
      const found = savedBuilds.find((b) => b.id === id);
      if (found) {
        buildState.hero = heroByName.has(found.hero) ? found.hero : buildState.hero;
        buildState.level = heroLevel(found.level);
        buildState.slots = cloneBuildSlots(found.slots, true);
        while (buildState.slots.length < MAX_BUILD_SLOTS) buildState.slots.push(null);
        buildState.souvenirs = normalizeBuildSouvenirs(found.souvenirs);
        buildState.treeMode = normalizeTreeMode(found.treeMode);
        const firstIdx = buildState.slots.findIndex(Boolean);
        buildState.activeSlot = firstIdx >= 0 ? firstIdx : 0;
        buildState.activeBuildId = found.id;
        buildState.buildName = found.name;
        buildState.showTotalsPane = false;
        buildState.showLibraryPane = false;
        buildState.targetSocket = null;
        pendingUndoBuildDraft = null;
        buildNotice = '已载入Build：' + found.name + '。';
        saveBuildState();
        renderBuilderView();
        jumpInBuilder('.hero-hud');
      }
      return;
    }

    const dupSavedBtn = e.target.closest('[data-dup-saved-build]');
    if (dupSavedBtn) {
      const id = dupSavedBtn.getAttribute('data-dup-saved-build');
      const found = savedBuilds.find((b) => b.id === id);
      if (found) {
        const copy = {
          id: 'b-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2, 6),
          name: (found.name + ' 副本').slice(0, 48),
          hero: found.hero,
          level: heroLevel(found.level),
          slots: cloneBuildSlots(found.slots),
          souvenirs: normalizeBuildSouvenirs(found.souvenirs),
          treeMode: normalizeTreeMode(found.treeMode),
          updatedAt: Date.now(),
        };
        savedBuilds.unshift(copy);
        persistSavedBuilds();
        buildNotice = '已复制Build：' + copy.name + '。';
        renderBuilderView();
      }
      return;
    }

    const delSavedBtn = e.target.closest('[data-del-saved-build]');
    if (delSavedBtn) {
      const id = delSavedBtn.getAttribute('data-del-saved-build');
      const found = savedBuilds.find((b) => b.id === id);
      savedBuilds = savedBuilds.filter((b) => b.id !== id);
      if (buildState.activeBuildId === id) buildState.activeBuildId = null;
      persistSavedBuilds();
      if (found) buildNotice = '已删除Build：' + found.name + '。';
      renderBuilderView();
      return;
    }

    const bJumpSlot = e.target.closest('[data-builder-jump-slot]');
    if (bJumpSlot) {
      const idx = parseInt(bJumpSlot.getAttribute('data-builder-jump-slot'), 10);
      if (idx >= 0 && idx < MAX_BUILD_SLOTS) {
        buildState.activeSlot = idx;
        buildState.showTotalsPane = false;
        saveBuildState();
        renderBuilderView();
      }
      return;
    }

    // Match Report interactions
    const repSelBtn = e.target.closest('[data-report-select]');
    if (repSelBtn) {
      const mid = repSelBtn.getAttribute('data-report-select');
      const rep = reportState.reports.find((r) => r.matchId === mid);
      if (rep) {
        reportState.activeMatchId = rep.matchId;
        const p = rep.players.find((x) => x.slot === reportState.activeSlot) || rep.players[0];
        reportState.activeSlot = p ? p.slot : 0;
        reportState.highlightedSlot = null;
        renderReportView();
      }
      return;
    }

    const repDelBtn = e.target.closest('[data-report-delete]');
    if (repDelBtn) {
      const mid = repDelBtn.getAttribute('data-report-delete');
      reportState.reports = reportState.reports.filter((r) => r.matchId !== mid);
      if (reportState.activeMatchId === mid) {
        reportState.activeMatchId = reportState.reports[0] ? reportState.reports[0].matchId : '';
      }
      persistReports();
      renderReportView();
      return;
    }

    const repPlayerBtn = e.target.closest('[data-report-player]');
    if (repPlayerBtn) {
      reportState.activeSlot = parseInt(repPlayerBtn.getAttribute('data-report-player'), 10);
      reportState.highlightedSlot = null;
      renderReportView();
      return;
    }

    const repTabBtn = e.target.closest('[data-report-tab]');
    if (repTabBtn) {
      reportState.activeTab = repTabBtn.getAttribute('data-report-tab') || 'loadout';
      renderReportView();
      return;
    }

    const repJumpBtn = e.target.closest('[data-report-jump-slot]');
    if (repJumpBtn) {
      const recIdx = parseInt(repJumpBtn.getAttribute('data-report-jump-slot'), 10);
      reportState.highlightedSlot = recIdx;
      renderReportView();
      requestAnimationFrame(() => {
        const el = document.getElementById('report-slot-' + recIdx);
        if (el) el.scrollIntoView({ behavior: 'smooth', block: 'center' });
      });
      return;
    }

    const sockMoveBtn = e.target.closest('[data-sock-move]');
    if (sockMoveBtn) {
      const [idxStr, deltaStr] = sockMoveBtn.getAttribute('data-sock-move').split(':');
      const idx = parseInt(idxStr, 10);
      const delta = parseInt(deltaStr, 10);
      swapOrMoveSocket(buildState.activeSlot, idx, idx + delta);
      renderBuilderView();
      return;
    }

    const sockDupBtn = e.target.closest('[data-sock-dup]');
    if (sockDupBtn) {
      const idx = parseInt(sockDupBtn.getAttribute('data-sock-dup'), 10);
      const sl = buildState.slots[buildState.activeSlot];
      if (sl && sl.sockets[idx]) {
        socketAffixIntoSlot(buildState.activeSlot, -1, sl.sockets[idx].id, sl.sockets[idx].tier);
        renderBuilderView();
      }
      return;
    }

    const sockRemBtn = e.target.closest('[data-sock-remove]');
    if (sockRemBtn) {
      const idx = parseInt(sockRemBtn.getAttribute('data-sock-remove'), 10);
      const sl = buildState.slots[buildState.activeSlot];
      if (sl && idx >= 0 && idx < sl.sockets.length) {
        sl.sockets[idx] = null;
        saveBuildState();
        renderBuilderView();
      }
      return;
    }

    const sockTierBtn = e.target.closest('[data-sock-tier]');
    if (sockTierBtn) {
      const [idxStr, tierStr] = sockTierBtn.getAttribute('data-sock-tier').split(':');
      const idx = parseInt(idxStr, 10);
      const tier = parseInt(tierStr, 10);
      const sl = buildState.slots[buildState.activeSlot];
      if (sl && sl.sockets[idx]) {
        const it = itemById.get(sl.sockets[idx].id);
        sl.sockets[idx].tier = normalizeAffixTier(it, tier);
        saveBuildState();
        renderBuilderView();
      }
      return;
    }

    const bEquipBtn = e.target.closest('[data-builder-equip]');
    if (bEquipBtn) {
      equipItemToBuild(bEquipBtn.getAttribute('data-builder-equip'), false);
      renderBuilderView();
      return;
    }

    const bReplaceBtn = e.target.closest('[data-builder-replace]');
    if (bReplaceBtn) {
      equipItemToBuild(bReplaceBtn.getAttribute('data-builder-replace'), true);
      renderBuilderView();
      return;
    }

    const quickSockBtn = e.target.closest('[data-quick-socket]');
    if (quickSockBtn) {
      socketAffixIntoSlot(
        buildState.activeSlot,
        -1,
        quickSockBtn.getAttribute('data-quick-socket'),
        parseInt(quickSockBtn.getAttribute('data-quick-tier'), 10) || 4
      );
      renderBuilderView();
      return;
    }

    const ptabBtn = e.target.closest('[data-builder-ptab]');
    if (ptabBtn) {
      buildState.pickerTab = ptabBtn.getAttribute('data-builder-ptab');
      renderBuilderView();
      return;
    }

    const paltabBtn = e.target.closest('[data-builder-paltab]');
    if (paltabBtn) {
      buildState.paletteTab = paltabBtn.getAttribute('data-builder-paltab');
      renderBuilderView();
      return;
    }

    const ptierBtn = e.target.closest('[data-builder-ptier]');
    if (ptierBtn) {
      buildState.paletteTier = parseInt(ptierBtn.getAttribute('data-builder-ptier'), 10) || 4;
      renderBuilderView();
      return;
    }

    // Cross-view jumps into Builder
    const buildHeroBtn = e.target.closest('[data-build-with-hero]');
    if (buildHeroBtn) {
      buildState.hero = buildHeroBtn.getAttribute('data-build-with-hero');
      saveBuildState();
      state.view = 'builder';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const jumpPlazaHeroBtn = e.target.closest('[data-jump-plaza-hero]');
    if (jumpPlazaHeroBtn) {
      const hName = jumpPlazaHeroBtn.getAttribute('data-jump-plaza-hero') || '';
      const rcHeroes = (DATA.reportCatalog && DATA.reportCatalog.heroes) || {};
      const matched = Object.values(rcHeroes).find((h) => h && h.n === hName);
      state.view = 'plaza';
      state.plazaHero = matched ? matched.k : '';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const addSvToBuildBtn = e.target.closest('[data-add-souvenir-to-build]');
    if (addSvToBuildBtn) {
      const svId = addSvToBuildBtn.getAttribute('data-add-souvenir-to-build') || '';
      const svHero = addSvToBuildBtn.getAttribute('data-souvenir-hero') || '';
      if (svHero && heroByName.has(svHero) && getEquippedCount() === 0) {
        buildState.hero = svHero;
      }
      if (svId && !buildState.souvenirs.includes(svId)) {
        buildState.souvenirs = normalizeBuildSouvenirs(buildState.souvenirs.concat([svId]));
        saveBuildState();
        const svIt = itemById.get(svId);
        buildNotice = '已将纪念品「' + (svIt ? (svIt.locName || svIt.name) : svId) + '」加入自组Build。';
      }
      state.view = 'builder';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const eqToBuildBtn = e.target.closest('[data-equip-to-build]');
    if (eqToBuildBtn) {
      e.stopPropagation();
      const k = eqToBuildBtn.getAttribute('data-equip-to-build');
      equipItemToBuild(k, false);
      state.view = 'builder';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const inspectEquipBtn = e.target.closest('[data-inspect-equip]');
    if (inspectEquipBtn) {
      e.stopPropagation();
      openEquipmentInspector(inspectEquipBtn.getAttribute('data-inspect-equip'), false);
      return;
    }

    const etabBtn = e.target.closest('[data-set-etab]');
    if (etabBtn) {
      state.equipTab = etabBtn.getAttribute('data-set-etab');
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-reset-equip]')) {
      state.equipTab = 'all';
      state.equipHero = '';
      state.equipSort = 'default';
      state.antiqueOwned = 'all';
      state.q = '';
      writeHash(false);
      renderApp();
      return;
    }

    const ownedToggleBtn = e.target.closest('[data-toggle-owned]');
    if (ownedToggleBtn) {
      e.stopPropagation();
      toggleAntiqueOwned(ownedToggleBtn.getAttribute('data-toggle-owned'));
      return;
    }

    const aownedBtn = e.target.closest('[data-set-aowned]');
    if (aownedBtn) {
      state.antiqueOwned = aownedBtn.getAttribute('data-set-aowned');
      writeHash(false);
      renderApp();
      return;
    }

    const ascopeBtn = e.target.closest('[data-set-ascope]');
    if (ascopeBtn) {
      state.antiqueScope = ascopeBtn.getAttribute('data-set-ascope');
      writeHash(false);
      renderApp();
      return;
    }

    const jumpUnownedBtn = e.target.closest('[data-jump-unowned-antiques]');
    if (jumpUnownedBtn) {
      e.stopPropagation();
      const mode = jumpUnownedBtn.getAttribute('data-jump-unowned-antiques');
      state.view = 'cat';
      state.cat = 'antique';
      state.antiqueOwned = 'unowned';
      state.antiqueScope = mode === 'ach' ? 'ach' : 'all';
      state.hero = '';
      state.q = '';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const achToggleBtn = e.target.closest('[data-toggle-ach]');
    if (achToggleBtn) {
      e.stopPropagation();
      toggleAchievementDone(achToggleBtn.getAttribute('data-toggle-ach'));
      return;
    }

    const astatBtn = e.target.closest('[data-set-astat]');
    if (astatBtn) {
      state.achStatus = astatBtn.getAttribute('data-set-astat');
      writeHash(false);
      renderApp();
      return;
    }

    const agroupBtn = e.target.closest('[data-set-agroup]');
    if (agroupBtn) {
      state.achGroup = agroupBtn.getAttribute('data-set-agroup');
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-reset-ach]')) {
      state.achStatus = 'all';
      state.achGroup = 'all';
      state.q = '';
      writeHash(false);
      renderApp();
      return;
    }

    const hsecBtn = e.target.closest('[data-set-hsec]');
    if (hsecBtn) {
      state.heroSection = hsecBtn.getAttribute('data-set-hsec');
      writeHash(false);
      renderApp();
      return;
    }

    // Blessing tree interactions
    const treeNode = e.target.closest('[data-tree-node]');
    if (treeNode) {
      activeBlessingItemId = treeNode.getAttribute('data-tree-node');
      toggleBlessingNode(
        treeNode.getAttribute('data-tree-track'),
        parseInt(treeNode.getAttribute('data-tree-col'), 10)
      );
      return;
    }

    const treeToggle = e.target.closest('[data-tree-toggle]');
    if (treeToggle) {
      const [tid, colStr] = treeToggle.getAttribute('data-tree-toggle').split(':');
      toggleBlessingNode(tid, parseInt(colStr, 10));
      return;
    }

    const bviewBtn = e.target.closest('[data-set-bview]');
    if (bviewBtn) {
      state.blessingView = bviewBtn.getAttribute('data-set-bview');
      writeHash(false);
      renderApp();
      return;
    }

    const pinBtn = e.target.closest('[data-pin]');
    if (pinBtn) {
      e.stopPropagation();
      togglePin(pinBtn.getAttribute('data-pin'));
      return;
    }

    const heroBtn = e.target.closest('[data-jump-hero]');
    if (heroBtn) {
      e.stopPropagation();
      state.view = 'hero';
      state.hero = heroBtn.getAttribute('data-jump-hero');
      state.heroSection = 'all';
      state.q = '';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const catBtn = e.target.closest('[data-jump-cat], [data-cat-nav]');
    if (catBtn) {
      e.stopPropagation();
      state.view = 'cat';
      state.cat = catBtn.getAttribute('data-jump-cat') || catBtn.getAttribute('data-cat-nav');
      state.hero = '';
      state.skill = '';
      state.scope = 'all';
      state.antiqueOwned = 'all';
      state.antiqueScope = 'all';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const signActBtn = e.target.closest('[data-dc-sign-act]');
    if (signActBtn) {
      const nextAct = signActBtn.getAttribute('data-dc-sign-act') === '1' ? 1 : 2;
      if (nextAct !== carnivalSignAct) {
        carnivalSignAct = nextAct;
        const signHost = signActBtn.closest('.dc-hanging-sign');
        if (signHost) {
          signHost.outerHTML = renderHangingCarnivalSignHtml();
          const refreshedBtn = dom.viewRoot && dom.viewRoot.querySelector('[data-dc-sign-act="' + nextAct + '"]');
          if (refreshedBtn) refreshedBtn.focus();
        }
      }
      return;
    }

    const navBtn = e.target.closest('[data-nav]');
    if (navBtn) {
      state.view = navBtn.getAttribute('data-nav');
      if (state.view === 'overview') { state.rosterFilter = ''; state.q = ''; }
      if (state.view === 'hidden-mechanics') {
        state.q = '';
        setHiddenMechanicsCategory();
      }
      if (state.view === 'plaza') state.plazaHero = '';
      if (state.view === 'stages') state.stageMode = 'list';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const jumpHmBtn = e.target.closest('[data-jump-hm-cat]');
    if (jumpHmBtn) {
      openHiddenMechanicsResult(jumpHmBtn.getAttribute('data-jump-hm-cat'), state.q);
      return;
    }

    const skillBtn = e.target.closest('[data-filter-skill]');
    if (skillBtn) {
      e.stopPropagation();
      const parts = skillBtn.getAttribute('data-filter-skill').split('||');
      state.view = 'cat';
      state.cat = 'hero_skill';
      state.hero = parts[0] || '';
      state.skill = parts[1] || '';
      writeHash(true);
      renderApp();
      return;
    }

    const tierBtn = e.target.closest('[data-set-tier]');
    if (tierBtn) {
      state.tier = parseInt(tierBtn.getAttribute('data-set-tier'), 10) || 0;
      writeHash(false);
      renderApp();
      return;
    }

    const scopeBtn = e.target.closest('[data-set-scope]');
    if (scopeBtn) {
      state.scope = scopeBtn.getAttribute('data-set-scope');
      if (state.scope === 'generic') state.hero = '';
      writeHash(false);
      renderApp();
      return;
    }

    const groupBtn = e.target.closest('[data-set-group]');
    if (groupBtn) {
      state.group = groupBtn.getAttribute('data-set-group') === '1';
      writeHash(false);
      renderApp();
      return;
    }

    const tarotBtn = e.target.closest('[data-set-tarot]');
    if (tarotBtn) {
      state.tarotMode = tarotBtn.getAttribute('data-set-tarot');
      writeHash(false);
      renderApp();
      return;
    }

    const allCatBtn = e.target.closest('[data-all-cat]');
    if (allCatBtn) {
      state.allCat = allCatBtn.getAttribute('data-all-cat');
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-widen-search]')) {
      state.view = 'all';
      state.allCat = 'all';
      writeHash(true);
      renderApp();
      return;
    }

    if (e.target.closest('[data-clear-search]')) {
      state.q = '';
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-reset-all]')) {
      state.q = '';
      state.allCat = 'all';
      state.tier = 0;
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-reset-cat]')) {
      state.q = '';
      state.hero = '';
      state.skill = '';
      state.scope = 'all';
      state.tarotMode = 'all';
      state.antiqueOwned = 'all';
      state.antiqueScope = 'all';
      state.tier = 0;
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-reset-details]')) {
      state.q = '';
      state.allCat = 'all';
      state.hero = '';
      state.onlyTiers = false;
      state.detailSort = 'default';
      writeHash(false);
      renderApp();
      return;
    }

    const inspectBtn = e.target.closest('[data-inspect]');
    if (inspectBtn) {
      openInspector(inspectBtn.getAttribute('data-inspect'), false);
      return;
    }

    const mapBtn = e.target.closest('[data-inspect-map]');
    if (mapBtn) {
      e.stopPropagation();
      openMapInspector(mapBtn.getAttribute('data-inspect-map'), false);
      return;
    }

    const unitBtn = e.target.closest('[data-inspect-unit]');
    if (unitBtn) {
      e.stopPropagation();
      openUnitInspector(unitBtn.getAttribute('data-inspect-unit'), false);
      return;
    }

    const stageModeBtn = e.target.closest('[data-stage-mode]');
    if (stageModeBtn) {
      const m = stageModeBtn.getAttribute('data-stage-mode');
      state.view = 'stages';
      state.stageMode = m === 'route' ? 'route' : 'list';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const stageAscBtn = e.target.closest('[data-stage-asc]');
    if (stageAscBtn) {
      const lv = parseInt(stageAscBtn.getAttribute('data-stage-asc'), 10);
      state.stageAsc = Number.isInteger(lv) && lv >= 0 && lv <= ENDLESS_ASCENSION ? lv : 0;
      writeHash(false);
      renderApp();
      return;
    }

    const stageActBtn = e.target.closest('[data-stage-act]');
    if (stageActBtn) {
      state.stageAct = stageActBtn.getAttribute('data-stage-act');
      writeHash(false);
      renderApp();
      return;
    }

    const stageFacBtn = e.target.closest('[data-stage-faction]');
    if (stageFacBtn) {
      state.stageFaction = stageFacBtn.getAttribute('data-stage-faction');
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-stage-archived]')) {
      state.stageArchived = !state.stageArchived;
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-reset-stages]')) {
      state.stageAct = 'all';
      state.stageFaction = 'all';
      state.q = '';
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-scroll-stage-mech]')) {
      const targetEl = document.getElementById('stage-mechanics-briefing');
      if (targetEl) targetEl.scrollIntoView({ behavior: 'smooth', block: 'start' });
      return;
    }

    const scrollBossBtn = e.target.closest('[data-scroll-boss]');
    if (scrollBossBtn) {
      const targetEl = document.getElementById('boss-card-' + scrollBossBtn.getAttribute('data-scroll-boss'));
      if (targetEl) targetEl.scrollIntoView({ behavior: 'smooth', block: 'start' });
      return;
    }

    const toggleBossSkillsBtn = e.target.closest('[data-toggle-boss-skills]');
    if (toggleBossSkillsBtn) {
      const mode = toggleBossSkillsBtn.getAttribute('data-toggle-boss-skills');
      if (mode === 'all') {
        const nextCollapsed = toggleBossSkillsBtn.getAttribute('aria-pressed') !== 'true';
        toggleBossSkillsBtn.setAttribute('aria-pressed', nextCollapsed ? 'true' : 'false');
        toggleBossSkillsBtn.textContent = nextCollapsed ? '全部展开技能' : '全部收起技能';
        dom.viewRoot.querySelectorAll('.boss-card').forEach((card) => {
          card.classList.toggle('is-skills-collapsed', nextCollapsed);
          card.querySelectorAll('[data-toggle-boss-skills="card"]').forEach((btn) => {
            btn.setAttribute('aria-expanded', nextCollapsed ? 'false' : 'true');
            btn.textContent = nextCollapsed ? '展开技能' : '收起技能';
          });
        });
      } else {
        const card = toggleBossSkillsBtn.closest('.boss-card');
        if (card) {
          const nextCollapsed = !card.classList.contains('is-skills-collapsed');
          card.classList.toggle('is-skills-collapsed', nextCollapsed);
          toggleBossSkillsBtn.setAttribute('aria-expanded', nextCollapsed ? 'false' : 'true');
          toggleBossSkillsBtn.textContent = nextCollapsed ? '展开技能' : '收起技能';
        }
      }
      return;
    }

    const bossActBtn = e.target.closest('[data-boss-act]');
    if (bossActBtn) {
      state.bossAct = bossActBtn.getAttribute('data-boss-act');
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-boss-archived]')) {
      state.bossArchived = !state.bossArchived;
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-reset-bosses]')) {
      state.bossAct = 'all';
      state.q = '';
      writeHash(false);
      renderApp();
      return;
    }

    const bonusActBtn = e.target.closest('[data-bonus-act]');
    if (bonusActBtn) {
      state.bonusAct = bonusActBtn.getAttribute('data-bonus-act');
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-bonus-archived]')) {
      state.bonusArchived = !state.bonusArchived;
      writeHash(false);
      renderApp();
      return;
    }

    if (e.target.closest('[data-reset-bonus]')) {
      state.bonusAct = 'all';
      state.q = '';
      writeHash(false);
      renderApp();
      return;
    }

    const interTabBtn = e.target.closest('[data-inter-tab]');
    if (interTabBtn) {
      state.interTab = interTabBtn.getAttribute('data-inter-tab');
      writeHash(false);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    if (e.target.closest('[data-jump-elites]')) {
      state.view = 'mechanics';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      requestAnimationFrame(() => {
        const targetEl = document.getElementById('mech-elite-h');
        if (targetEl) targetEl.scrollIntoView({ behavior: 'auto', block: 'start' });
      });
      return;
    }

    const jumpAchSearchBtn = e.target.closest('[data-jump-ach-search]');
    if (jumpAchSearchBtn) {
      state.view = 'achievements';
      state.achStatus = 'all';
      state.achGroup = 'all';
      state.q = jumpAchSearchBtn.getAttribute('data-jump-ach-search') || '';
      state.item = '';
      state.equip = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }

    const jumpEncBtn = e.target.closest('[data-jump-encounter]');
    if (jumpEncBtn) {
      const parts = jumpEncBtn.getAttribute('data-jump-encounter').split(':');
      const tv = parts[0] || 'stages';
      const name = parts[1] || '';
      const isArch = parts[2] === '1';
      state.view = tv;
      state.stageAct = 'all';
      state.stageFaction = 'all';
      state.bossAct = 'all';
      state.bonusAct = 'all';
      state.interTab = 'all';
      if (isArch) {
        if (tv === 'stages') state.stageArchived = true;
        else if (tv === 'bosses') state.bossArchived = true;
        else if (tv === 'bonus') state.bonusArchived = true;
      }
      state.q = name;
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
    }
  });

  // Keyboard support for inv-slot buttons
  dom.viewRoot.addEventListener('keydown', (e) => {
    if (e.key === 'Enter' || e.key === ' ') {
      const invSlotEl = e.target.closest('[data-inv-slot]');
      if (invSlotEl && e.target === invSlotEl) {
        e.preventDefault();
        buildState.activeSlot = parseInt(invSlotEl.getAttribute('data-inv-slot'), 10);
        saveBuildState();
        renderBuilderView();
      }
    }
  });

  dom.globalSearch.addEventListener('input', () => {
    const val = dom.globalSearch.value;
    dom.searchClear.hidden = !val;
    clearTimeout(searchDebounce);
    searchDebounce = setTimeout(() => {
      state.q = val;
      if (val.trim() && ['updates', 'overview', 'overlay-guide', 'mechanics', 'hidden-mechanics', 'builder', 'report'].includes(state.view)) {
        state.view = 'all';
        state.allCat = 'all';
      }
      writeHash(false);
      renderApp();
    }, 85);
  });

  dom.globalSearch.addEventListener('keydown', (e) => {
    if (e.key === 'Escape' && dom.globalSearch.value) {
      e.preventDefault();
      state.q = '';
      dom.globalSearch.value = '';
      dom.searchClear.hidden = true;
      writeHash(false);
      renderApp();
    }
  });

  dom.searchClear.addEventListener('click', () => {
    state.q = '';
    dom.globalSearch.value = '';
    dom.searchClear.hidden = true;
    writeHash(false);
    renderApp();
    dom.globalSearch.focus();
  });

  dom.sidebarToggleBtn.addEventListener('click', toggleSidebar);
  dom.closeSidebarBtn.addEventListener('click', handleCloseSidebarClick);
  dom.sidebarBackdrop.addEventListener('click', () => closeMobileSidebar(true));
  window.addEventListener('resize', applySidebarState, { passive: true });

  dom.openCmdBtn.addEventListener('click', openCmdPalette);
  dom.cmdCloseBtn.addEventListener('click', () => dom.cmdDialog.close());
  dom.cmdDialog.addEventListener('click', (e) => {
    if (e.target === dom.cmdDialog) dom.cmdDialog.close();
  });
  dom.cmdInput.addEventListener('input', () => renderCmdResults(dom.cmdInput.value));
  dom.cmdInput.addEventListener('keydown', (e) => {
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      updateCmdActive(cmdActiveIndex + 1);
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      updateCmdActive(cmdActiveIndex - 1);
    } else if (e.key === 'Enter') {
      e.preventDefault();
      executeCmdEntry(cmdListItems[cmdActiveIndex]);
    }
  });
  dom.cmdResults.addEventListener('click', (e) => {
    const btn = e.target.closest('[data-cmd-idx]');
    if (!btn) return;
    executeCmdEntry(cmdListItems[parseInt(btn.getAttribute('data-cmd-idx'), 10)]);
  });

  // ==================== DESKTOP HOVER PREVIEW POPOVER ====================

  let hoverTimer = 0;
  let hoverAnchor = null;
  const finePointerQuery = typeof window !== 'undefined' && window.matchMedia
    ? window.matchMedia('(hover: hover) and (pointer: fine)')
    : null;

  function hideHoverPreview() {
    clearTimeout(hoverTimer);
    hoverTimer = 0;
    hoverAnchor = null;
    if (dom.hoverPreview && !dom.hoverPreview.hidden) {
      dom.hoverPreview.hidden = true;
      dom.hoverPreview.replaceChildren();
    }
  }

  function renderHoverPreviewHtml(trigger) {
    const eqKey = trigger.getAttribute('data-inspect-equip');
    if (eqKey) {
      const eq = equipByKey.get(eqKey);
      if (!eq) return '';
      const dec = decomposeLeafComponents(eq.key);
      const foot = [];
      const defaultSockets = getEquipSocketCount(eq.key);
      if (defaultSockets > 0) foot.push('默认 ' + defaultSockets + ' 孔');
      if (dec && dec.count > 0) foot.push('拆到底基础散件 ' + dec.count + ' 件');
      if (isAntiqueEquip(eq)) {
        const acc = getAntiqueHeroAccess(eq);
        if (acc.own.length) foot.push(acc.own.length + ' 名英雄材料可凑齐');
      } else if (eq.heroPools && eq.heroPools.length) {
        foot.push(eq.heroPools.length + ' 名英雄商店池');
      }
      return renderDotaItemTooltip(eq, null, { showRecipe: true }) +
        (foot.length ? '<div class="hover-preview-foot">' + esc(foot.join(' · ')) + '</div>' : '');
    }
    const itemId = trigger.getAttribute('data-inspect');
    if (itemId) {
      const it = itemById.get(itemId);
      if (!it) return '';
      const catObj = catById.get(it.cat);
      const descText = it.desc === ICU_LUCKY_RAW ? ICU_LUCKY_READABLE : (it.desc || '');
      return (
        '<div class="hover-preview-card">' +
          '<div class="hover-preview-head">' +
            renderMiniItemIcon(it) +
            '<div class="hover-preview-title-wrap">' +
              '<strong>' + esc(it.locName || it.name) + '</strong>' +
              '<span class="section-meta">' + esc([catObj ? catObj.name : '', it.hero || it.refHero || '', it.target || ''].filter(Boolean).join(' · ')) + '</span>' +
            '</div>' +
          '</div>' +
          (descText ? '<p class="hover-preview-desc">' + esc(descText) + '</p>' : '') +
          (it.attrs && it.attrs.length ? renderAttributesHtml(it, [], 0, true) : '') +
        '</div>'
      );
    }
    const unitKey = trigger.getAttribute('data-inspect-unit');
    if (unitKey) {
      const u = ENEMY_UNITS[unitKey];
      if (!u) return '';
      const abis = (u.abilities || []).slice(0, 4).map((ab) => (
        '<div class="hover-preview-unit-abi">' +
          '<div class="hover-preview-unit-abi-head"><strong>' + esc(ab.name) + '</strong> ' + renderEnemyDamageHtml(ab, []) +
          (ab.cd ? ' <span class="section-meta">冷却 ' + esc(ab.cd) + '</span>' : '') + '</div>' +
          renderEnemyParamsHtml(ab, [], true) +
        '</div>'
      )).join('');
      return (
        '<div class="hover-preview-card">' +
          '<div class="hover-preview-head">' +
            '<div class="hover-preview-title-wrap">' +
              '<strong>' + esc(u.name) + '</strong>' +
              '<span class="section-meta">' + esc(u.role) + ' · 生命 ' + formatNumber(u.hp || 0) + ' · 攻击 ' + esc(formatUnitAttack(u)) + ' · 护甲 ' + (u.armor || 0) + '</span>' +
            '</div>' +
          '</div>' +
          (abis ? '<div class="hover-preview-unit-abis">' + abis + '</div>' : '') +
        '</div>'
      );
    }
    return '';
  }

  function positionHoverPreview(trigger) {
    const pop = dom.hoverPreview;
    if (!pop || pop.hidden || !trigger || !trigger.isConnected) return;
    const rect = trigger.getBoundingClientRect();
    const vw = window.innerWidth;
    const vh = window.innerHeight;
    const pad = 12;
    const pw = pop.offsetWidth;
    const ph = pop.offsetHeight;
    let left = rect.right + pad;
    if (left + pw > vw - pad) left = rect.left - pw - pad;
    if (left < pad) left = Math.max(pad, Math.min(vw - pw - pad, rect.left));
    let top = rect.top;
    if (top + ph > vh - pad) top = vh - ph - pad;
    if (top < pad) top = pad;
    pop.style.left = Math.round(left) + 'px';
    pop.style.top = Math.round(top) + 'px';
  }

  function initHoverPreview() {
    if (!dom.hoverPreview || !finePointerQuery) return;
    const selector = '[data-inspect-equip], [data-inspect], [data-inspect-unit]';
    document.addEventListener('pointerover', (e) => {
      if (!finePointerQuery.matches) return;
      if (dom.inspectorDialog.open || dom.cmdDialog.open || dom.pinsDialog.open || (typeof shareDialog !== 'undefined' && shareDialog.open)) return;
      const trigger = e.target && e.target.closest ? e.target.closest(selector) : null;
      if (!trigger || !dom.viewRoot.contains(trigger) || trigger === hoverAnchor) return;
      clearTimeout(hoverTimer);
      hoverAnchor = trigger;
      hoverTimer = setTimeout(() => {
        if (!hoverAnchor || !hoverAnchor.isConnected) return;
        if (dom.inspectorDialog.open || dom.cmdDialog.open || dom.pinsDialog.open) return;
        const html = renderHoverPreviewHtml(hoverAnchor);
        if (!html) { hideHoverPreview(); return; }
        dom.hoverPreview.innerHTML = html;
        dom.hoverPreview.hidden = false;
        positionHoverPreview(hoverAnchor);
      }, 130);
    }, { passive: true });

    document.addEventListener('pointerout', (e) => {
      if (!hoverAnchor) return;
      const to = e.relatedTarget;
      if (to && hoverAnchor.contains(to)) return;
      hideHoverPreview();
    }, { passive: true });

    document.addEventListener('pointerdown', hideHoverPreview, { passive: true });
    document.addEventListener('keydown', hideHoverPreview, { passive: true });
    window.addEventListener('scroll', hideHoverPreview, { passive: true, capture: true });
    window.addEventListener('wheel', hideHoverPreview, { passive: true });
  }

  dom.inspectorCloseBtn.addEventListener('click', closeInspector);
  dom.inspectorDialog.addEventListener('click', (e) => {
    if (e.target !== dom.inspectorDialog) return;
    // Allow 1-click switch to another inspectable item underneath the modal ::backdrop on desktop
    // (showModal() marks underlying elements inert so elementsFromPoint skips them; use rect hit-test)
    let switched = false;
    const dRect = dom.inspectorDialog.getBoundingClientRect();
    const onBackdrop = e.clientX < dRect.left || e.clientX > dRect.right || e.clientY < dRect.top || e.clientY > dRect.bottom;
    if (onBackdrop && dom.viewRoot) {
      let bestHit = null;
      let bestArea = Infinity;
      const candidates = dom.viewRoot.querySelectorAll('[data-inspect-equip], [data-inspect], [data-inspect-unit]');
      for (const cand of candidates) {
        const r = cand.getBoundingClientRect();
        if (r.width <= 0 || r.height <= 0) continue;
        if (e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom) {
          const area = r.width * r.height;
          if (area < bestArea) {
            bestArea = area;
            bestHit = cand;
          }
        }
      }
      if (bestHit) {
        if (bestHit.hasAttribute('data-inspect-equip')) {
          const k = bestHit.getAttribute('data-inspect-equip');
          if (k && k !== state.equip) { openEquipmentInspector(k, true); switched = true; }
        } else if (bestHit.hasAttribute('data-inspect')) {
          const id = bestHit.getAttribute('data-inspect');
          if (id && id !== state.item) { openInspector(id, true); switched = true; }
        } else if (bestHit.hasAttribute('data-inspect-unit')) {
          const uk = bestHit.getAttribute('data-inspect-unit');
          if (uk && (!inspectorExtra || inspectorExtra.key !== uk)) { openUnitInspector(uk, true); switched = true; }
        }
      }
    }
    if (!switched) closeInspector();
  });
  dom.inspectorDialog.addEventListener('cancel', (e) => {
    e.preventDefault();
    closeInspector();
  });
  dom.inspectorBackBtn.addEventListener('click', () => {
    const prev = inspectorHistory.pop();
    if (!prev) return;
    if (prev.kind === 'equip') openEquipmentInspector(prev.key, false);
    else if (prev.kind === 'map') openMapInspector(prev.key, false);
    else if (prev.kind === 'unit') openUnitInspector(prev.key, false);
    else openInspector(prev.id, false);
  });
  dom.inspectorPinBtn.addEventListener('click', () => {
    if (state.item) togglePin(state.item);
    else if (state.equip) {
      const eq = equipByKey.get(state.equip);
      if (eq && eq.excelId) togglePin(eq.excelId);
    }
  });
  dom.inspectorCopyBtn.addEventListener('click', () => {
    let summary = '';
    if (state.item) {
      const item = itemById.get(state.item);
      if (item) summary = buildItemPlainSummary(item);
    } else if (state.equip) {
      const eq = equipByKey.get(state.equip);
      if (eq) summary = buildEquipPlainSummary(eq);
    } else if (inspectorExtra && inspectorExtra.kind === 'map') {
      const m = MAPS[inspectorExtra.key];
      if (m) summary = '[地图] ' + m.name + '（' + m.theme + '）';
    } else if (inspectorExtra && inspectorExtra.kind === 'unit') {
      const u = ENEMY_UNITS[inspectorExtra.key];
      if (u) {
        const lines = ['[怪物] ' + u.name + '（' + u.role + '）生命 ' + u.hp + ' / 攻击 ' + formatUnitAttack(u) + ' / 护甲 ' + u.armor + ' / 移速 ' + u.ms];
        (u.abilities || []).forEach((a) => {
          const pTxt = (a.params || []).length ? ' [' + a.params.map((p) => p.label + ' ' + p.value).join(' / ') + ']' : '';
          lines.push('- ' + a.name + ' · ' + enemyDamageLabel(a) + (a.cd ? '（冷却 ' + a.cd + '）' : '') + '：' + a.desc + pTxt);
        });
        summary = lines.join('\n');
      }
    }
    if (!summary) return;
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(summary).then(() => {
        dom.inspectorCopyBtn.textContent = '已复制';
        clearTimeout(copyTimer);
        copyTimer = setTimeout(() => { dom.inspectorCopyBtn.textContent = '复制'; }, 1600);
      }).catch(() => {});
    }
  });

  dom.inspectorBody.addEventListener('click', (e) => {
    const ownedToggleBtn = e.target.closest('[data-toggle-owned]');
    if (ownedToggleBtn) {
      e.stopPropagation();
      toggleAntiqueOwned(ownedToggleBtn.getAttribute('data-toggle-owned'));
      return;
    }
    const prevTierBtn = e.target.closest('[data-inspector-preview-tier]');
    if (prevTierBtn && state.item) {
      inspectorTierPreview = parseInt(prevTierBtn.getAttribute('data-inspector-preview-tier'), 10) || 4;
      openInspector(state.item, false);
      return;
    }
    const eqToBuild = e.target.closest('[data-equip-to-build]');
    if (eqToBuild) {
      const k = eqToBuild.getAttribute('data-equip-to-build');
      closeInspector();
      equipItemToBuild(k, false);
      state.view = 'builder';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }
    const eqJump = e.target.closest('[data-inspector-jump-equip], [data-inspect-equip]');
    if (eqJump) {
      const k = eqJump.getAttribute('data-inspector-jump-equip') || eqJump.getAttribute('data-inspect-equip');
      openEquipmentInspector(k, true);
      return;
    }
    const itemBtn = e.target.closest('[data-inspector-jump-item]');
    if (itemBtn) {
      openInspector(itemBtn.getAttribute('data-inspector-jump-item'), true);
      return;
    }
    const skillJumpBtn = e.target.closest('[data-inspector-jump-skill]');
    if (skillJumpBtn) {
      const parts = skillJumpBtn.getAttribute('data-inspector-jump-skill').split('||');
      closeInspector();
      state.view = 'cat';
      state.cat = 'hero_skill';
      state.hero = parts[0] || '';
      state.skill = parts[1] || '';
      state.q = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }
    const heroBtn = e.target.closest('[data-inspector-jump-hero]');
    if (heroBtn) {
      const h = heroBtn.getAttribute('data-inspector-jump-hero');
      closeInspector();
      state.view = 'hero';
      state.hero = h;
      state.heroSection = 'all';
      state.q = '';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }
    const catBtn = e.target.closest('[data-inspector-jump-cat]');
    if (catBtn) {
      const c = catBtn.getAttribute('data-inspector-jump-cat');
      closeInspector();
      state.view = 'cat';
      state.cat = c;
      state.hero = '';
      state.skill = '';
      state.scope = 'all';
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
      return;
    }
    const encJumpBtn = e.target.closest('[data-inspector-jump-enc]');
    if (encJumpBtn) {
      const parts = encJumpBtn.getAttribute('data-inspector-jump-enc').split(':');
      const tv = parts[0] || 'stages';
      const qName = parts[1] || '';
      const isArch = parts[2] === '1';
      closeInspector();
      state.view = tv;
      state.stageAct = 'all';
      state.stageFaction = 'all';
      state.bossAct = 'all';
      state.bonusAct = 'all';
      if (isArch) {
        if (tv === 'stages') state.stageArchived = true;
        else if (tv === 'bosses') state.bossArchived = true;
        else if (tv === 'bonus') state.bonusArchived = true;
      }
      state.q = qName;
      writeHash(true);
      renderApp();
      window.scrollTo({ top: 0, behavior: 'auto' });
    }
  });

  dom.openPinsBtn.addEventListener('click', () => {
    renderPinsBody();
    if (!dom.pinsDialog.open) dom.pinsDialog.showModal();
  });
  dom.pinsCloseBtn.addEventListener('click', () => dom.pinsDialog.close());
  dom.pinsDialog.addEventListener('click', (e) => {
    if (e.target === dom.pinsDialog) dom.pinsDialog.close();
  });
  dom.pinsClearBtn.addEventListener('click', () => {
    if (!pinnedIds.size) return;
    lastClearedPins = Array.from(pinnedIds);
    pinnedIds.clear();
    savePins();
    renderPinsBody();
    syncPinButtonsInDom();
  });
  dom.pinsCopyBtn.addEventListener('click', () => {
    const text = Array.from(pinnedIds).map((id) => itemById.get(id)).filter(Boolean).map(buildItemPlainSummary).join('\n\n');
    if (text && navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(text).then(() => {
        dom.pinsCopyBtn.textContent = '已复制';
        setTimeout(() => { dom.pinsCopyBtn.textContent = '复制清单'; }, 1600);
      }).catch(() => {});
    }
  });
  dom.pinsBody.addEventListener('click', (e) => {
    const rem = e.target.closest('[data-pins-remove]');
    if (rem) {
      togglePin(rem.getAttribute('data-pins-remove'));
      return;
    }
    const jump = e.target.closest('[data-pins-jump]');
    if (jump) {
      const id = jump.getAttribute('data-pins-jump');
      dom.pinsDialog.close();
      openInspector(id, false);
    }
  });

  document.addEventListener('keydown', (e) => {
    if (shareDialog.open) return;
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
      e.preventDefault();
      if (dom.cmdDialog.open) dom.cmdDialog.close();
      else openCmdPalette();
      return;
    }
    if (e.key === '/' && !e.ctrlKey && !e.metaKey && !e.altKey) {
      const tag = (document.activeElement && document.activeElement.tagName || '').toLowerCase();
      if (!['input', 'textarea', 'select'].includes(tag) && !dom.cmdDialog.open) {
        e.preventDefault();
        dom.globalSearch.focus();
        dom.globalSearch.select();
      }
      return;
    }
    if (e.key === '[' && !e.ctrlKey && !e.metaKey && !e.altKey) {
      const tag = (document.activeElement && document.activeElement.tagName || '').toLowerCase();
      if (!['input', 'textarea', 'select'].includes(tag) && !dom.cmdDialog.open && !dom.inspectorDialog.open) {
        e.preventDefault();
        toggleSidebar();
      }
      return;
    }
    if (e.key === 'Escape' && dom.sidebar.classList.contains('is-open')) {
      closeMobileSidebar(true);
    }
  });

  let scrollTick = false;
  let scrollIdleTimer = 0;
  window.addEventListener('scroll', () => {
    if (!dom.backTopBtn.hidden) {
      dom.backTopBtn.classList.add('is-scrolling');
      clearTimeout(scrollIdleTimer);
      scrollIdleTimer = setTimeout(() => {
        dom.backTopBtn.classList.remove('is-scrolling');
      }, 220);
    }
    if (scrollTick) return;
    scrollTick = true;
    requestAnimationFrame(() => {
      const shouldHide = window.scrollY < 480;
      dom.backTopBtn.hidden = shouldHide;
      if (shouldHide) {
        dom.backTopBtn.classList.remove('is-scrolling');
        clearTimeout(scrollIdleTimer);
      }
      scrollTick = false;
    });
  }, { passive: true });

  dom.backTopBtn.addEventListener('click', () => {
    window.scrollTo({ top: 0, behavior: 'smooth' });
  });

  window.addEventListener('hashchange', () => {
    if (shareDialog.open) shareDialog.close();
    const prevView = state.view;
    parseHash();
    renderApp();
    if (prevView !== state.view) window.scrollTo({ top: 0, behavior: 'auto' });
  });

  /*__INLINE_HERO_DETAILS__*/
  /*__INLINE_SHARING__*/

  // Boot!
  function loadGuideStats() {
    fetch('/stats.json', { credentials: 'omit' }).then(async response => {
      if (!response.ok) throw Error('HTTP ' + response.status);
      const { downloads, visits7d, asOf } = await response.json();
      const date = new Date(asOf);
      if (![downloads, visits7d].every(n => Number.isSafeInteger(n) && n >= 0) ||
          typeof asOf !== 'string' || !Number.isFinite(date.getTime())) throw Error('统计快照无效');
      document.getElementById('guide-downloads').textContent = '旧下载站估算:' + downloads;
      document.getElementById('guide-visits').textContent = '近7天访问次数:' + visits7d;
      document.getElementById('guide-stats-time').textContent = '统计至 ' + date.toLocaleString('zh-CN', {
        timeZone:'Asia/Shanghai', month:'2-digit', day:'2-digit', hour:'2-digit', minute:'2-digit', hour12:false
      }) + '（北京时间）';
      document.getElementById('guide-stats').hidden = false;
    }).catch(error => console.warn('图鉴统计暂不可用：', error.message));
  }
  function startGuide() {
    if (!GUIDE_ORIGIN || !REPORT_ORIGIN) {
      const error = document.createElement('p');
      error.className = 'status-banner status-banner--error';
      error.setAttribute('role', 'alert');
      error.textContent = '服务地址配置错误。请检查模板中的 ' + (!GUIDE_ORIGIN ? 'MWMR_GUIDE_URL' : 'MWMR_PUBLIC_URL') +
        '，使用 HTTPS 站点根地址或 http://127.0.0.1:端口。';
      document.body.replaceChildren(error);
      return;
    }
    if (publicGuide && location.origin === 'https://dota2.tydesc.com') loadGuideStats();
    if (dom.navHiddenCount && typeof getHiddenMechanicsNavBadge === 'function') {
      dom.navHiddenCount.textContent = getHiddenMechanicsNavBadge();
    }
    parseHash();
    buildSidebar();
    applySidebarState();
    initHoverPreview();
    renderApp();
  }
