// DLsite-Boost-Helper — background service worker
// Copyright (C) 2026 GornBear
// SPDX-License-Identifier: GPL-3.0-or-later
//
// 本擴充功能不內建任何節點：節點清單由使用者電腦上的 DLBooster 提供 (經由本機程式讀取)。
//
// 流程：
//  觸發網站：DLsite（含 DLsite Play 等 *.dlsite.com 子網域）與 Ci-en。
//  閒置時：一條 DNR 規則把觸發網站的頁面導向 connecting.html（不會有任何請求先直連出去），
//          背景不執行任何程式（service worker 會被 Chrome 自動休眠）。
//  開啟觸發網站：connecting.html 通知背景 → connectNative 啟動本機 host → host 啟動 sing-box
//          → 測試所有節點延遲並選擇最快者 → 套用只針對 DLBooster 代理網域清單的 PAC → 頁面繼續載入。
//  使用中：每 15 秒檢查目前節點；DLsite 請求出現連線錯誤時立即檢查；
//          節點失效 → 重新測速並自動切換到可用節點，並重新載入載入失敗的分頁。
//  關閉所有觸發網站的分頁：等待 10 秒緩衝 → 清除代理設定 → 中斷 host（sing-box 一併結束）。

const HOST_NAME = 'com.dlsite_boost_helper.host';
const DLBOOSTER_URL = 'https://dlbooster.com/global/';
const TEST_URL = 'https://www.dlsite.com/favicon.ico';
// 開啟這些網站時才啟動代理（DLBooster 官方 QA：支援 DLsite 及 Ci-en、DLsite Play 等相關網站）
const TRIGGER_DOMAINS = ['dlsite.com', 'dlsite.jp', 'ci-en.net', 'ci-en.jp'];
const TRIGGER_PATTERNS = TRIGGER_DOMAINS.map(d => `*://*.${d}/*`);
const TRIGGER_REGEX = '^https?://([a-z0-9-]+\\.)*(' + TRIGGER_DOMAINS.map(d => d.replace(/\./g, '\\.')).join('|') + ')(:[0-9]+)?([/?#].*)?$';
const PROXIED_PATTERNS = chrome.runtime.getManifest().host_permissions.filter(p => !p.includes('127.0.0.1'));

const HEALTH_INTERVAL_MS = 15000;
const RETRY_INTERVAL_MS = 20000;
const STOP_GRACE_MS = 10000;
const TEST_TIMEOUT_MS = 5000;

const RULE_REDIRECT = 1; // dynamic：閒置時攔截觸發網站的主頁面
const RULE_ALLOW = 2;    // session：代理就緒後放行

const NET_ERRORS = new Set([
  'net::ERR_PROXY_CONNECTION_FAILED', 'net::ERR_SOCKS_CONNECTION_FAILED',
  'net::ERR_SOCKS_CONNECTION_HOST_UNREACHABLE', 'net::ERR_TUNNEL_CONNECTION_FAILED',
  'net::ERR_TIMED_OUT', 'net::ERR_CONNECTION_TIMED_OUT', 'net::ERR_CONNECTION_RESET',
  'net::ERR_CONNECTION_CLOSED', 'net::ERR_CONNECTION_REFUSED', 'net::ERR_CONNECTION_FAILED',
  'net::ERR_EMPTY_RESPONSE', 'net::ERR_SSL_PROTOCOL_ERROR', 'net::ERR_HTTP2_PROTOCOL_ERROR',
  'net::ERR_QUIC_PROTOCOL_ERROR', 'net::ERR_ADDRESS_UNREACHABLE'
]);

const STATUS_TEXT = {
  idle: '待機中',
  disabled: '已停用',
  starting: '連線中',
  active: '已連線',
  switching: '切換節點中',
  error: '連線失敗'
};

const S = {
  enabled: true,
  status: 'idle',
  message: '',
  port: null,          // native messaging port
  info: null,          // host 'started' 回應：proxyPort, apiPort, secret, nodes, rules, source
  current: null,       // 目前節點名稱
  nodes: [],           // {name, server, delay, ok, testedAt}
  events: [],          // {t, text}
  failStreak: 0,
  stopping: false,
  opRunning: false,
  erroredTabs: new Map(),
  timers: { health: null, retry: null, stop: null, recount: null, check: null }
};

// ------------------------------------------------------------------ 共用

