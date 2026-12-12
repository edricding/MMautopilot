window.addEventListener("error", function (e) { try { __errHook(e.message + " @ " + (e.filename || "") + ":" + (e.lineno || 0)); } catch (x) {} });
/* 玛奇M Autopilot — UI 逻辑 */
const webview = window.chrome && window.chrome.webview;
const post = (m) => { try { webview.postMessage(m); } catch (e) { } };
function __errHook(msg) { try { post('jserr:' + String(msg).slice(0, 180)); } catch (e) {} }
const $ = (id) => document.getElementById(id);
const esc = (s) => String(s == null ? '' : s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

let S = { windows: [], bound: null, selected: -1, login: 'unknown', score: 0, scanning: false,
          engine: {}, api: {}, events: [], log: '' };

/* ================= 脚本数据（来自 scripts 文件夹） ================= */
let SCRIPTS = [];
let selectedScripts = [];


/* ================= 全局 Loading 层（HERMES 乱码动画 · 主题紫） ================= */
const bootEl = $('boot'), bootText = $('boot-text');
const BOOT_NOISE = '/=>\\|_<-*+~#%&?!:;';
const BOOT_WORD = 'LOADING';
let bootTimer = null, bootStartAt = 0, bootPending = false, bootGuard = null;
let firstStatus = true, wasScanning = false;

/* 每一帧：从左到右把乱码解析成 LOADING，末尾跟一个方块光标 */
function bootRender() {
  if (!bootText) return;
  const t = Date.now() - bootStartAt;
  const reveal = Math.floor(t / 60);
  let out = '';
  for (let i = 0; i < BOOT_WORD.length; i++) {
    if (i < reveal) out += BOOT_WORD[i];
    else out += BOOT_NOISE[Math.floor(Math.random() * BOOT_NOISE.length)];
  }
  const typing = reveal < BOOT_WORD.length;
  const blink = Math.floor(t / 620) % 2 === 0;
  bootText.textContent = out + ((typing || blink) ? '\u2588' : ' ');
}

function showBoot() {
  bootStartAt = Date.now();
  bootPending = true;
  if (bootEl) bootEl.classList.remove('is-off');
  if (!bootTimer) bootTimer = setInterval(bootRender, 46);
  bootRender();
  /* 安全阀：万一后端没回状态，最多 12 秒也要收掉，避免卡死 */
  if (bootGuard) clearTimeout(bootGuard);
  bootGuard = setTimeout(function () { bootPending = false; hideBoot(); }, 12000);
}

/* 载入完成 → 淡出；minMs 只用于避免启动时一闪而过 */
function hideBoot(minMs) {
  bootPending = false;
  if (bootGuard) { clearTimeout(bootGuard); bootGuard = null; }
  const wait = Math.max(0, (minMs || 0) - (Date.now() - bootStartAt));
  setTimeout(function () {
    if (bootEl) bootEl.classList.add('is-off');
    if (bootTimer) { clearInterval(bootTimer); bootTimer = null; }
  }, wait);
}

/* 所有需要等待后端返回的指令都走这里：显示 loading，收到下一次状态后淡出 */
function postLoading(msg) {
  showBoot();
  post(msg);
}

/* 导入 / 导出这类本地操作，用同一套 loading 表现 */
function withLoading(action, delay) {
  showBoot();
  setTimeout(function () { hideBoot(); if (action) action(); }, delay || 650);
}

/* ================= 页面切换 ================= */
function activatePage(name) {
  if (name === 'scripts' && !S.unlocked) {
    toast('请先完成状态校准，读取到角色信息后再进入脚本库');
    return;
  }
  document.querySelectorAll('.rail-btn[data-page]').forEach(b => b.classList.toggle('is-active', b.dataset.page === name));
  document.querySelectorAll('.page').forEach(p => p.classList.toggle('is-on', p.dataset.page === name));
}
document.querySelectorAll('.rail-btn[data-page]').forEach(btn => {
  btn.addEventListener('click', () => { if (!btn.disabled) activatePage(btn.dataset.page); });
});
(function () {
  const h = (location.hash || '').replace('#', '');
  if (h) activatePage(h);
})();

/* ================= 窗口接入 ================= */
const el = {
  pillGame: $('pill-game'), pillGameText: $('pill-game-text'), clock: $('clock'),
  scanBtn: $('btn-scan'), scanIcon: $('scan-icon'), scanHint: $('scan-hint'),
  winList: $('win-list'), winCount: $('win-count'), winEmpty: $('win-empty'),
  note: $('selected-note'), bindBtn: $('btn-bind'), autoBtn: $('btn-auto'),
  targetState: $('target-state'), preview: $('preview'), previewImg: $('preview-img'),
  kvProc: $('kv-proc'), kvSize: $('kv-size'), kvHandle: $('kv-handle'),
  loginTag: $('login-tag'), loginTitle: $('login-title'), loginScore: $('login-score'),
  loginBar: $('login-bar'),
  calBtn: $('btn-calibrate'), gotoScripts: $('btn-goto-scripts'), navScripts: $('nav-scripts'),
  accName: $('acc-name'), accGold: $('acc-gold'), accSilver: $('acc-silver'), accTribute: $('acc-tribute'),
  readyRow: $('ready-row'), readyText: $('ready-text'),
  accCard: $('account-card'), accLoadingText: $('acc-loading-text'),
  sbService: $('sb-service'), sbWindows: $('sb-windows'), sbBound: $('sb-bound'),
  sbUptime: $('sb-uptime'), sbToken: $('sb-token'), sbScripts: $('sb-scripts'),
  apiUrl: $('api-url'), apiToken: $('api-token'), apiState: $('api-state'),
  engineState: $('engine-state'), engineTask: $('engine-task'), enginePct: $('engine-pct'),
  engineBar: $('engine-bar'), engineMeta: $('engine-meta'),
  startBtn: $('btn-start'), pauseBtn: $('btn-pause'), stopBtn: $('btn-stop')
};

function renderApi() {
  const a = S.api || {};
  if (a.port) {
    el.apiUrl.textContent = 'http://' + a.ip + ':' + a.port;
    el.apiToken.textContent = 'TOKEN ' + a.token;
    el.apiState.textContent = '监听中';
    el.apiState.className = 'tag tag-green';
  } else {
    el.apiUrl.textContent = '服务未启动';
    el.apiToken.textContent = '—';
    el.apiState.textContent = '失败';
    el.apiState.className = 'tag tag-red';
  }
}

function renderEngine() {
  if (!el.engineState) return;                 // 本页不再显示挂机引擎
  const e = S.engine || {};
  const map = { idle: ['空闲', ''], running: ['挂机中', 'tag-violet'], paused: ['已暂停', 'tag-amber'], done: ['已完成', 'tag-green'], completed: ['已完成', 'tag-green'], stopped: ['已停止', 'tag-amber'], error: ['异常', 'tag-red'] };
  const running = e.state === 'running';
  const paused = e.state === 'paused';
  const done = e.state === 'done';
  el.engineState.textContent = running ? '运行中' : (paused ? '暂停中' : (done ? '已完成' : '未启动'));
  el.engineState.className = 'tag' + (running ? ' tag-live' : (paused ? ' tag-warn' : (done ? ' tag-green' : '')));
  const secs = e.elapsed || 0;
  const mm = Math.floor(secs / 60), ss = ('0' + (secs % 60)).slice(-2);
  const rounds = e.rounds || 0;
  const total = e.total || 0;
  const roundText = total > 0 ? '第 ' + rounds + ' / 共 ' + total + ' 轮' : '第 ' + rounds + ' 轮';
  el.engineMeta.textContent = roundText + ' · ' + ('0' + mm).slice(-2) + ':' + ss;
}

function renderList() {
  const list = el.winList;
  list.innerHTML = '';
  el.winCount.textContent = S.windows.length + ' 个窗口';
  el.winEmpty.classList.toggle('is-on', S.windows.length === 0);
  S.windows.forEach((w) => {
    const li = document.createElement('li');
    const btn = document.createElement('button');
    btn.className = 'win-item' + (w.game ? ' is-game' : '') + (w.i === S.selected ? ' is-selected' : '');
    const glyph = (w.title || w.proc || '?').trim().charAt(0).toUpperCase();
    btn.innerHTML =
      '<span class="win-glyph">' + esc(glyph) + '</span>' +
      '<span class="win-main"><b>' + esc(w.title) + '</b>' +
      '<span>' + esc(w.proc) + ' · ' + w.w + ' × ' + w.h + ' · ' + esc(w.handle) + '</span></span>' +
      '<span class="win-badge">' + (w.game ? '游戏' : '窗口') + '</span>';
    btn.addEventListener('click', () => selectWindow(w.i));
    li.appendChild(btn);
    list.appendChild(li);
  });
}

function selectWindow(i) {
  S.selected = (S.selected === i) ? -1 : i;
  renderList();
  const w = S.windows.find(x => x.i === S.selected);
  el.note.textContent = w ? w.title : '未选择窗口';
  el.bindBtn.disabled = !w;
}

function renderTarget() {
  const b = S.bound, has = !!b;
  el.targetState.textContent = has ? '已连接' : '空闲';
  el.kvProc.textContent = has ? b.proc : '—';
  el.kvSize.textContent = has ? (b.w + ' × ' + b.h) : '—';
  el.kvHandle.textContent = has ? (b.handle + ' / ' + b.cls) : '—';
  if (!has) el.preview.classList.remove('has-img');
}

function renderAccount() {
  const acc = S.account || {};
  const vst = S.verifyState || 'idle';
  const running = (vst === 'running') || !!S.busy;
  if (el.accCard) el.accCard.classList.toggle('is-busy', running);
  if (el.accLoadingText) el.accLoadingText.textContent = (S.busyLabel ? ('正在' + S.busyLabel + '…') : '正在读取游戏数据…');
  const fmt = (v) => (v === undefined || v === null || v < 0) ? '—' : String(v).replace(/\B(?=(\d{3})+(?!\d))/g, ',');
  if (el.accName) {
    el.accName.textContent = acc.name && acc.name.length > 0 ? (acc.name + (acc.level > 0 ? '  Lv.' + acc.level : '')) : '—';
    el.accGold.textContent = fmt(acc.gold);
    const pair = (v, cap) => (v === undefined || v === null || v < 0) ? '—'
      : (cap > 0 ? fmt(v) + ' / ' + fmt(cap) : fmt(v));
    el.accSilver.textContent = pair(acc.silver, acc.silverCap);
    el.accTribute.textContent = pair(acc.tribute, acc.tributeCap);
    const ready = !!S.ready;
    if (vst === 'fail') {
      el.readyRow.className = 'ready-row is-fail';
      el.readyText.textContent = S.verifyMsg || '数据读取失败，请重新点击校验';
    } else if (running) {
      el.readyRow.className = 'ready-row is-no';
      el.readyText.textContent = '正在读取游戏数据…';
    } else if (ready) {
      el.readyRow.className = 'ready-row is-ready';
      el.readyText.textContent = '准备完毕 · 可以开始挂机';
    } else {
      el.readyRow.className = 'ready-row is-no';
      el.readyText.textContent = '请点击「校验」读取角色信息';
    }
  }
  const map = {
    unknown: ['未校准', '', '等待校准基准画面'],
    in_game: ['已登录', 'tag-green', '已在游戏中'],
    unstable: ['画面波动', 'tag-amber', '画面与基准差异较大'],
    not_login: ['未登录', 'tag-red', '未检测到登录画面']
  };
  const m = map[S.login] || map.unknown;
  if (el.loginTag) { el.loginTag.textContent = m[0]; el.loginTag.className = 'tag ' + m[1]; }
  if (el.loginTitle) el.loginTitle.textContent = m[2];
  if (el.loginScore) el.loginScore.textContent = S.login === 'unknown' ? '--' : Math.round(S.score * 100);
  if (el.loginBar) el.loginBar.style.width = (S.login === 'unknown' ? 0 : Math.max(0, Math.min(1, S.score)) * 100) + '%';
  if (el.loginBar) el.loginBar.style.background = S.login === 'in_game' ? 'var(--green)'
    : S.login === 'unstable' ? 'var(--amber)' : S.login === 'not_login' ? 'var(--red)' : 'var(--violet)';
  const has = !!S.bound;
  if (el.calBtn) el.calBtn.disabled = !has;
  if (el.detBtn) el.detBtn.disabled = !has;
}

function renderHead() {
  try {
    const list = S.windows || [];
    const hasGame = list.some(function (x) { return x && x.game; });
    const bound = !!(S.bound || S.ready || (S.account && S.account.ok));
    if (el.pillGame) el.pillGame.className = 'pill' + (bound || hasGame ? ' is-game' : '');
    if (el.pillGameText) {
      const proc = (S.bound && S.bound.proc) ? S.bound.proc : '瑪奇 Mobile';
      el.pillGameText.textContent = bound ? ('已连接 · ' + proc)
        : (hasGame ? '发现游戏窗口' : '未检测到游戏');
    }
  } catch (e) {}
}

function renderStatusbar() { try { renderStatusbarBinding(); } catch (e) {} }

function onStatus(d) {
  S.windows = d.windows || [];
  S.bound = d.bound; S.login = d.login; S.score = d.score;
  S.scanning = d.scanning; S.topmost = d.topmost;
  S.engine = d.engine || {}; S.api = d.api || {};
  S.events = d.events || []; S.log = d.log || '';
  S.account = d.account || {};
  S.ready = !!d.ready;
  S.readyReason = d.readyReason || '';
  S.busy = !!d.busy;
  S.busyLabel = d.busyLabel || '';
  S.verifyState = d.verifyState || 'idle';
  S.dock = !!d.dock;
  S.verifyMsg = d.verifyMsg || '';
  if (d.scripts) {
    const sig = d.scripts.map(function (x) { return x.id + ':' + x.kb + ':' + x.broken; }).join('|');
    if (sig !== S.scriptSig) {
      S.scriptSig = sig; SCRIPTS = d.scripts;
      selectedScripts = selectedScripts.filter(function (id) { return SCRIPTS.some(function (x) { return x.id === id; }); });
      renderScripts();
    }
  }
  // ---- 就绪门禁：角色信息全部读到 + 校准完成 + 在游戏主界面，才解锁脚本库 ----
  // 校准完成（login = in_game）即可进入脚本库
  S.unlocked = !!S.ready;   // 后端 ready = 已绑定 + 校验通过
  if (el.navScripts) el.navScripts.disabled = !S.unlocked;
  if (el.gotoScripts) el.gotoScripts.disabled = !S.unlocked;
  if (el.calBtn) el.calBtn.disabled = !S.bound || S.scanning;
  if (firstStatus) { firstStatus = false; hideBoot(450); }
  else if (bootPending) { hideBoot(0); }   /* 任何一次状态回来 = 当前操作完成 */
  wasScanning = S.scanning;
  el.scanBtn.disabled = S.scanning;
  el.scanBtn.textContent = S.scanning ? '扫描中…' : '扫描窗口';
  el.scanIcon.classList.toggle('is-busy', S.scanning);
  el.scanHint.textContent = S.scanning ? '正在枚举桌面窗口…' : '列出桌面上的游戏与模拟器窗口';
  if (S.selected >= S.windows.length) S.selected = -1;
  renderList(); renderTarget(); renderAccount(); renderHead(); renderStatusbar(); renderApi(); renderEngine();
  try { renderConsole(); renderDockLog(); } catch (e) {}
  if (typeof setDockMode === 'function') setDockMode(S.dock);
  try { document.title = 'MM-' + (S.dock ? 'DOCK' : 'APP') + '-' + ((S.engine||{}).state || 'none') + '-' + ((S.engine||{}).rounds || 0); } catch(e) { document.title = 'MM-ERR'; }
  if (typeof renderDock === 'function') renderDock();
}

if (webview) {
  webview.addEventListener('message', (ev) => {
    const d = ev.data;
    if (!d || !d.t) return;
    if (d.t === 'preview') { el.previewImg.src = d.img; el.preview.classList.add('has-img'); return; }
    if (d.t === 'status') onStatus(d);
    if (d.t === 'ask') showAsk(d);
  });
}

document.querySelectorAll('[data-cmd]').forEach(b => b.addEventListener('click', () => post(b.dataset.cmd)));

const titlebar = $('titlebar');
titlebar.addEventListener('mousedown', (e) => {
  if (e.button !== 0 || e.target.closest('.win-actions')) return;
  post('drag');
});
titlebar.addEventListener('dblclick', (e) => {
  if (e.target.closest('.win-actions')) return;
  post('max');
});

el.scanBtn.addEventListener('click', () => { S.selected = -1; el.note.textContent = '未选择窗口'; el.bindBtn.disabled = true; postLoading('scan'); });
el.autoBtn.addEventListener('click', () => postLoading('auto'));
el.bindBtn.addEventListener('click', () => { if (S.selected >= 0) postLoading('bind:' + S.selected); });
el.calBtn.addEventListener('click', () => postLoading('verify'));
el.gotoScripts.addEventListener('click', () => { if (!el.gotoScripts.disabled) activatePage('scripts'); });
if (el.startBtn) {
  el.startBtn.addEventListener('click', () => {
    if (isEngineRunning()) { post('stop'); return; }
    post('start:dungeon-farm');
  });
  if (el.pauseBtn) el.pauseBtn.addEventListener('click', () => post('pause'));
  if (el.stopBtn) el.stopBtn.addEventListener('click', () => post('stop'));
}

/* ================= 脚本库 ================= */
const scriptList = $('script-list'), queueList = $('queue-list');
const planCount = $('plan-count'), queueTotal = $('queue-total'), runBtn = $('btn-run-plan');
const searchInput = $('script-search');

const PLAN = { loops: 3, gap: 30, retry: 2, order: 'seq', infinite: false };

let openFolders = new Set();

/** 把扁平脚本列表组织成树：{ folders:Map<path,node>, items:[script] } */
function buildScriptTree(list) {
  const root = { name: '', path: '', folders: new Map(), items: [] };
  list.forEach(function (s) {
    const f = (s.folder || '').replace(/\\/g, '/');
    if (!f) { root.items.push(s); return; }
    const parts = f.split('/');
    let node = root, path = '';
    parts.forEach(function (p) {
      path = path ? path + '/' + p : p;
      if (!node.folders.has(path)) node.folders.set(path, { name: p, path: path, folders: new Map(), items: [] });
      node = node.folders.get(path);
    });
    node.items.push(s);
  });
  return root;
}

function countIn(node) {
  let n = node.items.length;
  node.folders.forEach(function (c) { n += countIn(c); });
  return n;
}

function renderScripts() {
  const q = (searchInput.value || '').trim().toLowerCase();
  scriptList.innerHTML = '';

  const kw = SCRIPTS.filter(function (s) {
    return !q || s.name.toLowerCase().includes(q) || (s.author || '').toLowerCase().includes(q) ||
           (s.folder || '').toLowerCase().includes(q);
  });

  const tree = buildScriptTree(kw);
  const frag = document.createDocumentFragment();

  function scriptRow(s, depth) {
    const on = selectedScripts.includes(s.id);
    const li = document.createElement('li');
    li.className = 'tree-leaf';
    const btn = document.createElement('div');
    btn.className = 'script-item tree-leaf' + (on ? ' is-on' : '');
    btn.style.setProperty('--depth', depth);
    btn.innerHTML =
      '<span class="check"><svg viewBox="0 0 12 12"><path d="M2 6.2l2.6 2.6L10 3.4"/></svg></span>' +
      '<span class="script-main"><b>' + esc(s.name) + '</b>' +
      '<span>' + esc(s.type) + ' · ' + esc(s.author) + ' · ' + s.kb + ' KB · ' + s.steps + ' 步'
        + (s.postDelay > 0 ? ' · 间隔 ' + s.postDelay + 's' : '') + '</span></span>' +
      '<span class="script-meta">' + (s.minutes || 0) + ' min</span>';
    btn.addEventListener('click', function () { toggleScript(s.id); });
    li.appendChild(btn);
    return li;
  }

  function folderRow(node, depth) {
    const isOpen = openFolders.has(node.path) || !!q;   // 搜索时自动展开
    const li = document.createElement('li');
    const row = document.createElement('div');
    row.className = 'tree-folder' + (isOpen ? ' is-open' : '');
    row.style.setProperty('--depth', depth);
    row.innerHTML =
      '<svg class="tree-chev" viewBox="0 0 12 12" aria-hidden="true"><path d="M4.4 2.6L7.8 6l-3.4 3.4"/></svg>' +
      '<svg class="tree-folder-ico" viewBox="0 0 16 16" aria-hidden="true"><path d="M2 4.6A1.6 1.6 0 0 1 3.6 3h3l1.3 1.6H13a1 1 0 0 1 1 1v6.2A1.6 1.6 0 0 1 12.4 13H3.6A1.6 1.6 0 0 1 2 11.4z"/></svg>' +
      '<span class="tree-name">' + esc(node.name) + '</span>' +
      '<span class="tree-count">' + countIn(node) + '</span>';
    row.addEventListener('click', function () {
      if (openFolders.has(node.path)) openFolders.delete(node.path); else openFolders.add(node.path);
      renderScripts();
    });
    li.appendChild(row);

    if (isOpen) {
      const ul = document.createElement('ul');
      ul.className = 'tree-children';
      node.folders.forEach(function (c) { ul.appendChild(folderRow(c, depth + 1)); });
      node.items.forEach(function (s) { ul.appendChild(scriptRow(s, depth + 1)); });
      li.appendChild(ul);
    }
    return li;
  }

  tree.folders.forEach(function (node) { frag.appendChild(folderRow(node, 0)); });
  tree.items.forEach(function (s) { frag.appendChild(scriptRow(s, 0)); });
  scriptList.appendChild(frag);

  if (!kw.length) {
    const li = document.createElement('li');
    li.className = 'script-empty';
    li.textContent = q ? '没有匹配的脚本' : '脚本库是空的，去 scripts 文件夹放 .mmap 吧';
    scriptList.appendChild(li);
  }

  const cnt = $('script-count');
  if (cnt) cnt.textContent = SCRIPTS.length + ' 个脚本';
  renderQueue();
}

function selectScripts(ids) {
  selectedScripts = ids.filter(function (id) { return SCRIPTS.some(function (s) { return s.id === id; }); });
  renderScripts();
}

function toggleScript(id) {
  const i = selectedScripts.indexOf(id);
  if (i >= 0) selectedScripts.splice(i, 1); else selectedScripts.push(id);
  renderScripts();
}

function renderQueue() {
  planCount.textContent = '已选 ' + selectedScripts.length;
  runBtn.disabled = selectedScripts.length === 0;
  queueList.innerHTML = '';
  if (selectedScripts.length === 0) {
    queueList.innerHTML = '<li class="queue-empty">从左侧选择要挂机的脚本</li>';
    queueTotal.textContent = '0 个脚本 · 约 0 分钟';
    return;
  }
  let total = 0;
  selectedScripts.forEach((id, i) => {
    const s = SCRIPTS.find(x => x.id === id);
    if (!s) return;
    total += (s.minutes || 0);
    const it = document.createElement('li');
    it.className = 'queue-item';
    it.draggable = true;
    it.dataset.id = id;
    it.innerHTML = '<span class="queue-idx">' + (i + 1) + '</span>' +
      '<span class="queue-name">' + esc(s.name) + '</span>' +
      '<span class="queue-time">' + (s.minutes || 0) + ' min</span>';
    queueList.appendChild(it);
  });
  const mins = total * PLAN.loops + Math.max(0, selectedScripts.length - 1) * PLAN.gap / 60;
  queueTotal.textContent = PLAN.infinite
    ? selectedScripts.length + ' 个脚本 · 无限循环'
    : selectedScripts.length + ' 个脚本 · 循环 ' + PLAN.loops + ' 次 · 约 ' + Math.round(mins) + ' 分钟';
}

document.querySelectorAll('.stepper').forEach(st => {
  st.querySelectorAll('button').forEach(b => {
    b.addEventListener('click', () => {
      const key = st.dataset.key, dir = parseInt(b.dataset.step, 10);
      const lim = { loops: [1, 99], gap: [0, 600], retry: [0, 10] }[key];
      PLAN[key] = Math.min(lim[1], Math.max(lim[0], PLAN[key] + dir));
      syncPlanInputs();
      renderQueue();
    });
  });
});

/* 无限循环：不是真无限，等价于一个极大的次数 */
$('btn-infinite').addEventListener('click', () => {
  PLAN.infinite = !PLAN.infinite;
  const btn = $('btn-infinite');
  btn.classList.toggle('is-on', PLAN.infinite);
  const st = document.querySelector('.stepper[data-key="loops"]');
  if (st) st.classList.toggle('is-off', PLAN.infinite);
  syncPlanInputs();
  renderQueue();
});

$('btn-open-folder').addEventListener('click', () => post('folder'));

/* 执行队列拖动排序 */
let dragIdx = -1;
queueList.addEventListener('dragstart', (e) => {
  const it = e.target.closest('.queue-item');
  if (!it) return;
  dragIdx = Array.prototype.indexOf.call(queueList.children, it);
  it.classList.add('dragging');
  if (e.dataTransfer) { e.dataTransfer.effectAllowed = 'move'; try { e.dataTransfer.setData('text/plain', String(dragIdx)); } catch (x) { } }
});
queueList.addEventListener('dragover', (e) => {
  if (dragIdx < 0) return;
  e.preventDefault();
  const over = e.target.closest('.queue-item');
  if (!over) return;
  const dragging = queueList.children[dragIdx];
  if (!dragging || over === dragging) return;
  const rect = over.getBoundingClientRect();
  const after = (e.clientY - rect.top) > rect.height / 2;
  queueList.insertBefore(dragging, after ? over.nextSibling : over);
  dragIdx = Array.prototype.indexOf.call(queueList.children, dragging);
});
queueList.addEventListener('drop', (e) => { e.preventDefault(); });
queueList.addEventListener('dragend', (e) => {
  const it = e.target.closest('.queue-item');
  if (it) it.classList.remove('dragging');
  const ids = Array.prototype.map.call(queueList.querySelectorAll('.queue-item'), (x) => x.dataset.id)
    .filter(Boolean);
  if (ids.length) selectedScripts = ids;
  dragIdx = -1;
  renderQueue();
});

document.querySelectorAll('#seg-order button').forEach(b => {
  b.addEventListener('click', () => {
    document.querySelectorAll('#seg-order button').forEach(x => x.classList.toggle('is-on', x === b));
    PLAN.order = b.dataset.v;
  });
});

searchInput.addEventListener('input', renderScripts);

$('btn-import').addEventListener('click', () => postLoading('rescan'));

/* 脚本库刷新：点一下转一圈，完成后弹一下 */
const rescanBtn = $('btn-rescan');
if (rescanBtn) {
  rescanBtn.addEventListener('click', function () {
    if (rescanBtn.classList.contains('is-busy')) return;
    rescanBtn.classList.add('is-busy');
    post('rescan');
    setTimeout(function () {
      rescanBtn.classList.remove('is-busy');
      rescanBtn.classList.add('is-done');
      setTimeout(function () { rescanBtn.classList.remove('is-done'); }, 420);
      const n = (S.scripts || []).length;
      toast('脚本列表已刷新 · ' + n + ' 个脚本');
    }, 620);
  });
}

/* 开始 / 停止挂机：按钮、小窗、F7 / F8 共用同一套逻辑 */
function startFarming() {
  if (isEngineRunning()) { toast('已经在挂机中了'); return; }
  if (!S.ready) { toast('请先在「窗口接入」完成校验'); return; }
  if (selectedScripts.length === 0) { toast('请先选择脚本'); return; }
  const loops = PLAN.infinite ? 9999 : PlanValue('loops');
  post('queue:' + selectedScripts.join(';') + '|' + loops + '|' + PlanValue('gap') + '|' + PlanValue('retry') + '|' + PLAN.order);
  toast('已启动 · ' + selectedScripts.length + ' 个脚本');
}

function stopFarming() {
  if (!isEngineRunning()) { toast('当前没有在挂机'); return; }
  post('stop');
  toast('已请求停止');
}

/* C# 热键回调入口 */
window.__hotkey = function (action) {
  if (action === 'start') startFarming();
  else if (action === 'stop') stopFarming();
};

runBtn.addEventListener('click', () => {
  if (isEngineRunning()) stopFarming();
  else startFarming();
});

/* ================= 运行分析 ================= */
const SESSIONS = [
  { name: '骷髅洞窟 · 自动狩猎', meta: '第 3 轮 · 42 min', time: '12:38', warn: false },
  { name: '铁矿洞 · 采集循环', meta: '第 2 轮 · 26 min', time: '12:04', warn: false },
  { name: '每日委托 · 一条龙', meta: '完成 · 15 min', time: '11:46', warn: false },
  { name: '生活技能 · 自动钓鱼', meta: '中断 · 网络超时', time: '10:52', warn: true }
];
(function renderSessions() {
  const ul = $('session-list');
  SESSIONS.forEach(s => {
    const li = document.createElement('li');
    li.className = 'session';
    li.innerHTML = '<i class="' + (s.warn ? 'warn' : '') + '"></i>' +
      '<span class="session-main"><b>' + esc(s.name) + '</b><span>' + esc(s.meta) + '</span></span>' +
      '<span class="session-time">' + s.time + '</span>';
    ul.appendChild(li);
  });
})();

document.querySelectorAll('#seg-range button').forEach(b => {
  b.addEventListener('click', () => {
    document.querySelectorAll('#seg-range button').forEach(x => x.classList.toggle('is-on', x === b));
  });
});

/* ================= 提示气泡 ================= */
let toastTimer = null;
function toast(msg) {
  let t = $('toast');
  if (!t) {
    t = document.createElement('div');
    t.id = 'toast';
    t.style.cssText = 'position:fixed;left:50%;bottom:64px;transform:translateX(-50%);background:#221B38;color:#fff;' +
      'font-size:12px;padding:9px 14px;border-radius:9px;box-shadow:0 10px 26px rgba(20,12,45,.3);z-index:99;' +
      'opacity:0;transition:opacity .2s, transform .2s;pointer-events:none;';
    document.body.appendChild(t);
  }
  t.textContent = msg;
  t.style.opacity = '1';
  t.style.transform = 'translateX(-50%) translateY(-4px)';
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => {
    t.style.opacity = '0';
    t.style.transform = 'translateX(-50%) translateY(0)';
  }, 2000);
}

