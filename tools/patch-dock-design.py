# -*- coding: utf-8 -*-
"""吸附小窗界面重做：与大窗口同一套设计系统（白底/紫色主色/直角窗口），
   遵守 taste-skill 的规范：统一间距刻度、一套按钮、hover/press 动效、44px 可点区域、
   可见焦点环、reduced-motion 静止、单一层级（不嵌套卡片）。"""
import io

repo = r'E:\Project\GIT\MMautopilot'

# ---------------- HTML（替换之前的 dock 面板） ----------------
hp = repo + r'\src\ui\index.html'
h = io.open(hp, encoding='utf-8').read()

start = h.find('<div class="dock" id="dock"')
end = h.find('<div class="app">')
assert start > 0 and end > start

new_dock = '''<div class="dock" id="dock" hidden>
  <header class="dock-bar" id="dock-bar">
    <span class="dock-dot" aria-hidden="true"></span>
    <span class="dock-brand">玛奇M <b>Autopilot</b></span>

    <button class="dock-icon" id="dock-expand" type="button" aria-label="展开大窗口" title="展开大窗口">
      <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M6.5 3.5H3.5v3M9.5 12.5h3v-3M3.5 3.5l4 4M12.5 12.5l-4-4"/></svg>
    </button>
    <button class="dock-icon dock-icon-close" id="dock-close" type="button" aria-label="关闭程序" title="关闭程序">
      <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4.2 4.2l7.6 7.6M11.8 4.2l-7.6 7.6"/></svg>
    </button>
  </header>

  <div class="dock-main">
    <section class="dock-block dock-state-block">
      <div class="dock-state-row">
        <span class="dock-tag" id="dock-state">空闲</span>
        <span class="dock-elapsed" id="dock-rounds">0 轮</span>
      </div>
      <p class="dock-task" id="dock-task">选择一个脚本后开始挂机</p>
      <div class="dock-track" role="progressbar" aria-label="当前进度" aria-valuemin="0" aria-valuemax="100">
        <span class="dock-fill" id="dock-bar"></span>
      </div>
      <div class="dock-pct"><span id="dock-pct">0%</span></div>
    </section>

    <section class="dock-block dock-pick">
      <h2 class="dock-h2">脚本</h2>
      <ul class="dock-scripts" id="dock-scripts" role="listbox" aria-label="选择脚本"></ul>
    </section>

    <section class="dock-block dock-config">
      <div class="dock-field">
        <label for="dock-loops">循环次数</label>
        <div class="dock-step">
          <button type="button" data-dstep="-1" aria-label="减少循环次数">−</button>
          <input id="dock-loops" type="text" inputmode="numeric" value="3" readonly>
          <button type="button" data-dstep="1" aria-label="增加循环次数">+</button>
        </div>
      </div>
      <div class="dock-field">
        <label for="dock-gap">每轮间隔</label>
        <div class="dock-step">
          <button type="button" data-gstep="-1" aria-label="减少间隔">−</button>
          <input id="dock-gap" type="text" inputmode="numeric" value="30" readonly>
          <button type="button" data-gstep="1" aria-label="增加间隔">+</button>
        </div>
      </div>
    </section>

    <div class="dock-actions">
      <button class="dock-btn-primary" id="dock-run" type="button" disabled>开始挂机</button>
      <button class="dock-btn-ghost" id="dock-stop" type="button" disabled>停止</button>
    </div>

    <section class="dock-block dock-log-block">
      <h2 class="dock-h2">运行日志</h2>
      <div class="dock-log" id="dock-log"></div>
    </section>
  </div>
</div>
'''
h = h[:start] + new_dock + h[end:]
io.open(hp, 'w', encoding='utf-8', newline='\n').write(h)
print('html rewritten')

# ---------------- CSS（整体替换旧的 .dock 段） ----------------
cp = repo + r'\src\ui\style.css'
c = io.open(cp, encoding='utf-8').read()
marker = '/* ================= 吸附小窗 ================= */'
if marker in c:
    c = c[:c.find(marker)]

