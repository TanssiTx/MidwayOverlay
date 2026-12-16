// 榜单的取得条件。传给两个模型的是同一套孔位和档位，不改写可导入的理想配装。
export function budgetSlots(build, ideal) {
  let naturalLegendaries = 0;
  return build.slots.map(([key, sockets]) => [key, sockets.map(([id, tier, source]) => {
    if (!ideal && source === 'ditto') tier = key === 'item_octarine_core' ? 4 : 3;
    else if (!ideal && tier === 4 && (source === 'scroll' || source === 'comp')) {
      if (++naturalLegendaries > 1 || key === 'item_octarine_core') tier = 3;
    }
    return [id, tier, source];
  })]);
}

// 这十套没有已禁用的相邻增幅。百分比保留小数，充能则在每孔增幅后取整。
export function budgetSlotModifiers(sockets, baseValue) {
  const ampPct = sockets.reduce((sum, [id, tier]) => sum + (id === 'is-5' ? baseValue(id, tier) : 0), 0);
  let statPct = 0, activePct = 0, extraCharges = 0;
  for (const [id, tier] of sockets) {
    if (id === 'is-4') throw new Error('榜单配装含已禁用的相邻增幅');
    if (!['is-1', 'is-2', 'is-3'].includes(id)) continue;
    const value = baseValue(id, tier) * (1 + ampPct / 100);
    if (id === 'is-1') statPct += value;
    else if (id === 'is-2') activePct += value;
    else extraCharges += Math.round(value);
  }
  return { ampPct, statPct, activePct, extraCharges };
}