/* ================= 时钟 / 运行时长 ================= */
const bootAt = Date.now();
setInterval(() => {
  const d = new Date(), p = (n) => String(n).padStart(2, '0');
  if (el.clock) el.clock.textContent = p(d.getHours()) + ':' + p(d.getMinutes()) + ':' + p(d.getSeconds());
  const sec = Math.floor((Date.now() - bootAt) / 1000);
  if (el.sbUptime) el.sbUptime.textContent = p(Math.floor(sec / 3600)) + ':' + p(Math.floor(sec / 60) % 60) + ':' + p(sec % 60);
}, 1000);

renderScripts();
renderStatusbar();
const __keepBoot = (location.search || '').indexOf('boot=1') >= 0;
if (__keepBoot) firstStatus = false;
showBoot();
post('status');
setTimeout(function () { if (firstStatus) { firstStatus = false; hideBoot(0); } }, 12000);

/* ================= 状态轮询（走本地 HTTP，绕开 WebView 桥接） ================= */
const API_PORTS = [8737, 8738, 8739, 8740, 8741, 8742, 8743, 8744];
let apiPort = 0;
let pollFail = 0;

function apiUrl(path) {
  return 'http://127.0.0.1:' + (apiPort || 8737) + path + (path.indexOf('?') >= 0 ? '&' : '?') + 't=' + Date.now();
}

