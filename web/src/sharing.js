// Inlined inside app.js so links, cards and the editor use the same catalog and calculations.
function serviceOrigin(name) {
  const raw = document.head.querySelector('meta[name="' + name + '"]')?.content || '';
  if (!/^https?:\/\/[^\s\\/?#@]+\/?$/i.test(raw) || !URL.canParse(raw)) return null;
  const url = new URL(raw);
  if (url.port === '0' || (url.protocol !== 'https:' && url.hostname !== '127.0.0.1')) return null;
  return url.origin;
}
const GUIDE_ORIGIN = serviceOrigin('MWMR_GUIDE_URL');
const REPORT_ORIGIN = serviceOrigin('MWMR_PUBLIC_URL');
const GUIDE_URL = GUIDE_ORIGIN ? GUIDE_ORIGIN + '/' : '';
const publicGuide = !!GUIDE_ORIGIN && !!REPORT_ORIGIN && location.origin === GUIDE_ORIGIN;
function receiptStorageKey(key, origin) {
  // 沿用默认站点的回执，换到其他服务时不得发送原站的管理凭据。
  return location.origin === 'https://dota2.tydesc.com' && origin === 'https://mwmr.tydesc.com'
    ? key : key + ':' + origin;
}
const RECEIPTS_KEY = receiptStorageKey('midway_report_share_receipts_v1', REPORT_ORIGIN);
const SHARE_VERSION = 1;
const shareDialog = document.getElementById('share-dialog');
const shareBody = document.getElementById('share-body');
let currentShare = null;

function shareReceipts() {
  try {
    const records=JSON.parse(localStorage.getItem(RECEIPTS_KEY)||'[]');
    return Array.isArray(records)?records.filter(r=>r && r.expires*1000>Date.now() && /^[A-Za-z0-9_-]{22}$/.test(r.id) && /^[A-Za-z0-9_-]{43}$/.test(r.revokeToken)):[];
  } catch { return []; }
}
let receipts=shareReceipts();
function saveReceipts() {
  try {localStorage.setItem(RECEIPTS_KEY,JSON.stringify(receipts));return true;} catch {return false;}
}
function receiptHtml(r) {
  return '<div class="receipt"><a href="'+REPORT_ORIGIN+'/r/'+r.id+'" target="_blank" rel="noopener">查看完整战报 ↗</a><small>'+esc(new Date(r.expires*1000).toLocaleDateString('zh-CN'))+' 到期</small>'+
    '<div class="share-link-row"><input readonly aria-label="完整战报链接" class="report-match-input" value="'+REPORT_ORIGIN+'/r/'+r.id+'"><button class="btn btn--quiet" type="button" data-copy-receipt>复制</button>'+
    '<button type="button" data-live-revoke="'+r.id+'" class="btn btn--quiet">撤回</button></div></div>';
}
function liveShareHtml(report) {
  if (!publicGuide) return '<section class="share-option"><h3>在线完整战报</h3><p class="section-meta">先导出 JSON，再到<a href="'+GUIDE_URL+'#view=report" target="_blank" rel="noopener">在线图鉴</a>导入并发布。离线文件不会自动上传。</p></section>';
  const saved=receipts.filter(r=>r.matchId===report.matchId);
  return '<section class="share-option" id="share-live"><h3>在线完整战报</h3><p class="section-meta">战报将在 '+esc(new URL(REPORT_ORIGIN).host)+' 保存 30 天。持有链接的人可查看所有队员、装备和逐关记录。不会上传比赛号、账号、昵称或原始文件。</p>'+
    '<button type="button" class="btn" data-live-publish>发布脱敏战报</button>'+
    saved.map(receiptHtml).join('')+'</section>';
}
async function sendLive(path, options) {
  if (!publicGuide) throw Error('请打开在线图鉴管理战报。');
  const ctrl=new AbortController(), timer=setTimeout(()=>ctrl.abort(),15000);
  try {
    const response=await fetch(REPORT_ORIGIN+path,{...options,credentials:'omit',redirect:'error',referrerPolicy:'no-referrer',signal:ctrl.signal});
    if(!response.ok){
      let message='';
      if((response.headers.get('content-type')||'').includes('application/json')) {
        try { message=(await response.json())?.error||''; } catch {}
      }
      const err=Error(message||({429:'发布过于频繁，请稍后重试。',413:'战报超过 128 KiB，可改发 JSON 文件。'}[response.status])||'战报服务返回 HTTP '+response.status+'。');
      err.status=response.status;throw err;
    }
    return response.status===204?null:await response.json();
  } finally {clearTimeout(timer);}
}

function packLink(view, key, data) {
  const bytes = new TextEncoder().encode(JSON.stringify(data));
  const code = btoa(Array.from(bytes, n => String.fromCharCode(n)).join(''))
    .replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  return GUIDE_URL + '#view=' + view + '&' + key + '=' + code;
}

function unpackLink(code) {
  if (code.length > 8192 || !/^[A-Za-z0-9_-]+$/.test(code)) throw Error('分享码为空、过长或已损坏。');
  let data;
  try {
    const bytes = Uint8Array.from(atob(code.replace(/-/g, '+').replace(/_/g, '/')), c => c.charCodeAt(0));
    data = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(bytes));
  } catch { throw Error('分享码不完整，请重新复制整条链接。'); }
  if (!Array.isArray(data) || data[0] !== SHARE_VERSION) throw Error('当前图鉴不支持此版本的分享码。');
  return data;
}

function buildRevision() { return DATA.meta.clientBuildId + '/' + DATA.meta.heroStatsBuildId; }
function buildPayload(b) {
  return [SHARE_VERSION, buildRevision(), HERO_POOLS[b.hero].slug, b.level,
    b.slots.map(s => s ? [s.itemKey, s.sockets.map(a => a ? [a.id, a.tier] : null)] : null)];
}
function readBuildPayload(data) {
  const [, revision, slug, level, slots] = data;
  const hero = DATA.heroes.find(h => HERO_POOLS[h.name].slug === slug);
  if (data.length !== 5 || typeof revision !== 'string' || !/^\d+\/\d+$/.test(revision) || !hero ||
      !Number.isInteger(level) || level < 1 || level > MAX_HERO_LEVEL || !Array.isArray(slots) || slots.length !== MAX_BUILD_SLOTS) {
    throw Error('无法识别此Build中的英雄、等级或装备栏。');
  }
  return { hero: hero.name, level, revision, slots: slots.map(s => {
    if (s === null) return null;
    const eq = Array.isArray(s) && s.length === 2 ? equipByKey.get(s[0]) : null;
    if (!eq || !isEquippableInBuild(eq) || !Array.isArray(s[1]) || s[1].length < 1 || s[1].length > MAX_ITEM_SOCKETS) {
      throw Error('此Build含未收录或不可穿戴的装备，或孔位无效，未载入草稿。');
    }
    return { itemKey: s[0], maxSockets: s[1].length, sockets: s[1].map(a => {
      if (a === null) return null;
      const item = Array.isArray(a) && itemById.get(a[0]);
      if (!item || a.length !== 2 || !['hero_skill','souvenir_affix','item_socket','event','eldritch'].includes(item.cat) ||
          !Number.isInteger(a[1]) || a[1] < 1 || a[1] > MAX_AFFIX_TIER) throw Error('此Build含未收录的强化或无效档位。');
      if (!isAffixTierAllowed(item, a[1])) {
        throw Error('此Build含不允许的强化档位，未载入草稿。');
      }
      return { id: a[0], tier: a[1] };
    }) };
  }) };
}

const SUMMARY_FIELDS = ['slot','heroId','level','heroDamage','unitDamage','bossDamage','healing','damageTaken','deaths'];
function summaryPayload(report, selected) {
  return [SHARE_VERSION, report.won, report.ascensionLevel, report.durationSeconds, selected,
    report.players.map(p => SUMMARY_FIELDS.map(k => p[k] ?? null))];
}

// Use the existing settlement-file contract, not the source API response or the user's local history.
function portableSettlement(r) {
  const named = a => ({ name:a.key, level:a.level });
  const indexed = list => Object.fromEntries(list.map((v,i)=>[i+1,named(v)]));
  const sources = list => (list || []).map(s=>({unit:s.unitKey, ability:s.abilityKey, is_hero:s.isHero, value:s.value}));
  return { guide_format:'midway-settlement-v1', coverage:r.coverage, match_id:r.matchId, start_time:r.startedAt,
    event:{event_name:'dark_carnival',won_game:r.won,ascension_level:r.ascensionLevel,game_time:r.durationSeconds},
    players:r.players.map(p=>({player_slot:p.slot, hero_id:p.heroId, level:p.level, hero_damage:p.heroDamage,
      unit_damage:p.unitDamage, boss_damage:p.bossDamage, healing:p.healing, damage_taken:p.damageTaken,
      creep_kills:p.creepKills, captain_kills:p.captainKills, elite_kills:p.eliteKills, deaths:p.deaths,
      tickets_earned:p.cogs, active_blessing_points:p.blessingPoints, has_scepter:p.hasScepter, has_shard:p.hasShard,
      abilities:(p.abilities||[]).map(named), items:(p.items||[]).map(i=>({list_order:i.recordIndex,name:i.key,item_id:i.itemId,
        slot:i.slot,level:i.level,souvenir:i.isSouvenir,affixes:(i.affixes||[]).map(a=>({entry_number:a.entryNumber,name:a.key,level:a.level,bonus_pct:a.bonusPct,eldritch_affix:a.eldritchKey}))})),
      damage_sources:sources(p.damageSources), healing_sources:sources(p.healingSources), boss_sources:sources(p.bossSources)})),
    rounds:(r.rounds||[]).map(d=>({round:d.number,encounter_name:d.encounterKey,stars_earned:d.stars,max_stars:d.maxStars,
      gold_earned:d.teamGold,objective:d.objective,objective_result:d.objectiveResult,objective_event_npc:d.npcKey,player_gold:d.playerGold,
      objective_rewards:Object.fromEntries((d.rewards||[]).map(a=>[a.playerSlot,{option:a.option,gold_reward:a.gold,item:indexed(a.items||[]),augment:indexed(a.augments||[])}]))})),
    accolades:(r.accolades||[]).map(a=>({player_id:a.playerSlot,accolade:a.key})) };
}
function readSummaryPayload(data) {
  const [, won, diff, duration, selected, rows] = data;
  const num = n => Number.isSafeInteger(n) && n >= 0;
  const measure = n => n === null || (Number.isFinite(n) && n >= 0 && n <= Number.MAX_SAFE_INTEGER);
  if (data.length !== 6 || ![true,false,null].includes(won) || !(diff === null || num(diff)) ||
      !measure(duration) || !Array.isArray(rows) || rows.length < 1 || rows.length > 10) throw Error('战报摘要的格式有误。');
  const slots = new Set();
  const players = rows.map(row => {
    if (!Array.isArray(row) || row.length !== SUMMARY_FIELDS.length || !num(row[0]) || row[0] > 255 ||
        slots.has(row[0]) || !num(row[1]) || !(row[2] === null || num(row[2])) || !row.slice(3).every(measure)) throw Error('战报摘要的队员数据有误。');
    slots.add(row[0]);
    return Object.fromEntries(SUMMARY_FIELDS.map((k,i) => [k,row[i]]));
  });
  if (!slots.has(selected)) throw Error('战报摘要未包含所选队员。');
  return { report: { players, won, ascensionLevel: diff, durationSeconds: duration }, selected };
}

function buildShareUrl(b) {
  let url = packLink('builder', 'b', buildPayload(b));
  const svs = Array.isArray(b.souvenirs) ? b.souvenirs.filter(id => itemById.get(id)?.cat === 'souvenir_effect') : [];
  if (svs.length) url += '&sv=' + encodeURIComponent(svs.join(','));
  const stPairs = [];
  (b.slots || []).forEach((sl, idx) => {
    const cs = typeof normalizeChosenStat === 'function'
      ? normalizeChosenStat(sl && sl.itemKey, sl && sl.chosenStat)
      : (sl && sl.itemKey === 'item_treads_of_ermacor' && ['str', 'agi', 'int'].includes(sl.chosenStat) ? sl.chosenStat : null);
    if (cs) stPairs.push(idx + ':' + cs);
  });
  if (stPairs.length) url += '&st=' + encodeURIComponent(stPairs.join(','));
  if (b.treeMode === 'full') {
    url += '&tm=full';
  } else if (b.treeMode === 'custom') {
    const td = BLESSING_TREE.tracks.map(tr => String((b.treeDepth || treeDepth)[tr.id] || 0)).join('');
    if (/[1-8]/.test(td)) url += '&tm=custom&td=' + td;
  }
  return url;
}

function buildShareCard(build) {
  const hero = heroByName.get(build.hero), totals = computeBuildTotals(build), v = heroPanelValues(hero, build.level, totals);
  const rows=[], empty=[];
  build.slots.forEach((slot,idx) => {
    const pos=String(idx+1).padStart(2,'0');
    if (!slot) { empty.push(pos); return; }
    const eq=equipByKey.get(slot.itemKey);
    const calc=computeSlotCalc(slot);
    const cs = slot.itemKey === 'item_treads_of_ermacor' && HERO_ATTRIBUTES[slot.chosenStat]
      ? '（' + HERO_ATTRIBUTES[slot.chosenStat] + '）' : '';
    rows.push({icon:eq.icon, label:pos + '　' + eq.name + cs,
      text:slot.sockets.map((a,i) => {
        if (!a) return (i+1) + ' · 空孔';
        const it = itemById.get(a.id);
        const label = it.target ? it.target + ' · ' + it.name : it.name;
        const detail=calc.socketDetails[i];
        const amp=detail.boosted ? ' · +' + gearNumber(detail.ampPct) + '% 增幅' : '';
        const effect=buildAffixSummary(it,a.tier,detail);
        return (i+1) + ' · ' + label + '（' + getRarityForSocket(it, a.tier).label + amp + '）' +
          (effect ? ' — ' + effect : '');
      }).join('\n')});
  });
  if (empty.length) rows.push({label:'空装备位　' + empty.join(' / '),text:''});
  const sections = [{ title: '六格装备 · ' + (MAX_BUILD_SLOTS-empty.length) + ' / 6', rows }];
  const svItems = (build.souvenirs || []).map(id => itemById.get(id)).filter(it => it && it.cat === 'souvenir_effect');
  if (svItems.length) {
    sections.push({
      title: '持有纪念品 · ' + svItems.length + ' 件',
      rows: svItems.map(sv => ({ icon: sv.icon, label: sv.locName || sv.name, text: (sv.desc || '').slice(0, 80) })),
    });
  }
  const incompleteTree = totals.missingBlessings.length > 0;
  if (build.treeMode && build.treeMode !== 'off' && (totals.blessingCount > 0 || incompleteTree)) {
    sections.push({
      title: '永久升级 · ' + (build.treeMode === 'full' ? '满级升级树' : '已点 ' + totals.blessingCount + ' 节点'),
      rows: [{ icon: UI_ICONS.blessingCog || UI_ICONS.cogs || '', label: incompleteTree ? '永久升级资料不完整' : '已计入永久升级面板属性（' + totals.blessingPoints + ' 点）',
        text: incompleteTree ? '未计入：' + [...new Set(totals.missingBlessings)].join('、') : build.treeMode === 'full' ? '' : BLESSING_TREE.tracks.flatMap(t => {
          const depth = (build.treeDepth || treeDepth)[t.id];
          return depth ? [t.name + ' ' + depth + ' 阶'] : [];
        }).join('、') }],
    });
  }
  const treeSub = build.treeMode === 'full' ? '  ·  满级升级树' : (build.treeMode === 'custom' && totals.blessingCount > 0 ? '  ·  升级树 ' + totals.blessingPoints + ' 点' : '');
  return { kind: 'Build', title: hero.name, portrait: hero.icon,
    subtitle: build.level + ' 级  ·  ' + hero.primaryAttr + '  ·  ' + hero.attackType + '  ·  ' + formatNumber(totals.totalGold) + ' 金' + treeSub,
    metrics: [['生命上限',formatNumber(v.hp)],['魔法上限',formatNumber(v.mp)],['攻击力',v.attack],['力量',v.attr.str],['敏捷',v.attr.agi],['智力',v.attr.int],['护甲',v.armor],['攻击速度',v.speed],['移动速度',v.move]],
    sections };
}
function reportShareCard(report, player, summaryOnly) {
  const p = buildReportHeroPresentation(report,player);
  const result = report.won === true ? '通关获胜' : report.won === false ? '未通关' : '胜负未知';
  const sections = [{ title: '队伍表现', rows: report.players.map(pl => {
    const hero = RC_HEROES[String(pl.heroId)];
    const damage = pl.heroDamage == null && pl.unitDamage == null ? '—' : formatNumber((pl.heroDamage || 0) + (pl.unitDamage || 0));
    return { icon: hero?.ic, label: (hero?.n || '英雄 #' + pl.heroId) + (pl.level != null ? ' · ' + pl.level + ' 级' : ''),
      text: '总伤害 ' + damage + '　/　治疗 ' + (pl.healing != null ? formatNumber(pl.healing) : '—') };
  }) }];
  if (!summaryOnly && p.mainItems.length) sections.push({ title: '装备与强化', rows: p.mainItems.map(item => ({
    icon: item.iconKey, label: item.slotLabel + '　' + item.name,
    text: item.affixes.map(a => a.title + '（' + a.rankBadge + (a.bonusPct ? ' · +' + a.bonusPct + '%' : '') + '）' + (a.eldritchName ? ' · ' + a.eldritchName : '')).join('\n') || '无强化词条'
  })) });
  if (!summaryOnly && p.souvenirs.length) sections.push({title:'纪念品', rows: p.souvenirs.map(s => ({ icon:s.iconKey, label:s.name, text:'' }))});
  return { kind: 'MATCH REPORT', title: p.heroName + ' · ' + result, portrait: RC_HEROES[String(player.heroId)]?.ic,
    subtitle: [p.level != null ? p.level + ' 级' : '', difficultyLabel(report.ascensionLevel) || '难度未知',
      report.durationSeconds != null ? formatDurationMMSS(report.durationSeconds) : '时长未知'].filter(Boolean).join('  ·  '),
    metrics: p.metrics.filter(m => !summaryOnly || m.label !== '杀敌数').map(m => [m.label,m.value]), sections };
}

function shareCardHtml(card) {
  return '<article class="share-sheet"><header><div><small>' + card.kind + '</small><h2>' + esc(card.title) + '</h2><p>' + esc(card.subtitle) + '</p></div>' +
    renderIconAsset(card.portrait, 'share-portrait','',100,57) + '</header><dl class="share-metrics">' +
    card.metrics.map(([k,v]) => '<div><dt>' + esc(k) + '</dt><dd>' + esc(v) + '</dd></div>').join('') + '</dl>' +
    card.sections.map(s => '<section><h3>' + esc(s.title) + '</h3>' + s.rows.map(r => '<div class="share-row">' +
      renderIconAsset(r.icon,'share-row-icon','',42,32) + '<div><strong>' + esc(r.label) + '</strong>' +
      (r.text ? '<p>' + esc(r.text) + '</p>' : '') + '</div></div>').join('') + '</section>').join('') + '</article>';
}

function incomingShare() {
  const key = state.view === 'builder' ? 'b' : state.view === 'report' ? 'r' : null;
  if (!key) return null;
  const p = new URLSearchParams(location.hash.slice(1));
  if (!p.has(key)) return null;
  return { key, code: p.get(key), sv: p.get('sv') || '', st: p.get('st') || '', tm: p.get('tm') || '', td: p.get('td') || '' };
}
function renderSharedPreview(incoming) {
  const isBuild = incoming.key === 'b', back = isBuild ? 'builder' : 'report';
  let build, card;
  try {
    const data = unpackLink(incoming.code);
    if (isBuild) {
      build = readBuildPayload(data);
      if (incoming.st) {
        for (const token of incoming.st.split(',')) {
          const m = /^([0-5]):(str|agi|int)$/.exec(token.trim());
          if (!m) continue;
          const sl = build.slots[Number(m[1])];
          if (sl && sl.itemKey === 'item_treads_of_ermacor') sl.chosenStat = m[2];
        }
      }
      const svList = incoming.sv
        ? Array.from(new Set(incoming.sv.split(',').filter(id => itemById.get(id)?.cat === 'souvenir_effect'))).slice(0, 12)
        : [];
      build.souvenirs = svList;
      if (incoming.tm === 'full') {
        build.treeMode = 'full';
      } else if (incoming.tm === 'custom' && /^\d{8}$/.test(incoming.td) && BLESSING_TREE.tracks.length === 8) {
        build.treeMode = 'custom';
        build.treeDepth = {};
        BLESSING_TREE.tracks.forEach((tr, idx) => {
          build.treeDepth[tr.id] = Math.max(0, Math.min(tr.nodes.length, parseInt(incoming.td[idx], 10) || 0));
        });
      } else {
        build.treeMode = 'off';
      }
      card = buildShareCard(build);
    }
    else {
      const { report, selected } = readSummaryPayload(data);
      card = reportShareCard(report, report.players.find(p => p.slot === selected), true);
    }
  } catch (e) {
    dom.viewRoot.innerHTML = '<div class="status-banner status-banner--error" role="alert">' + esc(e.message) + '</div><a class="btn" href="#view=' + back + '">返回' + (isBuild ? '自组Build' : '战报') + '</a>';
    return;
  }
  dom.viewRoot.innerHTML = '<section class="shared-page"><div class="section-head"><h1>' + (isBuild ? 'Build预览' : '战报摘要') +
    '</h1><a class="btn btn--quiet" href="#view=' + back + '">' + (isBuild ? '返回我的Build' : '返回我的战报') + '</a></div>' +
    (isBuild && build.revision !== buildRevision() ? '<p class="status-banner">此Build来自其他图鉴版本，面板按当前版本计算。</p>' : '') +
    shareCardHtml(card) + (isBuild ? '<button class="btn btn--primary" type="button" id="share-load-build">用此Build替换当前草稿</button>' :
      '<p class="section-meta">此链接只包含队伍摘要；装备和逐关明细需查看完整战报。</p>') + '</section>';
  if (build) document.getElementById('share-load-build').addEventListener('click', () => {
    if (build.treeMode === 'custom' && build.treeDepth) {
      BLESSING_TREE.tracks.forEach((tr) => {
        if (typeof build.treeDepth[tr.id] === 'number') treeDepth[tr.id] = build.treeDepth[tr.id];
      });
      saveTreeDepth();
    }
    Object.assign(buildState, createDefaultShowcaseBuild(), {
      hero: build.hero,
      level: build.level,
      slots: cloneBuildSlots(build.slots, true),
      souvenirs: build.souvenirs || [],
      treeMode: build.treeMode || 'off',
      activeSlot: Math.max(0, build.slots.findIndex(Boolean)),
    });
    if (typeof pendingUndoBuildDraft !== 'undefined') pendingUndoBuildDraft = null;
    buildNotice = '已载入分享的Build，Build库未改动。';
    saveBuildState(); writeHash(false); renderApp();
  });
}

function openShareDialog(view) {
  const isBuild = view === 'builder';
  const report = !isBuild && reportState.reports.find(r => r.matchId === reportState.activeMatchId);
  const player = report && (report.players.find(p => p.slot === reportState.activeSlot) || report.players[0]);
  if (!isBuild && !player) return;
  const link = isBuild ? buildShareUrl(buildState) : packLink(view,'r',summaryPayload(report,player.slot));
  const card = isBuild ? buildShareCard(buildState) : reportShareCard(report,player,false);
  currentShare = { view, report, player, card };
  document.getElementById('share-title').textContent = isBuild ? '分享Build' : '分享战报';
  shareBody.innerHTML = '<div class="share-identity">' + renderIconAsset(card.portrait,'hero-avatar-md','',64,36) +
    '<div><strong>' + esc(card.title) + '</strong><div class="section-meta">' + esc(card.subtitle) + '</div></div></div>' +
    '<section class="share-option"><h3>' + (isBuild ? '可编辑的Build链接' : '队伍摘要链接') + '</h3>' +
    '<label class="visually-hidden" for="share-url">分享链接</label><div class="share-link-row"><input id="share-url" class="report-match-input" readonly value="' + esc(link) + '">' +
    '<button type="button" class="btn btn--primary" data-share-copy>复制链接</button></div>' +
    '<p class="section-meta">' + (isBuild ? '对方可预览等级、六格装备及每个孔位，再决定是否载入。' : '包含胜负、难度和队员数据，不含比赛号或玩家身份。') + '</p></section>' +
    '<section class="share-option"><h3>分享长图</h3><div class="share-link-row"><label>格式 <select id="share-format" class="select-control"><option value="webp">WebP · 体积小</option><option value="png">PNG · 无损</option></select></label>' +
    '<button type="button" class="btn" data-share-image>生成长图</button></div><div id="share-image-result"></div></section>' +
    '<section class="share-option"><h3>网站作品</h3><p class="section-meta">预览后生成不设到期日的阅读链接，也可投稿到方案广场，审核后展示。</p>'+pubControls(view)+'</section>'+
    (publicGuide && !isBuild ? liveShareHtml(report) : '')+
    (!isBuild ? '<section class="share-option"><h3>可导入的战报文件</h3><p class="section-meta">保留本场已有的装备、输出来源和逐关记录，包含比赛号，不含账号和昵称。</p><button type="button" class="btn" data-share-file>导出战报 JSON</button></section>' : '') +
    '<p id="share-status" class="section-meta" role="status"></p>';
  shareDialog.showModal();
}
dom.viewRoot.addEventListener('click', e => {
  const btn=e.target.closest('[data-open-share]');
  if (btn) openShareDialog(btn.dataset.openShare);
  if(e.target.closest('[data-manage-receipts]')) {
    currentShare={manage:true};
    document.getElementById('share-title').textContent='已发布的战报';
    shareBody.innerHTML='<div id="share-live">'+receipts.map(receiptHtml).join('')+'</div><p id="share-status" role="status"></p>';
    shareDialog.showModal();
  }
});
document.getElementById('share-close').addEventListener('click', () => shareDialog.close());
shareDialog.addEventListener('close', () => { if (!shareDialog.open) { currentShare = null; shareBody.replaceChildren(); } });
shareBody.addEventListener('click', async e => {
  const owner = currentShare, status = document.getElementById('share-status');
  if (!owner || !status) return;
  const publish=e.target.closest('[data-live-publish]'), revoke=e.target.closest('[data-live-revoke]');
  if((publish&&owner.report)||(revoke&&(owner.report||owner.manage))) {
    const btn=publish||revoke; btn.disabled=true;
    try {
      if(publish) {
        const body=portableSettlement(owner.report);
        delete body.match_id; delete body.start_time; body.selected_slot=owner.player.slot;
        const json=JSON.stringify(body);
        if(new Blob([json]).size>128*1024) throw Error('战报超过 128 KiB，可改发 JSON 文件。');
        status.textContent='正在发布到 '+new URL(REPORT_ORIGIN).host+'…';
        const r=await sendLive('/api/reports',{method:'POST',headers:{'Content-Type':'application/json'},body:json});
        if(!r || !/^[A-Za-z0-9_-]{22}$/.test(r.id) || !/^[A-Za-z0-9_-]{43}$/.test(r.revokeToken) || !Number.isFinite(r.expires)) throw Error('服务未返回有效的发布回执。');
        receipts.push({id:r.id,expires:r.expires,revokeToken:r.revokeToken,matchId:owner.report.matchId});
        status.textContent=saveReceipts()?'完整战报已发布。此浏览器可提前撤回。':'完整战报已发布。浏览器禁止保存撤回凭据，请在关闭本页前撤回，或等候到期。';
      } else {
        const r=receipts.find(r=>r.id===revoke.dataset.liveRevoke);
        if(!r) throw Error('本机没有这份战报的撤回凭据。');
        if(!window.confirm('撤回后，所有人都无法再用此链接查看战报。确定撤回？'))return;
        try {await sendLive('/api/reports/'+r.id,{method:'DELETE',headers:{Authorization:'Bearer '+r.revokeToken}});}
        catch(err){if(err.status!==404)throw err;}
        receipts=receipts.filter(x=>x.id!==r.id);saveReceipts();status.textContent='已撤回，原链接不再可用。';
      }
      if(currentShare===owner) {
        if(owner.manage)document.getElementById('share-live').innerHTML=receipts.map(receiptHtml).join('');
        else document.getElementById('share-live').outerHTML=liveShareHtml(owner.report);
      }
      if(state.view==='report' && !incomingShare()) renderReportView();
    } catch(err){status.textContent=err.name==='AbortError'?'请求超时，请检查连接。':err.message;}
    finally {btn.disabled=false;}
    return;
  }
  if (e.target.closest('[data-share-file]') && owner.report) {
    const blob=new Blob([JSON.stringify(portableSettlement(owner.report))],{type:'application/json'});
    const url=URL.createObjectURL(blob), a=document.createElement('a');
    a.href=url; a.download='迷乱奇境-战报-'+owner.report.matchId+'.json'; a.click();
    setTimeout(()=>URL.revokeObjectURL(url),1500);
    status.textContent='已生成战报文件，收件人可从战报页导入。';
    return;
  }
  if (e.target.closest('[data-share-copy],[data-copy-receipt]')) {
    const field = e.target.closest('.share-link-row').querySelector('input');
    try { await navigator.clipboard.writeText(field.value); status.textContent = '链接已复制。'; }
    catch { field.focus(); field.select(); status.textContent = '链接已选中，请复制。'; }
  }
  const generate = e.target.closest('[data-share-image]');
  if (generate) {
    generate.disabled = true;
    const format = document.getElementById('share-format');
    format.disabled = true;
    status.textContent = '正在本机生成长图…';
    try {
      const urls = await drawSharePoster(owner.card, format.value);
      if (currentShare !== owner) return;
      const dest = document.getElementById('share-image-result');
      dest.replaceChildren();
      urls.forEach((url,i) => {
        const ext = url.startsWith('data:image/webp;') ? 'webp' : 'png';
        const a=document.createElement('a'), img=document.createElement('img');
        a.className='btn btn--primary'; a.href=url;
        a.textContent='下载 ' + ext.toUpperCase() + (urls.length > 1 ? '（' + (i+1) + '/' + urls.length + '）' : '');
        a.download = '迷乱奇境-' + owner.card.title.replace(/[\\/:*?"<>|]/g,'') + (urls.length > 1 ? '-' + (i+1) : '') + '.' + ext;
        img.className='share-poster'; img.alt='分享长图预览'; img.src=url; dest.append(a,img);
      });
      status.textContent='长图已生成，可下载或长按图片保存。';
    } catch (err) { if (currentShare === owner) status.textContent='生成失败：' + err.message; }
    finally { generate.disabled=false; format.disabled=false; }
  }
});

async function drawSharePoster(card, format) {
  const W=800, margin=36, pageMax=4800, family='"Microsoft YaHei","PingFang SC",system-ui,sans-serif';
  const paper='#101a1e', panel='#17252a', ink='#f4eddf', muted='#b8c6c6', gold='#e4bf82', rule='#35464a';
  const measure=document.createElement('canvas').getContext('2d');
  const font=(size,weight=400) => weight+' '+size+'px '+family;
  function wrap(value, width, size, weight=400) {
    measure.font=font(size,weight);
    let line='', length=0; const lines=[];
    for (const ch of String(value || '')) {
      const dx=measure.measureText(ch).width;
      if (ch==='\n' || (line && length+dx>width)) { lines.push(line); line=''; length=0; }
      if (ch!=='\n') { line+=ch; length+=dx; }
    }
    if (line) lines.push(line); return lines;
  }
  const images=new Map();
  const moonKey = UI_ICONS.moonEmblem || '';
  const keys=new Set([card.portrait, moonKey, ...card.sections.flatMap(s=>s.rows.map(r=>r.icon))].filter(Boolean));
  await Promise.all(Array.from(keys, async key=>{
    let uri=ASSETS[key];
    if (!uri && SVG_SYMS[key]) {
      const sym=document.getElementById(SVG_SYMS[key]);
      uri='data:image/svg+xml;charset=utf-8,'+encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" width="68" height="68" color="#f4eddf" viewBox="'+sym.getAttribute('viewBox')+'">'+sym.innerHTML+'</svg>');
    }
    if (!uri) return; // An unmapped report item still has its printed name.
    const img=new Image(); img.src=uri; await img.decode(); images.set(key,img);
  }));
  const pages=[]; let rows=[], height=0;
  const header=175, metricsH=Math.ceil(card.metrics.length/3)*89+20;
  function finish() { pages.push({rows,height}); rows=[]; height=header; }
  height=header+metricsH;
  for (const section of card.sections) {
    let heading=true;
    for (const row of section.rows) {
      const inset=row.icon ? 86 : 0, width=W-margin*2-inset;
      const labels=wrap(row.label,width,27,650), lines=wrap(row.text,width,23);
      const h=Math.max(row.icon ? 78 : 56, 25+labels.length*36+lines.length*33);
      if (h+header+140>pageMax) throw Error('单条记录过长，请导出结构化战报。');
      if (height+h+(heading?68:0)+56>pageMax) { finish(); heading=true; }
      if (heading) { rows.push({heading:section.title,h:68}); height+=68; heading=false; }
      rows.push({icon:row.icon,labels,lines,h,inset}); height+=h;
    }
  }
  finish();
  return pages.map((pg,index)=>{
    const canvas=document.createElement('canvas'); canvas.width=W; canvas.height=pg.height+56;
    const c=canvas.getContext('2d');
    const box=(x,y,w,h,color)=>{c.fillStyle=color; c.fillRect(x,y,w,h);};
    const text=(v,x,y,size,color,weight=400)=>{c.font=font(size,weight); c.fillStyle=color; c.textBaseline='top'; c.fillText(String(v),x,y);};
    box(0,0,W,canvas.height,paper);
    const grad=c.createLinearGradient(0,0,W,header); grad.addColorStop(0,'#34413d'); grad.addColorStop(1,'#18292e'); box(0,0,W,header,grad);
    if (moonKey && images.has(moonKey)) {
      c.save(); c.globalAlpha=0.22; c.drawImage(images.get(moonKey), W-margin-216, 18, 64, 64); c.restore();
    }
    box(0,0,W,5,gold); text('迷乱奇境   /   '+card.kind,margin,24,19,gold,650);
    if (images.has(card.portrait)) {
      box(W-margin-138,58,138,81,gold); c.drawImage(images.get(card.portrait),W-margin-136,60,134,77);
    }
    const titleSize=wrap(card.title,W-margin*2-150,45,700).length>1 ? 35 : 45;
    text(card.title,margin,61,titleSize,ink,700); text(card.subtitle,margin,126,23,muted);
    let y=header;
    if (index===0) {
      box(0,y,W,metricsH,panel);
      card.metrics.forEach(([key,value],i)=>{ const x=margin+i%3*246, py=y+13+Math.floor(i/3)*89;
        text(key,x,py,21,muted); text(value,x,py+28,33,ink,650); });
      y+=metricsH;
    }
    for (const row of pg.rows) {
      if (row.heading) { box(margin,y+27,4,25,gold); text(row.heading,margin+16,y+22,27,gold,650); }
      else {
        const x=margin+row.inset;
        if (images.has(row.icon)) {
          const img=images.get(row.icon);
          if (img.width > 0 && img.height > 0) {
            const scale=Math.min(68/img.width,48/img.height), w=img.width*scale, h=img.height*scale;
            c.drawImage(img,margin+(68-w)/2,y+10+(48-h)/2,w,h);
          }
        }
        let py=y+9;
        for (const l of row.labels) { text(l,x,py,27,ink,650); py+=36; }
        for (const l of row.lines) { text(l,x,py,23,muted); py+=33; }
        box(margin,y+row.h-1,W-margin*2,1,rule);
      }
      y+=row.h;
    }
    const siteHost=(typeof location!=='undefined' && /^https?:$/.test(location.protocol) && location.host)
      ? location.host
      : new URL(GUIDE_URL).host;
    text('迷乱奇境强化图鉴  ·  '+siteHost,margin,y+17,18,muted);
    text((index+1)+' / '+pages.length,W-margin-58,y+17,18,gold);
    const url=canvas.toDataURL('image/'+format,.9);
    if (!url.startsWith('data:image/')) throw Error('浏览器未能编码图片。');
    return url;
  });
}