let queue = Promise.resolve();
function enqueue(fn) {
  const run = queue.then(async () => {
    S.opRunning = true;
    try { return await fn(); } finally { S.opRunning = false; }
  });
  queue = run.catch(e => console.warn('[DLsite-Boost-Helper]', e));
  return run;
}

function log(text) {
  S.events.unshift({ t: Date.now(), text });
  S.events.length = Math.min(S.events.length, 30);
  chrome.storage.session.set({ events: S.events }).catch(() => {});
  broadcast();
}

function snapshot() {
  return {
    enabled: S.enabled,
    status: S.status,
    statusText: STATUS_TEXT[S.status] || S.status,
    message: S.message,
    current: S.current,
    nodes: S.nodes,
    proxyPort: S.info?.proxyPort ?? null,
    needsSetup: !!setupKind(S.message),
    setup: setupKind(S.message),     // 'host'：需要安裝本機程式；'dlbooster'：需要安裝 / 設定 DLBooster
    dlboosterUrl: DLBOOSTER_URL,
    source: S.info?.source ?? null,
    bootstrap: isBootstrap(S.info?.source),
    events: S.events
  };
}

function broadcast() {
  chrome.runtime.sendMessage({ type: 'state', state: snapshot() }).catch(() => {});
}

const BADGE = {
  idle: ['', '#888888'],
  disabled: ['OFF', '#888888'],
  starting: ['…', '#e69500'],
  switching: ['…', '#e69500'],
  active: ['ON', '#1a9c4a'],
  error: ['!', '#d93025']
};

function setStatus(status, message = '') {
  S.status = status;
  S.message = message;
  const [text, color] = BADGE[status] || ['', '#888888'];
  chrome.action.setBadgeText({ text }).catch(() => {});
  chrome.action.setBadgeBackgroundColor({ color }).catch(() => {});
  const cur = S.current ? `｜${S.current}` : '';
  chrome.action.setTitle({ title: `DLsite-Boost-Helper：${STATUS_TEXT[status] || status}${status === 'active' ? cur : ''}${message ? '\n' + message : ''}` }).catch(() => {});
  broadcast();
}

function clearTimer(name, interval = false) {
  if (S.timers[name]) (interval ? clearInterval : clearTimeout)(S.timers[name]);
  S.timers[name] = null;
}

// ------------------------------------------------------------------ DNR 規則

async function setRedirectRule(on) {
  const add = on ? [{
    id: RULE_REDIRECT,
    priority: 1,
    action: {
      type: 'redirect',
      redirect: { regexSubstitution: chrome.runtime.getURL('connecting.html') + '#\\0' }
    },
    condition: {
      regexFilter: TRIGGER_REGEX,
      resourceTypes: ['main_frame']
    }
  }] : [];
  await chrome.declarativeNetRequest.updateDynamicRules({ removeRuleIds: [RULE_REDIRECT], addRules: add });
}

async function setAllowRule(on) {
  const add = on ? [{
    id: RULE_ALLOW,
    priority: 2,
    action: { type: 'allow' },
    condition: { requestDomains: TRIGGER_DOMAINS, resourceTypes: ['main_frame'] }
  }] : [];
  await chrome.declarativeNetRequest.updateSessionRules({ removeRuleIds: [RULE_ALLOW], addRules: add });
}

// ------------------------------------------------------------------ 代理設定

function buildPac(port, rules) {
  const suffixes = [...new Set(rules.map(r => r.trim().toLowerCase().replace(/^\*\./, '').replace(/^\./, '')).filter(Boolean))];
  return `var SUFFIXES = ${JSON.stringify(suffixes)};
function FindProxyForURL(url, host) {
  host = host.toLowerCase();
  for (var i = 0; i < SUFFIXES.length; i++) {
    var s = SUFFIXES[i];
    if (host === s || (host.length > s.length && host.substring(host.length - s.length - 1) === '.' + s))
      return 'SOCKS5 127.0.0.1:${port}';
  }
  return 'DIRECT';
}`;
}

async function applyProxy() {
  const pac = buildPac(S.info.proxyPort, S.info.rules || []);
  await chrome.proxy.settings.set({
    value: { mode: 'pac_script', pacScript: { data: pac, mandatory: true } },
    scope: 'regular'
  });
  const st = await chrome.proxy.settings.get({});
  if (st.levelOfControl !== 'controlled_by_this_extension') {
    throw new Error('Chrome 的代理設定被其他擴充功能或系統原則控制，無法套用');
  }
  await setAllowRule(true);
}