function probeApi(done) {
  let i = 0;
  (function next() {
    if (i >= API_PORTS.length) { done(false); return; }
    const port = API_PORTS[i++];
    const xhr = new XMLHttpRequest();
    xhr.open('GET', 'http://127.0.0.1:' + port + '/api/status?t=' + Date.now(), true);
    xhr.timeout = 1500;
    xhr.onload = function () {
      if (xhr.status === 200) { apiPort = port; done(true); }
      else next();
    };
    xhr.onerror = xhr.ontimeout = next;
    xhr.send();
  })();
}

function pollStatus() {
  const xhr = new XMLHttpRequest();
  xhr.open('GET', apiUrl('/api/status'), true);
  xhr.timeout = 3000;
  xhr.onload = function () {
    if (xhr.status !== 200) { pollFail++; return; }
    try { onStatus(JSON.parse(xhr.responseText)); pollFail = 0; } catch (e) { }
  };
  xhr.onerror = xhr.ontimeout = function () { pollFail++; };
  xhr.send();
}

function startApiPoll() {
  probeApi(function (ok) {
    if (!ok) { setTimeout(startApiPoll, 1500); return; }
    pollStatus();
    setInterval(pollStatus, 700);
    setInterval(pollPreview, 1500);
  });
}

function pollPreview() {
  if (!apiPort) return;
  const img = $('preview-img');
  if (!img || !S.bound) return;
  const url = apiUrl('/api/preview');
  const probe = new Image();
  probe.onload = function () { img.src = url; $('preview').classList.add('has-img'); };
  probe.src = url;
}