c += '''/* ================= 吸附小窗（与大窗口同一设计系统） ================= */
body.is-dock { background: var(--bg); }
body.is-dock .app { display: none; }

.dock {
  position: fixed; inset: 0;
  display: flex; flex-direction: column;
  background: var(--card);
  color: var(--ink);
  border-left: 2px solid var(--violet);
}
.dock[hidden] { display: none; }

/* 顶栏：可拖拽，右侧两个图标按钮 */
.dock-bar {
  display: flex; align-items: center; gap: 8px;
  height: 44px; padding: 0 6px 0 12px;
  border-bottom: 1px solid var(--line);
  background: var(--card);
  cursor: move; user-select: none; flex: none;
}
.dock-dot { width: 7px; height: 7px; border-radius: 50%; background: var(--violet); flex: none;
  box-shadow: 0 0 0 3px var(--violet-soft); }
.dock-brand { flex: 1; font-size: 12px; letter-spacing: .02em; color: var(--ink-2); }
.dock-brand b { color: var(--ink); font-weight: 700; }

.dock-icon {
  width: 34px; height: 34px; flex: none;
  display: grid; place-items: center;
  border: 1px solid transparent; border-radius: var(--r-ctl);
  background: transparent; color: var(--ink-2); cursor: pointer;
  transition: background .16s ease, color .16s ease, border-color .16s ease, transform .1s ease;
}
.dock-icon svg { width: 15px; height: 15px; fill: none; stroke: currentColor;
  stroke-width: 1.7; stroke-linecap: round; stroke-linejoin: round; }
.dock-icon:hover { background: var(--violet-soft); color: var(--violet); border-color: var(--violet-line); }
.dock-icon:active { transform: scale(.94); }
.dock-icon:focus-visible { outline: 2px solid var(--violet); outline-offset: 1px; }
.dock-icon-close:hover { background: var(--red-soft); color: var(--red); border-color: #F3C9CE; }

/* 主体：一条垂直流，块之间 10px，块内 12px */
.dock-main {
  flex: 1; min-height: 0;
  display: flex; flex-direction: column; gap: 10px;
  padding: 12px 12px 14px;
  overflow: hidden;
}

.dock-block { border: 1px solid var(--line); border-radius: var(--r-card); padding: 12px; background: var(--card); }
.dock-h2 { margin: 0 0 8px; font-size: 11px; font-weight: 600; letter-spacing: .04em; color: var(--ink-3); text-transform: uppercase; }

/* 状态块 */
.dock-state-block { border-color: var(--violet-line); background: linear-gradient(180deg, #FCFAFF 0%, #FFFFFF 100%); }
.dock-state-row { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
.dock-tag {
  display: inline-flex; align-items: center; gap: 5px;
  height: 22px; padding: 0 9px; border-radius: var(--r-pill);
  font-size: 11px; font-weight: 600;
  background: var(--violet-soft); color: var(--violet-deep);
}
.dock-tag::before { content: ''; width: 5px; height: 5px; border-radius: 50%; background: currentColor; }
.dock-tag.is-run { background: var(--green-soft); color: var(--green); }
.dock-tag.is-pause { background: var(--amber-soft); color: var(--amber); }
.dock-tag.is-err { background: var(--red-soft); color: var(--red); }
.dock-elapsed { font-size: 11px; color: var(--ink-3); font-variant-numeric: tabular-nums; }

.dock-task { margin: 8px 0 10px; font-size: 13px; font-weight: 600; line-height: 1.35; color: var(--ink);
  display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }

.dock-track { height: 5px; border-radius: 3px; background: var(--violet-soft); overflow: hidden; }
.dock-fill { display: block; height: 100%; width: 0; border-radius: 3px;
  background: var(--violet); transition: width .4s cubic-bezier(.22,1,.36,1); }
.dock-pct { margin-top: 6px; font-size: 10px; color: var(--ink-3); font-variant-numeric: tabular-nums; text-align: right; }

/* 脚本列表：单层列表，当前项用左侧竖条 + 淡紫底，不套卡片 */
.dock-pick { flex: 1; min-height: 0; display: flex; flex-direction: column; }
.dock-scripts { list-style: none; margin: 0; padding: 0; overflow-y: auto; flex: 1; min-height: 40px; }
.dock-scripts li { position: relative; padding: 8px 10px 8px 14px; border-radius: var(--r-ctl);
  cursor: pointer; transition: background .16s ease, color .16s ease; }
.dock-scripts li + li { margin-top: 2px; }
.dock-scripts li::before { content: ''; position: absolute; left: 4px; top: 50%; translate: 0 -50%;
  width: 2px; height: 0; border-radius: 2px; background: var(--violet); transition: height .18s ease; }
.dock-scripts li:hover { background: var(--line-soft); }
.dock-scripts li.is-on { background: var(--violet-soft); }
.dock-scripts li.is-on::before { height: 18px; }
.dock-scripts li:focus-visible { outline: 2px solid var(--violet); outline-offset: -2px; }
.dock-scripts b { display: block; font-size: 12px; font-weight: 600; color: var(--ink); line-height: 1.3; }
.dock-scripts small { display: block; margin-top: 2px; font-size: 10px; color: var(--ink-3); }

/* 参数：两行标签 + 步进器 */
.dock-config { display: grid; gap: 10px; }
.dock-field { display: flex; align-items: center; justify-content: space-between; gap: 10px; }
.dock-field label { font-size: 11px; color: var(--ink-2); }
.dock-step { display: flex; align-items: center; gap: 2px; border: 1px solid var(--line); border-radius: var(--r-ctl); overflow: hidden; }
.dock-step button {
  width: 32px; height: 32px; border: 0; background: var(--card); color: var(--violet);
  font-size: 15px; line-height: 1; cursor: pointer;
  transition: background .16s ease, transform .1s ease;
}
.dock-step button:hover { background: var(--violet-soft); }
.dock-step button:active { transform: scale(.92); }
.dock-step button:focus-visible { outline: 2px solid var(--violet); outline-offset: -2px; }
.dock-step input {
  width: 40px; height: 32px; border: 0; border-inline: 1px solid var(--line);
  text-align: center; font-size: 12px; font-weight: 700; color: var(--ink);
  background: var(--card); font-variant-numeric: tabular-nums;
}

/* 主操作：一个主按钮 + 一个次按钮，文字是动词短语 */
.dock-actions { display: grid; grid-template-columns: 1fr auto; gap: 8px; }
.dock-btn-primary, .dock-btn-ghost {
  height: 44px; border-radius: var(--r-ctl); font-size: 13px; font-weight: 600;
  cursor: pointer; transition: background .16s ease, color .16s ease, box-shadow .16s ease, transform .1s ease;
}
.dock-btn-primary { border: 0; background: var(--violet); color: #fff; box-shadow: 0 8px 18px -10px rgba(109,59,245,.7); }
.dock-btn-primary:hover:not(:disabled) { background: var(--violet-deep); }
.dock-btn-primary:active:not(:disabled) { transform: translateY(1px); }
.dock-btn-ghost { padding: 0 16px; border: 1px solid var(--line); background: var(--card); color: var(--ink-2); }
.dock-btn-ghost:hover:not(:disabled) { border-color: var(--violet-line); color: var(--violet); background: var(--violet-soft); }
.dock-btn-primary:disabled, .dock-btn-ghost:disabled { opacity: .45; cursor: not-allowed; box-shadow: none; }
.dock-btn-primary:focus-visible, .dock-btn-ghost:focus-visible { outline: 2px solid var(--violet); outline-offset: 2px; }

/* 日志 */
.dock-log-block { flex: none; }
.dock-log { height: 56px; overflow-y: auto; font-size: 10px; line-height: 1.6; color: var(--ink-3); }
.dock-log div { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.dock-log div:first-child { color: var(--ink-2); }

@media (prefers-reduced-motion: reduce) {
  .dock *, .dock *::before { transition: none !important; animation: none !important; }
}

.btn-dock { display: inline-flex; align-items: center; gap: 6px; }
.btn-dock svg { width: 14px; height: 14px; fill: none; stroke: currentColor; stroke-width: 1.6; }
'''
io.open(cp, 'w', encoding='utf-8', newline='\n').write(c)
print('css rewritten:', c.count('.dock') > 20)