async function clearProxy() {
  try {
    const st = await chrome.proxy.settings.get({});
    if (st.levelOfControl === 'controlled_by_this_extension') {
      await chrome.proxy.settings.clear({ scope: 'regular' });
    }
  } catch (e) { console.warn(e); }
}

// ------------------------------------------------------------------ Native host

const pending = new Map();
let nextId = 1;

function connectHost() {
  const port = chrome.runtime.connectNative(HOST_NAME);
  port.onMessage.addListener(onHostMessage);
  port.onDisconnect.addListener(() => onHostDisconnect(port));
  S.port = port;
}

function hostCall(cmd, timeout = 30000) {
  return new Promise((resolve, reject) => {
    if (!S.port) return reject(new Error('本機程式未連線'));
    const id = nextId++;
    const timer = setTimeout(() => { pending.delete(id); reject(new Error(`本機程式回應逾時 (${cmd})`)); }, timeout);
    pending.set(id, {
      resolve: m => { clearTimeout(timer); m.type === 'error' ? reject(new Error(m.message)) : resolve(m); },
      reject: e => { clearTimeout(timer); reject(e); }
    });
    try { S.port.postMessage({ id, cmd }); }
    catch (e) { pending.delete(id); clearTimeout(timer); reject(e); }
  });
}

function onHostMessage(m) {
  if (m.id != null && pending.has(m.id)) {
    const p = pending.get(m.id);
    pending.delete(m.id);
    p.resolve(m);
    return;
  }
  if (m.type === 'core-exited') {
    log(`代理核心意外結束 (code ${m.code})，正在重新啟動`);
    enqueue(recoverCore);
  }
}

function onHostDisconnect(port) {
  const err = chrome.runtime.lastError?.message || '';
  if (S.port !== port) return;
  S.port = null;
  for (const p of pending.values()) p.reject(new Error(friendlyHostError(err)));
  pending.clear();
  if (S.stopping || !S.info) return;
  // 執行中意外斷線：重新建立連線
  S.info = null;
  log(`本機程式中斷${err ? '：' + err : ''}，正在重新連線`);
  enqueue(async () => {
    await teardown();
    if (await dlsiteInUse()) await startSession();
    else setStatus(S.enabled ? 'idle' : 'disabled');
  });
}

const HOST_MISSING = '尚未安裝本機程式，請到擴充功能選項頁完成安裝';

// 節點來源是 DLBooster 內附的 config.yaml (從未開啟過 DLBooster，沒有 user\settings.dat)：清單可能已過期
const isBootstrap = source => /(^|[\\/])config\.yaml$/i.test(source || '');
function allFailedMessage() {
  return isBootstrap(S.info?.source)
    ? '所有節點皆無法連線：目前使用 DLBooster 內附的初始節點清單，可能已過期。請開啟 DLBooster 並按一次「開始」更新節點清單，更新後會自動重試'
    : '所有節點皆無法連線，將自動重試';
}

// 錯誤訊息需要使用者到選項頁處理的種類
function setupKind(msg) {
  if (!msg) return null;
  if (/找不到 DLBooster|讀不到節點清單/.test(msg)) return 'dlbooster';
  if (/選項頁/.test(msg)) return 'host';
  return null;
}

function friendlyHostError(msg) {
  if (/not found/i.test(msg)) return HOST_MISSING;
  if (/forbidden/i.test(msg)) return '本機程式未授權此擴充功能 (ID 不符)，請到擴充功能選項頁重新安裝';
  if (/exited/i.test(msg)) return '本機程式已結束';
  return msg || '本機程式中斷';
}

// 單次呼叫 (選項頁用：查詢狀態 / 設定 / 解除安裝)，每次會啟動一個獨立的 host 程序並在回應後結束
async function nativeOnce(msg) {
  let r;
  try {
    r = await chrome.runtime.sendNativeMessage(HOST_NAME, msg);
  } catch (e) {
    throw new Error(friendlyHostError(e?.message || String(e)));
  }
  if (r?.type === 'error') throw new Error(r.message);
  return r;
}

