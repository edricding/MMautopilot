# -*- coding: utf-8 -*-
"""吸附小窗 JS：进入/退出吸附、脚本列表、参数、启动/停止、状态同步"""
import io

repo = r'E:\Project\GIT\MMautopilot'
p = repo + r'\src\ui\app.js'
s = io.open(p, encoding='utf-8').read()

if 'function enterDock' in s:
    print('already patched')
else:
    js = r'''
/* ================= 吸附小窗 ================= */
const DOCK = { on: false, loops: 3, gap: 30, id: '' };

function setDockMode(on) {
  DOCK.on = !!on;
  document.body.classList.toggle('is-dock', DOCK.on);
  const d = $('dock');
  if (d) d.hidden = !DOCK.on;
  if (DOCK.on) renderDock();
}

function dockPick(id) {
  DOCK.id = id;
  renderDockScripts();
}

function renderDockScripts() {
  const ul = $('dock-scripts');
  if (!ul) return;
  ul.innerHTML = '';
  (SCRIPTS || []).forEach(function (s) {
    const li = document.createElement('li');
    li.className = s.id === DOCK.id ? 'is-on' : '';
    li.innerHTML = '<b>' + esc(s.name) + '</b><small>' + esc(s.type) + ' · ' + s.steps + ' 步 · ' + (s.minutes || 0) + ' min</small>';
    li.addEventListener('click', function () { dockPick(s.id); });
    ul.appendChild(li);
  });
  const run = $('dock-run');
  if (run) run.disabled = !S.ready || !DOCK.id || isEngineRunning();
}

function isEngineRunning() {
  const st = (S.engine || {}).state;
  return st === 'running' || st === 'paused';
}

function renderDock() {
  if (!DOCK.on) return;
  const e = S.engine || {};
  const map = { idle: ['空闲', ''], running: ['挂机中', 'tag-violet'], paused: ['已暂停', 'tag-amber'],
                done: ['已完成', 'tag-green'], stopped: ['已停止', 'tag-amber'], error: ['异常', 'tag-red'] };
  const m = map[e.state] || map.idle;
  const st = $('dock-state');
  if (st) { st.textContent = m[0]; st.className = 'tag ' + m[1]; }
  const tk = $('dock-task');
  if (tk) tk.textContent = e.state === 'idle' ? '未启动' : (e.task || '—');
  const bar = $('dock-bar');
  if (bar) bar.style.width = (e.progress || 0) + '%';
  const pct = $('dock-pct');
  if (pct) pct.textContent = (e.progress || 0) + '%';
  const rounds = $('dock-rounds');
  if (rounds) rounds.textContent = (e.rounds || 0) + ' 轮 · ' + (e.elapsed || 0) + 's';

  const run = $('dock-run'), stop = $('dock-stop');
  const running = isEngineRunning();
  if (run) run.disabled = !S.ready || !DOCK.id || running;
  if (stop) stop.disabled = !running;

  const log = $('dock-log');
  if (log && S.events) {
    log.innerHTML = S.events.slice(0, 4).map(function (x) { return '<div>' + esc(x) + '</div>'; }).join('');
  }
  renderDockScripts();
}

function dockStart() {
  if (!DOCK.id) { alert('请先选择脚本'); return; }
  post('start:' + DOCK.id + '|' + DOCK.loops + '|' + DOCK.gap);
}

(function initDock() {
  const btnDock = $('btn-dock');
  if (btnDock) btnDock.addEventListener('click', function () {
    post('dock:on');
    setDockMode(true);
  });
  const expand = $('dock-expand');
  if (expand) expand.addEventListener('click', function () {
    post('dock:off');
    setDockMode(false);
  });
  const close = $('dock-close');
  if (close) close.addEventListener('click', function () { post('quit'); });

  const run = $('dock-run');
  if (run) run.addEventListener('click', dockStart);
  const stop = $('dock-stop');
  if (stop) stop.addEventListener('click', function () { post('stop'); });

  document.querySelectorAll('.dock-stepper button').forEach(function (b) {
    b.addEventListener('click', function () {
      if (b.dataset.dstep) {
        DOCK.loops = Math.max(1, Math.min(999, DOCK.loops + parseInt(b.dataset.dstep, 10)));
        $('dock-loops').textContent = DOCK.loops;
      } else if (b.dataset.gstep) {
        DOCK.gap = Math.max(0, Math.min(600, DOCK.gap + parseInt(b.dataset.gstep, 10)));
        $('dock-gap').textContent = DOCK.gap;
      }
    });
  });

  // 自动选中第一个脚本
  const tick = setInterval(function () {
    if (!SCRIPTS || !SCRIPTS.length) return;
    if (!DOCK.id) DOCK.id = SCRIPTS[0].id;
    clearInterval(tick);
    renderDockScripts();
  }, 800);
})();
'''
    s = s + js
    # onStatus 里同步刷新小窗
    s = s.replace("  renderList(); renderTarget(); renderAccount(); renderHead(); renderStatusbar(); renderApi(); renderEngine();",
                  "  renderList(); renderTarget(); renderAccount(); renderHead(); renderStatusbar(); renderApi(); renderEngine();\n  if (typeof renderDock === 'function') renderDock();")
    io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
    print('js: dock added; onStatus hook:', 'renderDock();' in s)