startApiPoll();

/* ============ 定时强制刷新顶部胶囊/状态栏 ============
   这两个小区域之前会出现"数据对但文字旧"的情况，
   直接定时用当前 S 重绘，不再依赖 onStatus 的调用顺序。 */
function forceChromeRefresh() {
  try { renderHead(); } catch (e) { }
  try { renderStatusbar(); } catch (e) { }
}
setInterval(forceChromeRefresh, 800);

/* 运行状态：暂停/停止按钮可用性 */
function updateRunButtons() {
  const e = S.engine || {};
  const running = e.state === 'running' || e.state === 'paused';
  if (el.pauseBtn) {
    el.pauseBtn.disabled = !running;
    el.pauseBtn.textContent = e.state === 'paused' ? '继续' : '暂停';
  }
  if (el.stopBtn) el.stopBtn.disabled = !running;
  if (el.startBtn) {
    el.startBtn.disabled = !S.ready && !running;
    el.startBtn.textContent = running ? 'F8 停止挂机' : 'F7 开始挂机';
    el.startBtn.classList.toggle('is-stop', running);
  }
  if (runBtn) {
    runBtn.disabled = running ? false : (!S.ready || selectedScripts.length === 0);
    runBtn.textContent = running ? 'F8 停止挂机' : 'F7 开始挂机';
    runBtn.classList.toggle('is-stop', running);
  }
}
setInterval(updateRunButtons, 700);