// 先前因為找不到本機程式 / DLBooster 而失敗：問題排除後清除錯誤，重新偵測 DLsite／Ci-en 分頁
function clearSetupError(st) {
  if (S.status !== 'error') return;
  const kind = setupKind(S.message);
  if (kind === 'host' || (kind === 'dlbooster' && st.dlboosterReady)) {
    setStatus(S.enabled ? 'idle' : 'disabled');
    scheduleRecount();
  }
}

async function hostStatus() {
  try {
    const st = await nativeOnce({ cmd: 'status' });
    clearSetupError(st);
    return { installed: true, ...st };
  } catch (e) {
    return { installed: false, error: e.message };
  }
}

// ------------------------------------------------------------------ Clash API (sing-box)

async function api(path, { method = 'GET', body, timeout = 10000 } = {}) {
  const info = S.info;
  if (!info) throw new Error('core not running');
  return fetch(`http://127.0.0.1:${info.apiPort}${path}`, {
    method,
    headers: { Authorization: `Bearer ${info.secret}`, ...(body ? { 'Content-Type': 'application/json' } : {}) },
    body: body ? JSON.stringify(body) : undefined,
    signal: AbortSignal.timeout(timeout),
    cache: 'no-store'
  });
}

async function testNode(name, timeout = TEST_TIMEOUT_MS) {
  let delay = null;
  try {
    const r = await api(`/proxies/${encodeURIComponent(name)}/delay?timeout=${timeout}&url=${encodeURIComponent(TEST_URL)}`,
      { timeout: timeout + 3000 });
    if (r.ok) {
      const j = await r.json();
      if (typeof j.delay === 'number' && j.delay > 0) delay = j.delay;
    }
  } catch { /* 失敗 */ }
  const n = S.nodes.find(x => x.name === name);
  if (n) { n.delay = delay; n.ok = delay != null; n.testedAt = Date.now(); }
  return delay;
}

async function testAllAndPickBest() {
  await Promise.all(S.nodes.map(n => testNode(n.name)));
  broadcast();
  const ok = S.nodes.filter(n => n.ok).sort((a, b) => a.delay - b.delay);
  return ok[0] || null;
}

async function selectNode(name) {
  const r = await api('/proxies/proxy', { method: 'PUT', body: { name } });
  if (!r.ok && r.status !== 204) throw new Error(`切換節點失敗 (HTTP ${r.status})`);
  S.current = name;
}

// ------------------------------------------------------------------ Session

async function dlsiteInUse() {
  const tabs = await chrome.tabs.query({ url: TRIGGER_PATTERNS });
  if (tabs.length) return true;
  const ctx = await chrome.runtime.getContexts({ contextTypes: ['TAB'] });
  return ctx.some(c => c.documentUrl && c.documentUrl.startsWith(chrome.runtime.getURL('connecting.html')));
}

function sessionRunning() {
  return !!S.port && !!S.info;
}

async function startSession() {
  if (!S.enabled || sessionRunning()) return;
  clearTimer('retry');
  setStatus('starting', '正在啟動本機代理核心…');
  try {
    if (!S.port) connectHost();
    const info = await hostCall('start');
    S.info = info;
    S.nodes = info.nodes.map(n => ({ name: n.name, server: n.server, delay: null, ok: null, testedAt: 0 }));
    S.current = null;
    setStatus('starting', `正在測試 ${S.nodes.length} 個節點…`);
    let best = await testAllAndPickBest();
    if (!best) {
      await restartCore();
      best = await testAllAndPickBest();
    }
    startMonitor();
    if (!best) {
      setStatus('error', allFailedMessage());
      log('所有節點皆無法連線');
      return;
    }
    await selectNode(best.name);
    await applyProxy();
    S.failStreak = 0;
    setStatus('active');
    log(`已連線：${best.name}（${best.delay} ms）`);
    reloadErroredTabs();
  } catch (e) {
    const msg = e?.message || String(e);
    await teardown();
    setStatus('error', msg);
    log(`啟動失敗：${msg}`);
    if (!setupKind(msg)) {
      clearTimer('retry');
      S.timers.retry = setTimeout(() => enqueue(async () => {
        if (S.status === 'error' && await dlsiteInUse()) await startSession();
      }), RETRY_INTERVAL_MS);
    }
  }
}

