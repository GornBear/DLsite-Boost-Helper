// DLsite-Boost-Helper — options page
// Copyright (C) 2026 GornBear
// SPDX-License-Identifier: GPL-3.0-or-later

const $ = id => document.getElementById(id);
const extVersion = chrome.runtime.getManifest().version;
$('extVersion').textContent = extVersion;
$('footVersion').textContent = extVersion;

// 節點來源是 DLBooster 內附的 config.yaml：表示從未開啟過 DLBooster，清單可能已過期
const isBootstrap = source => /(^|[\\/])config\.yaml$/i.test(source || '');

let pollTimer = null;
let busy = false;

async function send(msg) {
  const r = await chrome.runtime.sendMessage(msg);
  if (r?.error) throw new Error(r.error);
  return r;
}

async function refresh() {
  if (busy) return;
  busy = true;
  let st;
  try { st = await send({ type: 'hostStatus' }); }
  catch (e) { st = { installed: false, error: e.message }; }
  finally { busy = false; }
  renderHost(st);
  const state = await send({ type: 'getState' }).catch(() => null);
  if (state) $('enabled').checked = state.enabled;
}

function renderHost(st) {
  const ok = st.installed;
  $('installed').hidden = !ok;
  $('notInstalled').hidden = ok;
  $('dirPanel').hidden = !ok;
  $('hostPill').textContent = ok ? '已安裝' : '尚未安裝';
  $('hostPill').className = `pill ${ok ? 'active' : 'error'}`;

  if (ok) {
    stopPolling();
    $('hostVersion').textContent = st.version;
    $('hostPath').textContent = st.exePath;
    hostFolder = st.exePath.replace(/\\[^\\]+$/, '');
    // 沒有內建節點：找不到 DLBooster 時無法使用，紅字提醒「請先下載 DLBooster」
    const missing = !st.dlboosterReady;
    const boot = !missing && isBootstrap(st.source);
    $('hostSource').textContent = missing ? '找不到 DLBooster（沒有可用的節點）'
      : `${st.source}（${st.nodeCount} 個節點${boot ? '，DLBooster 內附的初始清單' : ''}）`;
    $('bootstrapWarn').hidden = !boot;
    $('bootstrapWarn').textContent = boot ? '目前使用 DLBooster 內附的初始節點清單（config.yaml），可能不是最新的。建議開啟 DLBooster 並按一次「開始」，讓它下載最新的節點清單（會存成 user\\settings.dat），完成後可以關閉 DLBooster，再按「重新檢查」。' : '';
    $('hostSource').className = missing ? 'error' : '';
    if (missing) {
      const a = document.createElement('a');
      a.href = '#dirPanel';
      a.textContent = '→ 請先下載 DLBooster 並選擇資料夾';
      a.className = 'error-link';
      a.addEventListener('click', e => {
        e.preventDefault();
        $('dirPanel').scrollIntoView({ behavior: 'smooth', block: 'center' });
        $('browseDir').focus({ preventScroll: true });
      });
      $('hostSource').append(document.createElement('br'), a);
    }
    $('coreWarn').hidden = st.coreFound;
    const mismatch = st.version !== extVersion;
    $('versionWarn').hidden = !mismatch;
    $('versionWarn').textContent = mismatch
      ? `已註冊的本機程式版本 (${st.version}) 與擴充功能版本 (${extVersion}) 不同，可能是另一個資料夾的舊副本。` +
        '請雙擊目前擴充功能資料夾內的 DLsiteBoostHelperHost.exe 重新安裝。'
      : '';
    $('dlbMissing').hidden = !missing;
    $('dlbMissingReason').textContent = st.dlboosterDir
      ? `${st.dlboosterError || '讀不到節點清單'}（目前資料夾：${st.dlboosterDir}）`
      : '找不到 DLBooster。本擴充功能沒有內建任何節點，必須搭配 DLBooster 才能使用。';
    $('dlbPill').textContent = missing ? '找不到 DLBooster' : '已找到';
    $('dlbPill').className = `pill ${missing ? 'error' : 'active'}`;
    // 目前使用的資料夾 (手動選擇 / 自動偵測 / 未設定)
    const configured = st.configuredDir || '';
    let shown, cls = 'dir-show';
    if (configured && configured === st.dlboosterDir) shown = configured;
    else if (configured) { shown = `${configured}（已找不到 DLBooster）`; cls += ' error'; }
    else if (st.dlboosterDir) shown = `自動偵測：${st.dlboosterDir}`;
    else { shown = '尚未設定'; cls += ' muted'; }
    $('dirShow').textContent = shown;
    $('dirShow').title = shown;
    $('dirShow').className = cls;
    $('browseDir').className = missing ? 'primary' : '';
    $('autoDir').hidden = !configured;
  } else {
    $('hostError').textContent = st.error && !/尚未安裝/.test(st.error) ? `錯誤：${st.error}` : '';
    startPolling();
  }
}

function startPolling() {
  if (!pollTimer) pollTimer = setInterval(refresh, 3000);
}
function stopPolling() {
  clearInterval(pollTimer);
  pollTimer = null;
}

