// DLsite-Boost-Helper
// Copyright (C) 2026 GornBear
// SPDX-License-Identifier: GPL-3.0-or-later
//
// 閒置時 DLsite／Ci-en 頁面會被導向這裡 (connecting.html#<原始網址>)，
// 等待代理就緒後再回到原始網址。

const href = location.href;
const raw = href.includes('#') ? href.slice(href.indexOf('#') + 1) : '';
let target = null;
try {
  const u = new URL(raw);
  if (/^https?:$/.test(u.protocol) && /(^|\.)(dlsite\.(com|jp)|ci-en\.(net|jp))$/i.test(u.hostname)) target = u.href;
} catch { /* 無效網址 */ }

const $ = id => document.getElementById(id);
$('target').textContent = target || '';

let done = false;
let dlboosterUrl = 'https://dlbooster.com/global/';
function go() {
  if (done || !target) return;
  done = true;
  location.replace(target);
}

function render(st) {
  if (!st || done) return;
  if (st.status === 'active' || st.status === 'disabled') { go(); return; }
  const error = st.status === 'error';
  $('spinner').hidden = error;
  $('actions').hidden = !error;
  $('title').textContent = error ? '無法建立代理連線' : '正在連線至 DLBooster 節點…';
  $('message').textContent = st.message || (error ? '' : '請稍候');
  $('message').className = error ? 'error' : 'muted';
  const needDlbooster = st.setup === 'dlbooster';
  if (error && needDlbooster) $('title').textContent = '請先下載 DLBooster';
  $('setup').hidden = !st.needsSetup;
  $('setup').textContent = needDlbooster ? '前往設定 DLBooster 資料夾' : '前往安裝本機程式';
  $('download').hidden = !needDlbooster;
  $('retry').hidden = !!st.needsSetup;
  dlboosterUrl = st.dlboosterUrl || dlboosterUrl;
}

async function send(msg) {
  try { return await chrome.runtime.sendMessage(msg); } catch { return null; }
}

chrome.runtime.onMessage.addListener(m => { if (m?.type === 'state') render(m.state); });

$('retry').addEventListener('click', async () => {
  $('spinner').hidden = false;
  $('actions').hidden = true;
  $('message').textContent = '重新嘗試中…';
  $('message').className = 'muted';
  render(await send({ type: 'retry' }));
});

$('setup').addEventListener('click', () => chrome.runtime.openOptionsPage());
$('download').addEventListener('click', () => window.open(dlboosterUrl, '_blank', 'noopener'));

$('disable').addEventListener('click', async () => {
  await send({ type: 'setEnabled', enabled: false });
  go();
});

if (!target) {
  $('title').textContent = '網址無效';
  $('spinner').hidden = true;
} else {
  (async () => {
    render(await send({ type: 'connectRequest' }));
    // 保險：定期輪詢 (service worker 可能剛被喚醒)
    setInterval(async () => render(await send({ type: 'getState' })), 1000);
  })();
}