async function restartCore() {
  log('重新啟動代理核心');
  const info = await hostCall('restart');
  const before = S.nodes.map(n => n.name).join('\n');
  S.info = info;
  S.current = null;
  // 重新啟動時會重新讀取 DLBooster 的設定 (例如使用者剛開啟過 DLBooster 更新節點清單)
  S.nodes = info.nodes.map(n => S.nodes.find(o => o.name === n.name && o.server === n.server)
    || { name: n.name, server: n.server, delay: null, ok: null, testedAt: 0 });
  if (S.nodes.map(n => n.name).join('\n') !== before) log(`節點清單已更新（${S.nodes.length} 個節點）`);
}

async function recoverCore() {
  if (!S.port) return;
  try {
    S.info = await hostCall('start');
    S.current = null;
    await failover('代理核心已重新啟動');
  } catch (e) {
    setStatus('error', e.message);
  }
}

// 目前節點失效時：重新測試所有節點並切換到最佳者
async function failover(reason) {
  if (!sessionRunning()) return;
  const failed = S.current;
  setStatus('switching', reason);
  try {
    let best = await testAllAndPickBest();
    if (!best) {
      await restartCore();
      best = await testAllAndPickBest();
    }
    if (!best) {
      setStatus('error', allFailedMessage());
      if (S.events[0]?.text !== '所有節點皆無法連線') log('所有節點皆無法連線');
      return;
    }
    await selectNode(best.name);
    await applyProxy();
    S.failStreak = 0;
    setStatus('active');
    if (failed && failed !== best.name) log(`${failed} 失效，已自動切換至 ${best.name}（${best.delay} ms）`);
    else log(`使用 ${best.name}（${best.delay} ms）`);
    reloadErroredTabs();
  } catch (e) {
    // 由下一次 healthTick (status = error) 重試
    setStatus('error', e?.message || String(e));
  }
}

async function teardown() {
  stopMonitor();
  await clearProxy();
  await setAllowRule(false).catch(() => {});
  if (S.port) {
    S.stopping = true;
    try { await hostCall('stop', 5000); } catch { /* ignore */ }
    try { S.port.disconnect(); } catch { /* ignore */ }
    S.port = null;
    S.stopping = false;
  }
  S.info = null;
  S.current = null;
}

async function stopSession(reason) {
  clearTimer('retry');
  const wasRunning = sessionRunning() || S.status !== 'idle';
  await teardown();
  S.nodes.forEach(n => { n.delay = null; n.ok = null; });
  setStatus(S.enabled ? 'idle' : 'disabled');
  if (wasRunning && reason) log(reason);
}

// ------------------------------------------------------------------ 監控

function startMonitor() {
  clearTimer('health', true);
  S.timers.health = setInterval(healthTick, HEALTH_INTERVAL_MS);
}

function stopMonitor() {
  clearTimer('health', true);
  clearTimer('check');
}

function healthTick() {
  if (S.opRunning || !sessionRunning()) return;
  enqueue(async () => {
    if (!sessionRunning()) return;
    if (S.status === 'error') {
      await failover('重新嘗試連線');
      return;
    }
    if (S.status !== 'active' || !S.current) return;
    if (await testNode(S.current) != null) { S.failStreak = 0; broadcast(); return; }
    // 再確認一次，避免偶發逾時造成不必要的切換
    if (await testNode(S.current) != null) { S.failStreak = 0; broadcast(); return; }
    S.failStreak++;
    await failover(`${S.current} 無回應`);
  });
}

// DLsite 請求發生連線錯誤 → 立即檢查目前節點
function checkSoon() {
  if (S.timers.check || S.status !== 'active') return;
  S.timers.check = setTimeout(() => {
    S.timers.check = null;
    enqueue(async () => {
      if (S.status !== 'active' || !S.current) return;
      if (await testNode(S.current) != null) { broadcast(); return; }
      await failover(`${S.current} 連線錯誤`);
    });
  }, 1500);
}

function reloadErroredTabs() {
  const now = Date.now();
  for (const [tabId, t] of S.erroredTabs) {
    if (now - t < 120000) chrome.tabs.reload(tabId).catch(() => {});
  }
  S.erroredTabs.clear();
}

chrome.webRequest.onErrorOccurred.addListener(d => {
  if (!NET_ERRORS.has(d.error)) return;
  if (d.type === 'main_frame' && d.tabId >= 0) S.erroredTabs.set(d.tabId, Date.now());
  if (sessionRunning()) checkSoon();
}, { urls: PROXIED_PATTERNS });

// ------------------------------------------------------------------ 分頁偵測：開啟 / 關閉 DLsite、Ci-en

