// 源码页面只读取同源图鉴的 JSON，应用逻辑始终来自当前源码。
for (const href of ['app.css', '../report-server/publication-v1.css']) {
  const style = document.createElement('link');
  style.rel = 'stylesheet';
  style.href = href;
  document.head.append(style);
}

const root = document.getElementById('view-root');
async function read(path) {
  const response = await fetch(path, { mode: 'same-origin' });
  if (!response.ok) throw new Error('无法读取 ' + path);
  return response.text();
}

function loadScript(path) {
  return new Promise((resolve, reject) => {
    const script = document.createElement('script');
    script.src = path;
    script.onload = resolve;
    script.onerror = () => reject(new Error('无法载入 ' + path));
    document.body.append(script);
  });
}

// 离线图鉴的矢量图标只需要轮廓；不从输入文件复制事件、样式或外部引用。
function restoreSymbols(html, symbols) {
  const sprite = /<svg [^>]*class="svg-sprite"[^>]*>[\s\S]*?<\/svg>/.exec(html);
  if (!sprite) return {};
  const source = new DOMParser().parseFromString(sprite[0], 'image/svg+xml');
  const svg = name => document.createElementNS('http://www.w3.org/2000/svg', name);
  const container = svg('svg');
  container.classList.add('svg-sprite');
  container.setAttribute('aria-hidden', 'true');
  const valid = {};
  for (const [key, id] of Object.entries(symbols || {})) {
    if (!/^sym-[a-z0-9_-]+$/.test(id)) continue;
    const icon = source.getElementById(id);
    if (!icon) continue;
    const symbol = svg('symbol');
    symbol.id = id;
    symbol.setAttribute('viewBox', icon.getAttribute('viewBox') || '0 0 24 24');
    for (const shape of icon.querySelectorAll('path[d]')) {
      const path = svg('path');
      path.setAttribute('d', shape.getAttribute('d'));
      path.setAttribute('fill', 'currentColor');
      if (shape.getAttribute('fill-rule') === 'evenodd') path.setAttribute('fill-rule', 'evenodd');
      symbol.append(path);
    }
    if (symbol.childElementCount) { container.append(symbol); valid[key] = id; }
  }
  document.body.prepend(container);
  return valid;
}

try {
  const html = await read('../output/index.html');
  const match = /<script\b[^>]*\bid=["']codex-data["'][^>]*>([\s\S]*?)<\/script>/i.exec(html);
  if (!match) throw new Error('文件中没有图鉴资料');
  const data = JSON.parse(match[1]);
  if (!data.meta?.dataRevision || !data.reportCatalog || !data.heroes?.length) {
    throw new Error('图鉴资料不完整');
  }
  // 不执行输入页的脚本，也不导入其中的 HTML 或外部链接。
  data.svgSyms = restoreSymbols(html, data.svgSyms);
  for (const [key, value] of Object.entries(data.assets || {})) {
    if (!/^data:image\/webp;base64,[a-zA-Z0-9+/=]+$/.test(value)) delete data.assets[key];
  }
  document.getElementById('codex-data').textContent = JSON.stringify(data);
  document.getElementById('overlay-guide').innerHTML = (await read('overlay-guide/guide.html'))
    .replace(/src="([a-z-]+\.webp)"/g, 'src="overlay-guide/$1"');
  for (const path of [
    'app.js', 'gear-stats.js', 'hero-detail.js', 'sharing.js',
    '../report-server/publication-codec-v1.js', '../report-server/viewer-v1.js',
    '../report-server/publication-v1.js', 'publications.js', 'hidden-mechanics.js'
  ]) await loadScript(path);
  startGuide();
} catch (error) {
  root.textContent = error.message + '。请将完整的离线图鉴保存为 web/output/index.html 后刷新。';
  root.setAttribute('role', 'alert');
}