$('recheck1').addEventListener('click', refresh);
$('recheck2').addEventListener('click', refresh);

// 頁面內確認視窗：[取消] ............ [動作]
function askConfirm({ title, body, path, okText }) {
  const dlg = $('confirmDlg');
  $('confirmTitle').textContent = title;
  $('confirmBody').textContent = body;
  $('confirmPath').hidden = !path;
  $('confirmPath').textContent = path || '';
  $('confirmError').textContent = '';
  $('confirmOk').textContent = okText;
  $('confirmOk').disabled = false;
  $('confirmCancel').disabled = false;
  $('confirmCancel').textContent = '取消';
  dlg.showModal();
  $('confirmOk').focus();
  return new Promise(resolve => {
    const done = v => {
      $('confirmOk').onclick = $('confirmCancel').onclick = dlg.oncancel = null;
      resolve(v);
    };
    $('confirmOk').onclick = () => done(true);
    $('confirmCancel').onclick = () => { dlg.close(); done(false); };
    dlg.oncancel = () => done(false); // Esc
  });
}

function dialogBusy(text) {
  $('confirmOk').disabled = true;
  $('confirmCancel').disabled = true;
  $('confirmOk').textContent = text;
}

function dialogError(text) {
  $('confirmError').textContent = text;
  $('confirmCancel').disabled = false;
  $('confirmCancel').textContent = '關閉';
  $('confirmCancel').onclick = () => { $('confirmDlg').close(); $('confirmCancel').textContent = '取消'; refresh(); };
}

let hostFolder = '';

$('uninstall').addEventListener('click', async () => {
  const ok = await askConfirm({
    title: '解除安裝本機程式？',
    body: '正在使用的 DLsite 代理連線會中斷，自動代理也會停用。擴充功能會保留，資料夾內的檔案也不會被刪除，之後可以再雙擊 DLsiteBoostHelperHost.exe 重新安裝。',
    okText: '解除安裝'
  });
  if (!ok) return;
  dialogBusy('解除安裝中…');
  try {
    await send({ type: 'uninstallHost' });
    $('confirmDlg').close();
    refresh();
  } catch (e) {
    dialogError(`解除安裝失敗：${e.message}`);
  }
});

$('uninstallAll').addEventListener('click', async () => {
  const ok = await askConfirm({
    title: '解除安裝本機程式並移除擴充功能？',
    body: '會解除本機程式的註冊，並從 Chrome 移除此擴充功能。Chrome 不允許擴充功能刪除電腦上的檔案，移除後如有需要，請自行刪除這個資料夾：',
    path: hostFolder,
    okText: '全部移除'
  });
  if (!ok) return;
  dialogBusy('移除中…');
  try {
    await send({ type: 'uninstallHost' });
  } catch (e) {
    dialogError(`解除安裝本機程式失敗：${e.message}`);
    return;
  }
  try {
    // 已在上方確認過，不再顯示 Chrome 自己的確認視窗 (該視窗需要直接由點擊觸發，經過非同步步驟後會被拒絕)
    await chrome.management.uninstallSelf({ showConfirmDialog: false });
  } catch (e) {
    dialogError(`本機程式已解除安裝，但無法移除擴充功能：${e.message}。請到 chrome://extensions 手動移除。`);
  }
});

function dirMsg(text, cls = 'muted') {
  $('dirMsg').className = `small ${cls}`;
  $('dirMsg').textContent = text;
}

function dirButtons(disabled) {
  for (const id of ['browseDir', 'browseDir2', 'autoDir']) $(id).disabled = disabled;
}

function showDirResult(st) {
  if (st.dlboosterReady) dirMsg(`已設定。節點來源：${st.source}（${st.nodeCount} 個節點），下次開啟 DLsite 或 Ci-en 時生效。`, 'ok-text');
  else dirMsg('仍找不到 DLBooster：請先下載 DLBooster 並開啟一次，再選擇 DLBooster.exe 所在的資料夾。', 'error');
  renderHost({ installed: true, ...st });
}

// 由本機程式開啟 Windows 的「選擇資料夾」視窗 (網頁無法取得資料夾的完整路徑)
async function browseDir() {
  dirButtons(true);
  dirMsg('請在跳出的視窗中選擇 DLBooster.exe 所在的資料夾…（沒看到視窗的話，請查看工作列）');
  try {
    const st = await send({ type: 'browseDlboosterDir' });
    if (st.cancelled) { dirMsg(''); renderHost({ installed: true, ...st }); }
    else showDirResult(st);
  } catch (e) {
    dirMsg(e.message, 'error');
  } finally {
    dirButtons(false);
  }
}

$('browseDir').addEventListener('click', browseDir);
$('browseDir2').addEventListener('click', browseDir);

$('autoDir').addEventListener('click', async () => {
  dirButtons(true);
  try {
    showDirResult(await send({ type: 'setDlboosterDir', dir: '' }));
  } catch (e) {
    dirMsg(e.message, 'error');
  } finally {
    dirButtons(false);
  }
});

$('enabled').addEventListener('change', async e => {
  await send({ type: 'setEnabled', enabled: e.target.checked }).catch(() => {});
});

refresh();