/* ================= 吸附小窗 v2 ================= */
const DOCK = { on: false };   // 参数统一放在 PLAN，大小窗共用

function isEngineRunning() {
  const st = (S.engine || {}).state;
  return st === 'running' || st === 'paused';
}

let DOCK_APP_STASH = null;

function setDockMode(on) {
  on = !!on;
  DOCK.on = on;
  document.body.classList.toggle('is-dock', on);
  const d = $('dock');
  const app = document.querySelector('.app');

  if (on) {
    // 进小窗：把主界面整块从 DOM 移除 —— 物理上不可能再有元素漏到小窗
    if (app && app.parentNode) { DOCK_APP_STASH = app; app.parentNode.removeChild(app); }
    if (d) { d.hidden = false; d.removeAttribute('hidden'); }
    renderDock();
  } else {
    if (DOCK_APP_STASH && !document.querySelector('.app')) {
      document.body.appendChild(DOCK_APP_STASH);
      DOCK_APP_STASH = null;
    }
    if (d) d.hidden = true;
    try { renderConsole(); } catch (e) {}
  }
}

function renderDockScripts() {
  const ul = $('dock-scripts');
  if (!ul) return;
  ul.innerHTML = '';

  const tree = buildScriptTree(SCRIPTS || []);
  const frag = document.createDocumentFragment();

  function leaf(s, depth) {
    const on = selectedScripts.indexOf(s.id) >= 0;
    const li = document.createElement('li');
    li.className = (on ? 'is-on ' : '') + 'tree-leaf';
    li.style.setProperty('--depth', depth);
    li.setAttribute('role', 'option');
    li.setAttribute('aria-selected', on ? 'true' : 'false');
    li.tabIndex = 0;
    li.innerHTML =
      '<svg class="chk" viewBox="0 0 12 12" aria-hidden="true"><path d="M2 6.2l2.6 2.6L10 3.4"/></svg>' +
      '<div class="row1"><b>' + esc(s.name) + '</b><span class="dur">' + (s.minutes || 0) + ' min</span></div>' +
      '<small>' + esc(s.type) + ' · ' + s.steps + ' 步</small>';
    const toggle = function () {
      const i = selectedScripts.indexOf(s.id);
      if (i >= 0) selectedScripts.splice(i, 1); else selectedScripts.push(s.id);
      renderDockScripts();
      renderDock();
    };
    li.addEventListener('click', toggle);
    li.addEventListener('keydown', function (ev) {
      if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); toggle(); }
    });
    frag.appendChild(li);
  }

  function folder(node, depth) {
    const open = openFolders.has(node.path);
    const li = document.createElement('li');
    li.className = 'tree-folder-row';
    li.style.setProperty('--depth', depth);
    li.innerHTML =
      '<svg class="tree-chev" viewBox="0 0 12 12" aria-hidden="true"><path d="M4.4 2.6L7.8 6l-3.4 3.4"/></svg>' +
      '<svg class="tree-folder-ico" viewBox="0 0 16 16" aria-hidden="true"><path d="M2 4.6A1.6 1.6 0 0 1 3.6 3h3l1.3 1.6H13a1 1 0 0 1 1 1v6.2A1.6 1.6 0 0 1 12.4 13H3.6A1.6 1.6 0 0 1 2 11.4z"/></svg>' +
      '<span class="tree-name">' + esc(node.name) + '</span>' +
      '<span class="tree-count">' + countIn(node) + '</span>';
    li.addEventListener('click', function () {
      if (openFolders.has(node.path)) openFolders.delete(node.path); else openFolders.add(node.path);
      renderDockScripts();
    });
    frag.appendChild(li);
    if (open) {
      node.folders.forEach(function (c) { folder(c, depth + 1); });
      node.items.forEach(function (s) { leaf(s, depth + 1); });
    }
  }

  tree.folders.forEach(function (n) { folder(n, 0); });
  tree.items.forEach(function (s) { leaf(s, 0); });
  ul.appendChild(frag);

  const cnt = $('dock-count');
  if (cnt) cnt.textContent = '已选 ' + selectedScripts.length;
}