function scheduleRecount() {
  clearTimer('recount');
  S.timers.recount = setTimeout(recount, 500);
}

async function recount() {
  await ready;
  if (!S.enabled) return;
  const inUse = await dlsiteInUse();
  if (inUse) {
    clearTimer('stop');
    if (!sessionRunning() && S.status !== 'starting' && S.status !== 'error') enqueue(startSession);
  } else if (sessionRunning() || S.status === 'error' || S.status === 'starting') {
    if (S.timers.stop) return;
    S.timers.stop = setTimeout(() => {
      S.timers.stop = null;
      enqueue(async () => {
        if (await dlsiteInUse()) return;
        await stopSession('已關閉所有 DLsite／Ci-en 分頁，代理已停止');
      });
    }, STOP_GRACE_MS);
  }
}

chrome.tabs.onRemoved.addListener(scheduleRecount);
chrome.tabs.onReplaced.addListener(scheduleRecount);
chrome.tabs.onUpdated.addListener((tabId, info) => {
  if (info.url || info.status) scheduleRecount();
});

// ------------------------------------------------------------------ 訊息 (popup / connecting 頁)

chrome.runtime.onMessage.addListener((msg, sender, sendResponse) => {
  (async () => {
    await ready;
    switch (msg?.type) {
      case 'getState':
        return snapshot();
      case 'connectRequest':
        clearTimer('stop');
        if (S.enabled && !sessionRunning() && S.status !== 'starting') enqueue(startSession);
        return snapshot();
      case 'retry':
        clearTimer('stop');
        if (sessionRunning()) await enqueue(() => failover('手動重新測速'));
        else await enqueue(startSession);
        return snapshot();
      case 'retest':
        if (sessionRunning()) await enqueue(() => failover('重新測速'));
        return snapshot();
      case 'selectNode':
        if (sessionRunning()) {
          await enqueue(async () => {
            const d = await testNode(msg.name);
            await selectNode(msg.name);
            if (S.status === 'error') await applyProxy();
            setStatus('active');
            log(`手動切換至 ${msg.name}${d != null ? `（${d} ms）` : '（測試無回應）'}`);
          });
        }
        return snapshot();
      case 'hostStatus':
        return hostStatus();
      case 'browseDlboosterDir': {
        const st = await nativeOnce({ cmd: 'browseDir' });
        clearSetupError(st);
        return st;
      }
      case 'setDlboosterDir': {
        const st = await nativeOnce({ cmd: 'setConfig', dlboosterDir: msg.dir || '' });
        clearSetupError(st);
        return st;
      }
      case 'uninstallHost':
        await enqueue(() => stopSession('準備解除安裝本機程式'));
        await nativeOnce({ cmd: 'uninstall' });
        await setEnabled(false);
        log('已解除安裝本機程式，並停用自動代理');
        return { ok: true };
      case 'setEnabled':
        await setEnabled(!!msg.enabled);
        return snapshot();
      default:
        return null;
    }
  })().then(sendResponse, e => sendResponse({ error: e?.message || String(e) }));
  return true;
});

async function setEnabled(enabled) {
  S.enabled = enabled;
  await chrome.storage.local.set({ enabled });
  await setRedirectRule(enabled);
  if (!enabled) {
    await enqueue(() => stopSession('已停用自動代理'));
    setStatus('disabled');
  } else {
    setStatus('idle');
    log('已啟用自動代理');
    scheduleRecount();
  }
}

// ------------------------------------------------------------------ 初始化

async function init() {
  const { enabled = true } = await chrome.storage.local.get('enabled');
  const { events = [] } = await chrome.storage.session.get('events');
  S.enabled = enabled;
  S.events = events;
  await setRedirectRule(enabled);
  // service worker 重新啟動時，不可能仍持有 host 連線：清除殘留的代理設定
  await clearProxy();
  await setAllowRule(false);
  setStatus(enabled ? 'idle' : 'disabled');
}

const ready = init().catch(e => console.error('[DLsite-Boost-Helper] init failed', e));

chrome.runtime.onStartup.addListener(scheduleRecount);
chrome.runtime.onInstalled.addListener(({ reason }) => {
  scheduleRecount();
  // 第一次安裝：開啟選項頁引導安裝本機程式與設定 DLBooster
  if (reason === 'install') chrome.runtime.openOptionsPage();
});
ready.then(scheduleRecount);
