# -*- coding: utf-8 -*-
"""吸附小窗 JS 重写：匹配新结构 + 由后端状态驱动 + 拖拽 + 参数联动"""
import io

repo = r'E:\Project\GIT\MMautopilot'
p = repo + r'\src\ui\app.js'
s = io.open(p, encoding='utf-8').read()

# 删除旧的 dock JS 段
marker = '/* ================= 吸附小窗 ================= */'
idx = s.find(marker)
if idx > 0:
    s = s[:idx]

s += r'''/* ================= 吸附小窗 ================= */
const DOCK = { on: false, loops: 3, gap: 30, id: '' };

function isEngineRunning() {
  const st = (S.engine || {}).state;
  return st === 'running' || st === 'paused';
}

function setDockMode(on) {
  on = !!on;
  if (DOCK.on === on) return;
  DOCK.on = on;
  document.body.classList.toggle('is-dock', on);
  const d = $('dock');
  if (d) d.hidden = !on;
  if (on) renderDock();
}

function esc(t) {
  return String(t == null ? '' : t).replace(/[&<>"]/g, function (c) {
    return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c];
  });
}

function renderDockScripts() {
  const ul = $('dock-scripts');
  if (!ul) return;
  ul.innerHTML = '';
  (SCRIPTS || []).forEach(function (sc) {
    const li = document.createElement('li');
    const on = sc.id === DOCK.id;
    li.className = on ? 'is-on' : '';
    li.setAttribute('role', 'option');
    li.setAttribute('aria-selected', on ? 'true' : 'false');
    li.tabIndex = 0;
    li.innerHTML = '<b>' + esc(sc.name) + '</b><small>' + esc(sc.type) + ' · ' + sc.steps + ' 步 · ' + (sc.minutes || 0) + ' min</small>';
    li.addEventListener('click', function () { DOCK.id = sc.id; renderDockScripts(); renderDock(); });
    li.addEventListener('keydown', function (e) {
      if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); DOCK.id = sc.id; renderDockScripts(); renderDock(); }
    });
    ul.appendChild(li);
  });
}

function renderDock() {
  if (!DOCK.on) return;
  const e = S.engine || {};
  const tag = $('dock-state');
  const map = {
    idle: ['空闲', ''], running: ['挂机中', 'is-run'], paused: ['已暂停', 'is-pause'],
    done: ['已完成', 'is-run'], stopped: ['已停止', 'is-pause'], error: ['异常', 'is-err']
  };
  const m = map[e.state] || map.idle;
  if (tag) { tag.textContent = m[0]; tag.className = 'dock-tag ' + m[1]; }
  const task = $('dock-task');
  if (task) task.textContent = e.state === 'idle' || !e.state ? '选择一个脚本后开始挂机' : (e.task || '—');
  const bar = $('dock-bar');
  if (bar) bar.style.width = Math.max(0, Math.min(100, e.progress || 0)) + '%';
  const pct = $('dock-pct');
  if (pct) pct.textContent = (e.progress || 0) + '%';
  const rounds = $('dock-rounds');
  if (rounds) rounds.textContent = (e.rounds || 0) + ' 轮 · ' + (e.elapsed || 0) + 's';

  const running = isEngineRunning();
  const run = $('dock-run'), stop = $('dock-stop');
  if (run) run.disabled = !S.ready || !DOCK.id || running;
  if (stop) stop.disabled = !running;

  const lo = $('dock-loops'), ga = $('dock-gap');
  if (lo) lo.value = DOCK.loops;
  if (ga) ga.value = DOCK.gap;

  const log = $('dock-log');
  if (log) {
    const ev = (S.events || []).slice(0, 6);
    log.innerHTML = ev.map(function (x) { return '<div>' + esc(x) + '</div>'; }).join('');
  }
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
    if (!DOCK.id) return;
    post('start:' + DOCK.id + '|' + DOCK.loops + '|' + DOCK.gap);
  });
  const stop = $('dock-stop');
  if (stop) stop.addEventListener('click', function () { post('stop'); });

  document.querySelectorAll('.dock-step button').forEach(function (b) {
    b.addEventListener('click', function () {
      if (b.dataset.dstep) {
        DOCK.loops = Math.max(1, Math.min(999, DOCK.loops + parseInt(b.dataset.dstep, 10)));
      } else if (b.dataset.gstep) {
        DOCK.gap = Math.max(0, Math.min(600, DOCK.gap + parseInt(b.dataset.gstep, 10)));
      }
      renderDock();
    });
  });

  // 首次进入时自动选中第一个脚本
  setInterval(function () {
    if (!DOCK.on || DOCK.id) return;
    if (SCRIPTS && SCRIPTS.length) { DOCK.id = SCRIPTS[0].id; renderDock(); }
  }, 900);
})();
'''

# onStatus 里：由后端 dock 状态驱动 UI + 刷新小窗
s = s.replace("  S.verifyState = d.verifyState || 'idle';",
              "  S.verifyState = d.verifyState || 'idle';\n  S.dock = !!d.dock;")
s = s.replace("  if (typeof renderDock === 'function') renderDock();",
              "  if (typeof setDockMode === 'function') setDockMode(S.dock);\n  if (typeof renderDock === 'function') renderDock();")
if 'setDockMode(S.dock)' not in s:
    s = s.replace("  renderList(); renderTarget(); renderAccount(); renderHead(); renderStatusbar(); renderApi(); renderEngine();",
                  "  renderList(); renderTarget(); renderAccount(); renderHead(); renderStatusbar(); renderApi(); renderEngine();\n  if (typeof setDockMode === 'function') setDockMode(S.dock);\n  if (typeof renderDock === 'function') renderDock();")

io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('js dock rewritten:', 'function initDock' in s, '| status-driven:', 'setDockMode(S.dock)' in s)