function renderDock() {
  if (!DOCK.on) return;
  const e = S.engine || {};
  const el2 = $('dock-elapsed');
  if (el2) {
    const secs = e.elapsed || 0;
    const mm = String(Math.floor(secs / 60)).padStart(2, '0');
    const ss = String(secs % 60).padStart(2, '0');
    const rt2 = (e.total || 0) > 0 ? ('第 ' + (e.rounds || 0) + ' / 共 ' + e.total + ' 轮') : ('第 ' + (e.rounds || 0) + ' 轮');
    el2.textContent = rt2 + ' · ' + mm + ':' + ss;
  }
  const running = isEngineRunning();
  const run = $('dock-run');
  if (run) {
    run.disabled = running ? false : (!S.ready || selectedScripts.length === 0);
    run.textContent = running ? 'F8 停止挂机' : 'F7 开始挂机';
    run.classList.toggle('is-stop', running);
  }

  const lo = $('dock-loops'), ga = $('dock-gap'), rt = $('dock-retry');
  if (lo) { lo.value = PLAN.infinite ? '∞' : PlanValue('loops'); lo.readOnly = !!PLAN.infinite; }
  if (ga) ga.value = PlanValue('gap');
  if (rt) rt.value = PlanValue('retry');
  const inf = $('dock-infinite');
  if (inf) inf.setAttribute('aria-pressed', PLAN.infinite ? 'true' : 'false');
  document.querySelectorAll('#dock-order button').forEach(function (b) {
    b.classList.toggle('is-on', b.dataset.v === PLAN.order);
  });

  renderDockLog();
  renderDockScripts();
}

(function initDock() {
  const bar = $('dock-bar');
  if (bar) bar.addEventListener('mousedown', function (e) {
    if (e.target.closest('button')) return;
    post('drag');
  });

  const btnDock = $('btn-dock');
  if (btnDock) btnDock.addEventListener('click', function () { post('dock:on'); });
  const expand = $('dock-expand');
  if (expand) expand.addEventListener('click', function () { post('dock:off'); });
  const close = $('dock-close');
  if (close) close.addEventListener('click', function () { post('quit'); });

  const run = $('dock-run');
  if (run) run.addEventListener('click', function () {
    if (isEngineRunning()) stopFarming();
    else startFarming();
  });

  document.querySelectorAll('.dock-step button').forEach(function (b) {
    b.addEventListener('click', function () {
      if (PLAN.infinite && b.dataset.dstep) return;
      if (b.dataset.dstep) { PLAN.loops = Math.max(1, Math.min(99, PLAN.loops + parseInt(b.dataset.dstep, 10))); }
      else if (b.dataset.gstep) { PLAN.gap = Math.max(0, Math.min(600, PLAN.gap + parseInt(b.dataset.gstep, 10))); }
      else if (b.dataset.rstep) { PLAN.retry = Math.max(0, Math.min(10, PLAN.retry + parseInt(b.dataset.rstep, 10))); }
      renderDock(); syncPlanInputs(); renderQueue();
    });
  });

  const inf = $('dock-infinite');
  if (inf) inf.addEventListener('click', function () { PLAN.infinite = !PLAN.infinite; renderDock(); syncPlanInputs(); renderQueue(); });

  document.querySelectorAll('#dock-order button').forEach(function (b) {
    b.addEventListener('click', function () { PLAN.order = b.dataset.v; renderDock(); });
  });
})();

