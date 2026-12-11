# -*- coding: utf-8 -*-
"""吸附小窗 UI：脚本库页加「吸附」按钮 + 小窗面板（HTML/CSS/JS）"""
import io

repo = r'E:\Project\GIT\MMautopilot'

# ---------------- HTML ----------------
hp = repo + r'\src\ui\index.html'
h = io.open(hp, encoding='utf-8').read()

# 1) 脚本库页头部加「吸附」按钮（红框位置）
old_head = '''          <div class="head-pills"><span class="count" id="script-count-head">scripts 文件夹</span></div>'''
new_head = '''          <div class="head-pills">
            <span class="count" id="script-count-head">scripts 文件夹</span>
            <button class="btn btn-soft btn-dock" id="btn-dock" title="吸附到游戏窗口左侧">
              <svg viewBox="0 0 16 16" class="btn-ico"><rect x="1.5" y="2.5" width="5" height="11" rx="1"/><rect x="8.5" y="2.5" width="6" height="11" rx="1"/></svg>
              吸附
            </button>
          </div>'''
assert old_head in h
h = h.replace(old_head, new_head, 1)

# 2) body 里加吸附小窗面板（默认隐藏）
dock = '''
<div class="dock" id="dock" hidden>
  <div class="dock-head">
    <button class="dock-btn dock-expand" id="dock-expand" title="展开大窗口">
      <svg viewBox="0 0 16 16"><path d="M2 6V2h4M14 10v4h-4M2 2l5 5M14 14l-5-5"/></svg>
    </button>
    <span class="dock-title">挂机控制</span>
    <button class="dock-btn dock-close" id="dock-close" title="关闭程序">
      <svg viewBox="0 0 16 16"><path d="M4 4l8 8M12 4l-8 8"/></svg>
    </button>
  </div>

  <div class="dock-body">
    <div class="dock-status">
      <span class="tag" id="dock-state">空闲</span>
      <span class="dock-task" id="dock-task">未启动</span>
    </div>
    <div class="dock-progress"><div class="dock-bar" id="dock-bar"></div></div>
    <div class="dock-meta"><span id="dock-pct">0%</span><span id="dock-rounds">0 轮</span></div>

    <label class="dock-label">选择脚本</label>
    <ul class="dock-scripts" id="dock-scripts"></ul>

    <div class="dock-row">
      <span>循环次数</span>
      <div class="dock-stepper">
        <button data-dstep="-1">−</button><span id="dock-loops">3</span><button data-dstep="1">+</button>
      </div>
    </div>
    <div class="dock-row">
      <span>每轮间隔</span>
      <div class="dock-stepper">
        <button data-gstep="-1">−</button><span id="dock-gap">30</span><button data-gstep="1">+</button>
      </div>
    </div>

    <div class="dock-actions">
      <button class="btn btn-primary" id="dock-run" disabled>开始挂机</button>
      <button class="btn btn-soft" id="dock-stop" disabled>停止</button>
    </div>

    <div class="dock-log" id="dock-log"></div>
  </div>
</div>
'''
if 'id="dock"' not in h:
    h = h.replace('<div class="app">', dock + '<div class="app">', 1)

io.open(hp, 'w', encoding='utf-8', newline='\n').write(h)
print('html: dock panel + button', 'id="dock"' in h and 'btn-dock' in h)

# ---------------- CSS ----------------
cp = repo + r'\src\ui\style.css'
c = io.open(cp, encoding='utf-8').read()
if '.dock' not in c.split('/* 运行状态卡 */')[0]:
    c += '''
/* ================= 吸附小窗 ================= */
body.is-dock { background: #F4F1FE; }
body.is-dock .app { display: none; }

.dock {
  position: fixed; inset: 0; display: flex; flex-direction: column;
  background: #fff; border: 1px solid var(--violet-100); overflow: hidden;
}
.dock[hidden] { display: none; }

.dock-head {
  display: flex; align-items: center; gap: 6px;
  height: 34px; padding: 0 8px;
  background: var(--violet-50); border-bottom: 1px solid var(--violet-100);
  cursor: move; user-select: none;
}
.dock-title { flex: 1; font-size: 12px; font-weight: 600; color: var(--violet-deep); }
.dock-btn {
  width: 22px; height: 22px; display: grid; place-items: center;
  border: 0; border-radius: 5px; background: transparent; cursor: pointer; color: var(--ink-2);
}
.dock-btn:hover { background: #fff; color: var(--violet); }
.dock-btn svg { width: 13px; height: 13px; fill: none; stroke: currentColor; stroke-width: 1.6; stroke-linecap: round; }
.dock-close:hover { color: var(--red); }

.dock-body { flex: 1; display: flex; flex-direction: column; gap: 8px; padding: 10px; overflow: hidden; }

.dock-status { display: flex; align-items: center; gap: 6px; font-size: 11px; }
.dock-task { color: var(--ink-2); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }

.dock-progress { height: 5px; border-radius: 3px; background: var(--violet-50); overflow: hidden; }
.dock-bar { height: 100%; width: 0; background: var(--violet); transition: width .3s ease; }
.dock-meta { display: flex; justify-content: space-between; font-size: 10px; color: var(--ink-3); }

.dock-label { font-size: 10px; color: var(--ink-3); margin-top: 2px; }

.dock-scripts { list-style: none; margin: 0; padding: 0; overflow-y: auto; flex: 1; min-height: 60px; }
.dock-scripts li {
  padding: 6px 8px; margin-bottom: 4px; border-radius: 7px;
  font-size: 11px; color: var(--ink); cursor: pointer;
  border: 1px solid var(--violet-50); background: #fff;
}
.dock-scripts li:hover { border-color: var(--violet-200); }
.dock-scripts li.is-on { border-color: var(--violet); background: var(--violet-50); font-weight: 600; }
.dock-scripts li small { display: block; color: var(--ink-3); font-weight: 400; font-size: 10px; }

.dock-row { display: flex; align-items: center; justify-content: space-between; font-size: 11px; color: var(--ink-2); }
.dock-stepper { display: flex; align-items: center; gap: 6px; }
.dock-stepper button {
  width: 20px; height: 20px; border-radius: 5px; border: 1px solid var(--violet-100);
  background: #fff; color: var(--violet); cursor: pointer; font-size: 12px; line-height: 1;
}
.dock-stepper span { min-width: 22px; text-align: center; font-weight: 600; color: var(--ink); }

.dock-actions { display: grid; grid-template-columns: 1fr auto; gap: 6px; }
.dock-actions .btn { padding: 7px 10px; font-size: 12px; }

.dock-log {
  height: 54px; overflow-y: auto; font-size: 10px; line-height: 1.5;
  color: var(--ink-3); border-top: 1px dashed var(--violet-100); padding-top: 5px;
}

.btn-dock { display: inline-flex; align-items: center; gap: 5px; }
'''
    io.open(cp, 'w', encoding='utf-8', newline='\n').write(c)
    print('css: dock styles added')
