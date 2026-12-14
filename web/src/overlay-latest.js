// The embedded R2 link remains usable offline and when GitHub is unavailable.
(async () => {
  const link = document.querySelector('a.nav-tool--download');
  if (!link || !/^https?:$/.test(location.protocol)) return;
  const repo = 'TanssiTx/MidwayOverlay';
  const version = link.querySelector('.download-platform span:last-child');
  if (!version) return;
  const legacy = version.textContent;
  version.textContent = '正在查新';
  const timeout = new AbortController();
  const timer = setTimeout(() => timeout.abort(), 6000);
  try {
    const response = await fetch('https://api.github.com/repos/' + repo + '/releases/latest', {
      credentials: 'omit', referrerPolicy: 'no-referrer', signal: timeout.signal
    });
    if (!response.ok) throw Error('HTTP ' + response.status);
    const release = await response.json();
    const tag = release.tag_name;
    if (release.draft !== false || release.prerelease !== false || typeof tag !== 'string' ||
        !/^v\d{4}\.\d{2}\.\d{2}\.(0|[1-9]\d{0,4})$/.test(tag)) throw Error('无效的发行标签');
    const name = 'MidwayOverlay-' + tag + '-win-x64.zip';
    const url = 'https://github.com/' + repo + '/releases/download/' + tag + '/' + name;
    const matches = release.assets.filter(a => a.name === name && a.state === 'uploaded');
    if (matches.length !== 1 || matches[0].browser_download_url !== url ||
        !Number.isSafeInteger(matches[0].size) || matches[0].size <= 0 ||
        !/^sha256:[a-f\d]{64}$/i.test(matches[0].digest)) throw Error('暂无可下载的正式版');
    const bytes = matches[0].size, size = (bytes / 1e6).toFixed(1) + ' MB';
    link.href = url;
    link.dataset.packageBytes = String(bytes);
    link.title = '下载奇境工具箱 · ' + tag + ' · Windows x64 · ZIP · ' + size;
    link.setAttribute('aria-label', link.title);
    version.textContent = tag;
    link.querySelector('.nav-item-count').textContent = size;
  } catch {
    version.textContent = legacy;
    link.title = '暂时无法取得 GitHub 最新版，点击下载' + legacy + '。';
    link.setAttribute('aria-label', '下载奇境工具箱 · ' + legacy);
  } finally {
    clearTimeout(timer);
  }
})();
