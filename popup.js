// DLsite-Boost-Helper — popup
// Copyright (C) 2026 GornBear
// SPDX-License-Identifier: GPL-3.0-or-later

const $ = id => document.getElementById(id);

async function send(msg) {
  try { return await chrome.runtime.sendMessage(msg); } catch { return null; }
}

function fmtTime(t) {
  const d = new Date(t);
  return d.toTimeString().slice(0, 8);
}

function render(st) {
  if (!st || st.error) return;
  const running = ['active', 'switching', 'error'].includes(st.status) && st.proxyPort;

  $('status').textContent = st.statusText;
  $('status').className = `pill ${st.status}`;
  $('enabled').checked = st.enabled;

  $('message').hidden = !st.message;
  $('message').textContent = st.message || '';
  $('message').className = `message ${st.status === 'error' ? 'error' : ''}`;
  $('setup').hidden = !st.needsSetup;
  $('setup').textContent = st.setup === 'dlbooster' ? '請先下載 DLBooster：前往設定' : '前往安裝本機程式';

  const cur = st.nodes.find(n => n.name === st.current);
  $('current').hidden = !st.current;
  $('currentName').textContent = st.current || '-';
  $('currentDelay').textContent = cur?.delay != null ? `${cur.delay} ms` : '';

  $('retest').disabled = !running || st.status === 'switching';

  const ul = $('nodes');
  ul.textContent = '';
  if (!st.nodes.length) {
    const li = document.createElement('li');
    li.className = 'muted small';
    li.textContent = '開啟 DLsite 或 Ci-en 後會自動測試節點';
    ul.append(li);
  }
  for (const n of st.nodes) {
    const li = document.createElement('li');
    li.className = n.name === st.current ? 'active' : '';
    const dot = document.createElement('span');
    dot.className = `dot ${n.ok === true ? 'ok' : n.ok === false ? 'bad' : ''}`;
    const name = document.createElement('span');
    name.className = 'name';
    name.textContent = n.name;
    name.title = n.server || '';
    const delay = document.createElement('span');
    delay.className = 'delay muted';
    delay.textContent = n.ok === true ? `${n.delay} ms` : n.ok === false ? '逾時' : '';
    li.append(dot, name, delay);
    if (running && n.name !== st.current) {
      const b = document.createElement('button');
      b.className = 'small-btn';
      b.textContent = '使用';
      b.addEventListener('click', async () => {
        b.disabled = true;
        render(await send({ type: 'selectNode', name: n.name }));
      });
      li.append(b);
    }
    ul.append(li);
  }

  const ev = $('events');
  ev.textContent = '';
  for (const e of st.events.slice(0, 8)) {
    const li = document.createElement('li');
    const t = document.createElement('span');
    t.className = 'muted';
    t.textContent = fmtTime(e.t) + ' ';
    li.append(t, document.createTextNode(e.text));
    ev.append(li);
  }
  if (!st.events.length) {
    const li = document.createElement('li');
    li.className = 'muted';
    li.textContent = '尚無紀錄';
    ev.append(li);
  }

  $('source').textContent = st.source ? `節點來源 (DLBooster)：${st.source}${st.bootstrap ? '（內附的初始清單，建議開啟一次 DLBooster 更新）' : ''}` : '';
}

$('enabled').addEventListener('change', async e => {
  render(await send({ type: 'setEnabled', enabled: e.target.checked }));
});

$('setup').addEventListener('click', () => chrome.runtime.openOptionsPage());
$('options').addEventListener('click', e => { e.preventDefault(); chrome.runtime.openOptionsPage(); });
$('optionsGear').addEventListener('click', () => chrome.runtime.openOptionsPage());

$('retest').addEventListener('click', async () => {
  $('retest').disabled = true;
  render(await send({ type: 'retest' }));
});

chrome.runtime.onMessage.addListener(m => { if (m?.type === 'state') render(m.state); });

(async () => render(await send({ type: 'getState' })))();