/* ================= 日志与可拖拉分隔条 ================= */
function parseEvent(ev) {
  const m = /^(\d{2}:\d{2}:\d{2})\s+(.*)$/.exec(ev || '');
  return m ? { t: m[1], m: m[2] } : { t: '', m: ev || '' };
}
function eventClass(msg) {
  if (/失败|错误|异常|不可用/.test(msg)) return 'is-err';
  if (/校验通过|已完成|成功/.test(msg)) return 'is-ok';
  return '';
}

const LOGBUF = { lines: [], seen: {} };
function pushLogEvents(evs) {
  (evs || []).forEach(function (ev) {
    if (!ev || LOGBUF.seen[ev]) return;
    LOGBUF.seen[ev] = 1;
    LOGBUF.lines.push(ev);
  });
  if (LOGBUF.lines.length > 200) LOGBUF.lines.length = 200;
  // 清理 seen 里已滚出缓冲的记录，避免无限增长
  if (Object.keys(LOGBUF.seen).length > 400) LOGBUF.seen = {};
}

/** 运行日志倒序：按行首 HH:mm:ss 从新到旧排序 */
function sortLogDesc(lines) {
  if (!lines || lines.length < 2) return lines || [];
  return lines.slice().sort(function (a, b) {
    const ta = String(a).slice(0, 8), tb = String(b).slice(0, 8);
    return tb.localeCompare(ta);
  });
}

function renderConsole() { try { renderLogPanel(); } catch (e) {} }
function renderDockLog() {
  const box = $('dock-log');
  if (!box) return;
  pushLogEvents(S.events);
  box.innerHTML = sortLogDesc(LOGBUF.lines).map(function (ev) {
    const p = parseEvent(ev);
    return '<div><span class="t">' + esc(p.t) + '</span>' + esc(p.m) + '</div>';
  }).join('');
  const meta = $('dock-log-meta');
  if (meta) meta.textContent = LOGBUF.lines.length + ' 条';
}

let logUnread = 0;

function renderLogPanel() {
  const body = $('logpanel-body');
  if (!body) return;
  pushLogEvents(S.events);
  const arr = sortLogDesc(LOGBUF.lines);   // 最新在最上面
  const count = $('logpanel-count');
  if (count) count.textContent = String(arr.length);
  if (!arr.length) { body.innerHTML = '<div class="empty">暂无日志</div>'; return; }
  body.innerHTML = arr.map(function (ev, i) {
    const p = parseEvent(ev);
    return '<div class="ln ' + eventClass(p.m) + (i === 0 ? ' is-new' : '') + '">' +
      '<time>' + esc(p.t) + '</time><span>' + esc(p.m) + '</span></div>';
  }).join('');
  const panel = $('logpanel');
  const savedLh = parseInt(localStorage.getItem('logpanelH') || '0', 10);
  if (savedLh > 0) panel.style.setProperty('--logpanel-h', savedLh + 'px');

  const btn = $('sb-log-toggle');
  if (panel && panel.classList.contains('is-off') && arr.length > logUnread) {
    logUnread = arr.length;
    if (btn) btn.classList.add('has-new');
  }
}

function setLogPanel(open) {
  const panel = $('logpanel');
  const btn = $('sb-log-toggle');
  if (!panel) return;
  panel.classList.toggle('is-off', !open);
  panel.hidden = !open;
  panel.setAttribute('aria-hidden', open ? 'false' : 'true');
  if (btn) {
    btn.setAttribute('aria-expanded', open ? 'true' : 'false');
    btn.title = open ? '关闭运行日志' : '打开运行日志';
    if (open) { btn.classList.remove('has-new'); logUnread = LOGBUF.lines.length; }
  }
  if (open) renderLogPanel();
}

/** 通用竖向拖拽：拖动调整目标元素高度 */
function makeSplitter(dragEl, opts) {
  if (!dragEl) return;
  let startY = 0, startH = 0;
  const onMove = function (e) {
    const dy = (e.touches ? e.touches[0].clientY : e.clientY) - startY;
    const h = Math.max(opts.min, Math.min(opts.max(), startH - dy));
    opts.apply(h);
  };
  const onUp = function () {
    document.removeEventListener('mousemove', onMove);
    document.removeEventListener('mouseup', onUp);
    document.body.style.userSelect = '';
    opts.done && opts.done();
  };
  dragEl.addEventListener('mousedown', function (e) {
    e.preventDefault();
    startY = e.clientY;
    startH = opts.read();
    document.body.style.userSelect = 'none';
    document.addEventListener('mousemove', onMove);
    document.addEventListener('mouseup', onUp);
  });
}

(function initLogPanel() {
  const panel = $('logpanel');
  if (!panel) return;

  const btn = $('sb-log-toggle');
  if (btn) btn.addEventListener('click', function () {
    setLogPanel(panel.classList.contains('is-off'));
  });
  const close = $('logpanel-close');
  if (close) close.addEventListener('click', function () { setLogPanel(false); });
  const clear = $('logpanel-clear');
  if (clear) clear.addEventListener('click', function () {
    LOGBUF.lines.length = 0; LOGBUF.seen = {}; renderLogPanel();
  });

  makeSplitter($('logpanel-grip'), {
    read: function () { return panel.getBoundingClientRect().height; },
    min: 120,
    max: function () { return Math.round(window.innerHeight * 0.6); },
    apply: function (h) { panel.style.setProperty('--logpanel-h', h + 'px'); },
    done: function () { localStorage.setItem('logpanelH', String(Math.round(panel.getBoundingClientRect().height))); }
  });

  // 小窗日志拖拽
  const blk = $('dock-log-block');
  if (blk) {
    const hs = parseInt(localStorage.getItem('dockLogH') || '0', 10);
    if (hs > 0) blk.style.setProperty('--dock-log-h', hs + 'px');
    makeSplitter($('dock-grip'), {
      read: function () { return blk.getBoundingClientRect().height; },
      min: 140,
      max: function () { return Math.round(window.innerHeight * 0.5); },
      apply: function (h) { blk.style.setProperty('--dock-log-h', h + 'px'); },
      done: function () { localStorage.setItem('dockLogH', String(Math.round(blk.getBoundingClientRect().height))); }
    });
  }

  renderLogPanel();
})();

/* 状态栏绑定状态 */
function renderStatusbarBinding() {
  const svcDot = $('sb-service-dot'), svcTxt = $('sb-service-text');
  const bindDot = $('sb-binding-dot'), bindTxt = $('sb-binding-text');
  const api = S.api || {};
  if (svcDot && svcTxt) {
    const on = !!api.port;
    svcDot.className = 'sb-dot' + (on ? ' is-on' : ' is-warn');
    svcDot.title = on ? '监听服务已就绪' : '监听服务未就绪';
    svcTxt.textContent = '监听服务';
  }
  if (bindTxt) {
    const bound = !!S.bound;
    bindTxt.textContent = bound ? ('已绑定 ' + (S.bound.title || S.bound.proc || '')) : '未绑定窗口';
  }
  const tok = $('sb-token');
  if (tok) tok.textContent = 'TOKEN ' + (api.token || '—');
  const sc = $('sb-scripts');
  if (sc) sc.textContent = '脚本 ' + (SCRIPTS ? SCRIPTS.length : 0);
}
setInterval(renderStatusbarBinding, 800);
renderStatusbarBinding();

