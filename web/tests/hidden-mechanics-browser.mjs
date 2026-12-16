// 运行方法见 web/GUIDE-DATA.md。只使用本机站点、临时浏览器上下文和合成草稿。
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { budgetSlots, budgetSlotModifiers } from './budget-slots.mjs';

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE || 'playwright');
const base = new URL(process.argv[2] || 'http://127.0.0.1:8080/src/template.html');
assert.ok(['localhost', '127.0.0.1', '[::1]'].includes(base.hostname), '请使用本机源码预览地址');
const browser = await chromium.launch({ executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE });
const errors = [];
const page = await browser.newPage({ viewport: { width: 1280, height: 810 } });
page.setDefaultTimeout(6000);
page.on('pageerror', e => errors.push(e.message));
const visit = hash => page.goto(base.href + '#view=' + hash);
const catalog = () => visit('hidden-mechanics&hmcat=relics-ceiling');
const importPreset = index => page.locator('[data-hm-import-build="' + index + '"]').click();
const keep = () => page.getByRole('button', { name: '保留草稿' }).click();
const replace = () => page.getByRole('button', { name: '替换并导入' }).click();
const current = () => page.evaluate(() => JSON.parse(localStorage.getItem(BUILD_STORAGE_KEY)));

try {
  const faults = {
    '旧版本': d => { d.meta.clientBuildId = 'older'; },
    '缺树': d => { delete d.blessingsTree; },
    '七轨': d => d.blessingsTree.tracks.pop(),
    '首轨缺节点': d => d.blessingsTree.tracks[0].nodes.pop(),
    '末轨缺节点': d => d.blessingsTree.tracks[7].nodes.pop(),
    '节点缺数值': d => { delete d.blessingsTree.tracks[0].nodes[0].value; },
    '自选树缺数值': d => { delete d.blessingsTree.tracks[0].nodes[0].value; },
    '未知升级类型': d => { d.blessingsTree.tracks[0].nodes[0].type = 'unrecognized'; },
    '少一项技能强化': d => { d.items = d.items.filter(x => x.id !== 'hs-174'); },
    '缺英雄纪念品池': d => { delete d.heroPools['斧王'].souvenirPool; },
    '缺纪念品': d => { d.items = d.items.filter(x => x.id !== 'se-75'); },
    '缺装备': d => { d.equipment = d.equipment.filter(x => x.key !== 'item_treads_of_ermacor'); },
    '空特惠条目': d => { d.intermission.rewardRules.lto.weights = [null]; },
    '缺强化价格': d => { delete d.intermission.rewardRules.affixShop.costs; },
  };
  await visit('builder');
  await page.locator('.builder-studio').waitFor();
  for (const [name, change] of Object.entries(faults)) {
    const draft = { hero: '斧王', level: 21, activeSlot: 0, treeMode: name === '自选树缺数值' ? 'custom' : 'full',
      souvenirs: [], slots: [{ itemKey: 'item_black_king_bar', maxSockets: 2, sockets: [null, null] }, null, null, null, null, null] };
    await page.evaluate(d => {
      localStorage.setItem(BUILD_STORAGE_KEY, JSON.stringify(d)); localStorage.setItem(TREE_STORAGE_KEY, JSON.stringify({'track-1':1}));
    }, draft);
    await page.route('**/output/index.html', async route => {
      const response = await route.fetch();
      const html = (await response.text()).replace(/(<script\b[^>]*\bid=["']codex-data["'][^>]*>)([\s\S]*?)(<\/script>)/i,
        (_, start, json, end) => { const d = JSON.parse(json); change(d); return start + JSON.stringify(d) + end; });
      await route.fulfill({ response, body: html });
    });
    await page.goto(base.href + '?fixture=' + encodeURIComponent(name) + '#view=hidden-mechanics');
    await page.getByRole('button', { name: /隐藏机制.*待核验/ }).waitFor();
    await page.getByRole('button', { name: '打开自组Build', exact: true }).click();
    await page.locator('.builder-studio h1').waitFor();
    if (name.includes('缺数值')) {
      await page.getByText(/永久升级资料不完整，未计入：属性/).waitFor();
      const actual = await page.evaluate(() => ({
        hero: buildState.hero, level: buildState.level, mode: buildState.treeMode,
        equipment: buildState.slots[0]?.itemKey, depth: treeDepth['track-1'],
        shareRows: buildShareCard(buildState).sections.flatMap(s => s.rows.map(r => r.label)),
      }));
      assert.deepEqual([actual.hero, actual.level, actual.mode, actual.equipment, actual.depth],
        ['斧王', 21, draft.treeMode, 'item_black_king_bar', 1]);
      assert.ok(actual.shareRows.includes('永久升级资料不完整'));
    }
    assert.deepEqual(await current(), draft, name + '：草稿应原样保留');
    await page.getByRole('button', { name: /英雄总览 31/ }).click();
    await page.waitForFunction(() => document.querySelector('#view-root').textContent.includes('斧王'));
    await page.locator('#global-search').fill('黑皇杖');
    await page.locator('#view-root').getByText('黑皇杖', {exact:true}).first().waitFor();
    await page.keyboard.press('Control+k');
    await page.locator('#cmd-input').fill('黑皇杖');
    await page.locator('#cmd-results button').filter({ hasText: '黑皇杖' }).first().waitFor();
    await page.keyboard.press('Escape');
    await page.unroute('**/output/index.html');
  }
  await visit('hidden-mechanics');
  await page.getByRole('button', { name: '经济与邪异配额', exact: true }).click();
  await page.reload();
  assert.equal(new URL(page.url()).hash, '#view=hidden-mechanics&hmcat=econ-eldritch');
  await page.locator('#hm-sec-gold-xp-rollover h2').waitFor();
  assert.ok((await page.locator('#hm-sec-gold-xp-rollover').boundingBox()).y >= 0);
  await catalog();
  const presets = await page.evaluate(() => HM_BUDGET_BUILDS);
  const scenarios = presets.flatMap(b => [false, true].flatMap(ideal => budgetSlots(b, ideal)));
  scenarios.push(['充能试算', [['is-3', 5], ['is-5', 2]]]);
  const { values, calculated } = await page.evaluate(slots => ({
    values: Object.fromEntries(['is-1','is-2','is-3','is-5'].map(id =>
      [id, [1,2,3,4,5].map(t => getItemAffixBaseValue(id,t))])),
    calculated: slots.map(([key, rows]) => {
      const calc = computeSlotCalc({ itemKey: key, sockets: rows.map(([id,tier]) => ({id,tier})) });
      return [calc.totalStatPct, calc.totalActivePct, calc.extraCharges];
    }),
  }), scenarios);
  for (const [i, [key, rows]] of scenarios.entries()) {
    const model = budgetSlotModifiers(rows, (id, t) => values[id][t-1]);
    assert.deepEqual([model.statPct, model.activePct, model.extraCharges], calculated[i], key + '：榜单与工坊计算不同');
  }
  assert.deepEqual(calculated.at(-1), [0, 0, 2]);
  const original = { hero: '斧王', level: 21, activeSlot: 0, treeMode: 'off', souvenirs: [], slots: Array(6).fill(null) };
  const library = JSON.stringify([{ id: 'saved', name: '已存方案', ...original }]);
  await page.evaluate(({ original, library }) => {
    localStorage.setItem(BUILD_STORAGE_KEY, JSON.stringify(original));
    localStorage.setItem(SAVED_BUILDS_STORAGE_KEY, library);
  }, { original, library });
  await page.reload();
  await importPreset(0);
  await keep();
  assert.deepEqual(await current(), original); // 没有装备，也要保护已改的英雄与等级。
  let sockets = 0, shoeChoices = 0;
  for (const [index, preset] of presets.entries()) {
    await catalog();
    await importPreset(index);
    await replace();
    await page.waitForFunction(() => state.view === 'builder');
    const build = await current();
    assert.equal(build.hero, preset.hero);
    assert.equal(build.level, 26);
    assert.equal(build.treeMode, 'full');
    assert.deepEqual(build.souvenirs, preset.souvenirs);
    assert.equal(build.slots.filter(Boolean).length, 4);
    for (const [j, [itemKey, affixes]] of preset.slots.entries()) {
      const slot = build.slots[j];
      assert.equal(slot.itemKey, itemKey);
      assert.deepEqual(slot.sockets, affixes.map(([id, tier]) => ({ id, tier })));
      sockets += affixes.length;
      if (itemKey === 'item_treads_of_ermacor') {
        assert.equal(slot.chosenStat, preset.chosenStat);
        shoeChoices++;
      }
    }
    if (index === 0) {
      await page.locator('#builder-undo-import').click();
      assert.deepEqual(await current(), original);
    }
  }
  assert.deepEqual([presets.length, sockets, shoeChoices], [10, 234, 8]);
  assert.equal(await page.evaluate(() => localStorage.getItem(SAVED_BUILDS_STORAGE_KEY)), library);

  // 最后一套为凯的敏捷鞋。通过真正的槽位控件切换，再检查旧链接和新链接的载入结果。
  const shoeIndex = (await current()).slots.findIndex(s => s?.itemKey === 'item_treads_of_ermacor');
  const selectShoe = () => page.locator('[data-inv-slot="' + shoeIndex + '"]').click();
  const changeStat = stat => page.locator('[data-slot-chosen-stat="' + stat + '"]').click();
  const stats = () => page.evaluate(() => {
    const v = heroPanelValues(heroByName.get(buildState.hero), buildState.level, computeBuildTotals());
    return { int: v.whole.int, agi: v.whole.agi, str: v.whole.str, mp: v.mp };
  });
  await selectShoe();
  const agility = await stats();
  await changeStat('int');
  const intelligence = await stats();
  assert.ok(intelligence.int > agility.int && intelligence.agi < agility.agi && intelligence.mp > agility.mp);
  await changeStat('str');
  assert.ok((await stats()).str > intelligence.str);
  await page.reload();
  await page.locator('[data-inv-slot]').first().waitFor();
  assert.equal((await current()).slots[shoeIndex].chosenStat, 'str');
  const hash = await page.evaluate(() => new URL(buildShareUrl(buildState), location.href).hash);
  await page.goto(base.href + hash);
  await page.locator('#share-load-build').click();
  assert.equal((await current()).slots[shoeIndex].chosenStat, 'str');
  const legacy = new URLSearchParams(hash.slice(1));
  legacy.delete('st');
  await page.goto(base.href + '#' + legacy);
  await page.locator('#share-load-build').click();
  assert.equal((await current()).slots[shoeIndex].chosenStat, undefined);

  await page.setViewportSize({ width: 390, height: 844 });
  await catalog();
  await importPreset(0);
  assert.ok(await page.getByRole('dialog').isVisible());
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 390);
  await replace();
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 390);
  assert.deepEqual(errors, []);
  console.log('通过：' + Object.keys(faults).length + ' 类异常资料保稿、工坊与双搜索；第三章重载；草稿取消与恢复；10 套 / 234 孔 / 8 双选属性鞋；新旧分享链接与 390px 布局。');
} finally {
  await browser.close();
}