/* 状态栏必须是 .app 的最后一个子节点，才能全宽贴底 */
(function relocateStatusbar() {
  try {
    var app = document.querySelector('.app');
    var sb = document.querySelector('.statusbar');
    if (app && sb && sb.parentElement !== app) app.appendChild(sb);
  } catch (e) {}
})();


/* 标题栏「收起为小窗」按钮：只在脚本库页面显示 */
(function dockTitlebarButton() {
  function isScriptsPage() {
    try {
      var p = document.querySelector('.page.is-on');
      return !!p && p.dataset && p.dataset.page === 'scripts';
    } catch (e) { return false; }
  }

  function getBtn() {
    var actions = document.querySelector('.win-actions');
    if (!actions) return null;
    var b = actions.querySelector('[data-cmd^="dock"]');
    if (b) return b;
    b = document.createElement('button');
    b.className = 'win-btn win-dock';
    b.setAttribute('data-cmd', 'dock:on');
    b.setAttribute('aria-label', '收起为小窗');
    b.title = '收起为小窗';
    b.innerHTML = '<svg viewBox="0 0 12 12" aria-hidden="true"><rect x="1.6" y="2.2" width="8.8" height="7.6" rx="1.2"/><path d="M7.4 2.2v7.6"/><path d="M3.4 6h2.1M4.6 4.9L5.8 6l-1.2 1.1"/></svg>';
    b.addEventListener('click', function () { post('dock:on'); });
    actions.insertBefore(b, actions.firstChild);
    return b;
  }

  function sync() {
    var b = getBtn();
    if (!b) return;
    var show = isScriptsPage();
    b.style.display = show ? '' : 'none';
    b.setAttribute('aria-hidden', show ? 'false' : 'true');
  }

  // 页面切换后立即同步 + 兜底轮询
  document.querySelectorAll('.rail-btn[data-page]').forEach(function (btn) {
    btn.addEventListener('click', function () { setTimeout(sync, 0); });
  });
  setInterval(sync, 300);
  sync();
})();

/* ================= 脚本选择弹窗 ================= */
let _askReq = null;

function showAsk(req) {
  _askReq = req || {};
  const mask = $('ask');
  const sel = $('ask-select');
  if (!mask || !sel) return;
  $('ask-title').textContent = _askReq.title || '请选择';
  const desc = $('ask-desc');
  if (desc) {
    desc.textContent = _askReq.desc || '';
    desc.style.display = _askReq.desc ? '' : 'none';
  }
  sel.innerHTML = '';
  (_askReq.options || []).forEach(function (o, i) {
    const opt = document.createElement('option');
    opt.value = String(i);
    opt.textContent = o.label || String(i + 1);
    sel.appendChild(opt);
  });
  sel.selectedIndex = Math.min(Math.max(0, _askReq.default || 0), Math.max(0, sel.options.length - 1));
  mask.hidden = false;
  setTimeout(function () { try { sel.focus(); } catch (e) {} }, 30);
}

function closeAsk() {
  const mask = $('ask');
  if (mask) mask.hidden = true;
  _askReq = null;
}

function initAsk() {
  const ok = $('ask-ok'), cancel = $('ask-cancel'), sel = $('ask-select');
  if (ok) ok.addEventListener('click', function () {
    if (!_askReq) return;
    const i = sel ? sel.selectedIndex : 0;
    const req = _askReq;
    closeAsk();
    post('askok:' + (i < 0 ? 0 : i));
  });
  if (cancel) cancel.addEventListener('click', function () {
    closeAsk();
    post('askcancel');
  });
  document.addEventListener('keydown', function (e) {
    const mask = $('ask');
    if (!mask || mask.hidden) return;
    if (e.key === 'Escape') { e.preventDefault(); if (cancel) cancel.click(); }
    if (e.key === 'Enter') { e.preventDefault(); if (ok) ok.click(); }
  });
}
initAsk();

/* ================= 执行方案：输入框与步进按钮双向绑定 ================= */
const PLAN_LIMITS = { loops: [1, 99], gap: [0, 600], retry: [0, 10] };

function syncPlanInputs() {
  ['loops', 'gap', 'retry'].forEach(function (key) {
    const box = document.getElementById('v-' + key);
    if (box) {
      if (key === 'loops' && PLAN.infinite) { box.value = '∞'; box.readOnly = true; }
      else { box.readOnly = false; box.value = String(PLAN[key]); }
    }
    const mini = document.getElementById('dock-' + key);
    if (mini) {
      if (key === 'loops' && PLAN.infinite) { mini.value = '∞'; mini.readOnly = true; }
      else { mini.readOnly = false; mini.value = String(PLAN[key]); }
    }
  });
}

['loops', 'gap', 'retry'].forEach(function (key) {
  const box = document.getElementById('v-' + key);
  if (!box) return;
  const lim = PLAN_LIMITS[key];
  function commit() {
    if (key === 'loops' && PLAN.infinite) return;
    let v = parseInt(String(box.value).replace(/[^0-9]/g, ''), 10);
    if (isNaN(v)) v = PLAN[key];
    v = Math.min(lim[1], Math.max(lim[0], v));
    PLAN[key] = v;
    box.value = String(v);
    renderQueue();
  }
  box.addEventListener('input', function () {
    const raw = parseInt(String(box.value).replace(/[^0-9]/g, ''), 10);
    if (isNaN(raw)) return;
    PLAN[key] = Math.min(lim[1], Math.max(lim[0], raw));
    renderQueue();
  });
  box.addEventListener('blur', commit);
  box.addEventListener('keydown', function (ev) {
    if (ev.key === 'Enter') { ev.preventDefault(); commit(); box.blur(); }
  });
});
syncPlanInputs();

/* ================= 小窗参数输入框（与 PLAN 联动） ================= */
function PlanValue(key) { return String(PLAN[key]); }

(function initDockPlanInputs() {
  var map = { 'dock-loops': 'loops', 'dock-gap': 'gap', 'dock-retry': 'retry' };
  Object.keys(map).forEach(function (id) {
    var el2 = document.getElementById(id);
    if (!el2) return;
    var key = map[id], lim = PLAN_LIMITS[key];
    function commit() {
      if (key === 'loops' && PLAN.infinite) return;
      var v = parseInt(String(el2.value).replace(/[^0-9]/g, ''), 10);
      if (isNaN(v)) v = PLAN[key];
      PLAN[key] = Math.min(lim[1], Math.max(lim[0], v));
      el2.value = String(PLAN[key]);
      syncPlanInputs();
      renderDock();
      renderQueue();
    }
    el2.addEventListener('blur', commit);
    el2.addEventListener('keydown', function (ev) {
      if (ev.key === 'Enter') { ev.preventDefault(); commit(); el2.blur(); }
    });
  });
})();
