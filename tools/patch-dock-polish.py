# -*- coding: utf-8 -*-
"""吸附小窗视觉打磨：品牌单行、同款点阵底纹、状态块层次、脚本项右侧时长、按钮态"""
import io

repo = r'E:\Project\GIT\MMautopilot'

# ---------------- HTML 微调 ----------------
hp = repo + r'\src\ui\index.html'
h = io.open(hp, encoding='utf-8').read()

h = h.replace('''    <span class="dock-dot" aria-hidden="true"></span>
    <span class="dock-brand">玛奇M <b>Autopilot</b></span>''',
'''    <img class="dock-logo" src="logo.png" alt="">
    <span class="dock-brand">玛奇M<b>Autopilot</b></span>''')

# 脚本项右侧显示时长（由 JS 输出），列表加 aria
h = h.replace('<ul class="dock-scripts" id="dock-scripts" role="listbox" aria-label="选择脚本"></ul>',
              '<ul class="dock-scripts" id="dock-scripts" role="listbox" aria-label="选择脚本"></ul>')

# 状态块加就绪提示
h = h.replace('''      <div class="dock-pct"><span id="dock-pct">0%</span></div>''',
'''      <div class="dock-foot">
        <span class="dock-pct" id="dock-pct">0%</span>
        <span class="dock-ready" id="dock-ready">未就绪</span>
      </div>''')
io.open(hp, 'w', encoding='utf-8', newline='\n').write(h)
print('html tuned')

# ---------------- CSS 覆盖（追加在最后，覆盖前面同名规则） ----------------
cp = repo + r'\src\ui\style.css'
c = io.open(cp, encoding='utf-8').read()
if '/* ---- 小窗打磨 ---- */' not in c:
    c += '''/* ---- 小窗打磨 ---- */
body.is-dock {
  background:
    radial-gradient(420px 260px at 50% -10%, rgba(109,59,245,.10), transparent 62%),
    radial-gradient(rgba(109,59,245,.05) 1px, transparent 1px) 0 0/20px 20px,
    var(--bg);
}
.dock { border-left: 0; box-shadow: inset 2px 0 0 var(--violet); }

/* 顶栏：logo + 单行品牌 */
.dock-logo { width: 18px; height: 18px; flex: none; border-radius: 5px; }
.dock-brand { display: flex; align-items: baseline; gap: 4px; font-size: 12px; font-weight: 600; color: var(--ink); flex: 1; min-width: 0; }
.dock-brand b { font-weight: 500; color: var(--ink-3); font-size: 10px; letter-spacing: .06em; text-transform: uppercase; }

/* 状态块：更紧凑，底部百分比 + 就绪徽标同行 */
.dock-state-block { padding: 12px 12px 10px; box-shadow: 0 10px 24px -18px rgba(85,39,214,.55); }
.dock-task { margin: 7px 0 9px; }
.dock-foot { display: flex; align-items: center; justify-content: space-between; margin-top: 7px; }
.dock-pct { margin: 0; font-size: 10px; }
.dock-ready {
  font-size: 10px; font-weight: 600; color: var(--ink-3);
  padding: 2px 7px; border-radius: var(--r-pill); background: var(--line-soft);
}
.dock-ready.is-on { color: var(--green); background: var(--green-soft); }

/* 脚本项：名称 + 右侧时长，meta 行第二行 */
.dock-scripts li { padding: 9px 10px 9px 14px; }
.dock-scripts li.on-hover:hover { background: var(--line-soft); }
.dock-scripts .row1 { display: flex; align-items: baseline; justify-content: space-between; gap: 8px; }
.dock-scripts .row1 b { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.dock-scripts .dur { flex: none; font-size: 10px; color: var(--ink-3); font-variant-numeric: tabular-nums; }
.dock-scripts li.is-on .dur { color: var(--violet-deep); }

/* 参数块：与状态块同宽内边距 */
.dock-config { padding: 12px; }
.dock-step { border-color: var(--line); }
.dock-step input { color: var(--ink); }

/* 主按钮占满，停止按钮收窄；运行时主按钮换成「停止」位置感更强 */
.dock-actions { grid-template-columns: 1fr 84px; }

/* 日志：淡底，不抢视线 */
.dock-log-block { padding: 10px 12px; background: var(--card); }
.dock-log div { padding: 1px 0; }
'''
    io.open(cp, 'w', encoding='utf-8', newline='\n').write(c)
    print('css polished')

# ---------------- JS：脚本项结构 + 就绪徽标 ----------------
jp = repo + r'\src\ui\app.js'
j = io.open(jp, encoding='utf-8').read()

j = j.replace('''    li.innerHTML = '<b>' + esc(sc.name) + '</b><small>' + esc(sc.type) + ' · ' + sc.steps + ' 步 · ' + (sc.minutes || 0) + ' min</small>';''',
'''    li.innerHTML =
      '<div class="row1"><b>' + esc(sc.name) + '</b><span class="dur">' + (sc.minutes || 0) + ' min</span></div>' +
      '<small>' + esc(sc.type) + ' · ' + sc.steps + ' 步</small>';''')

j = j.replace('''  const rounds = $('dock-rounds');
  if (rounds) rounds.textContent = (e.rounds || 0) + ' 轮 · ' + (e.elapsed || 0) + 's';''',
'''  const rounds = $('dock-rounds');
  if (rounds) rounds.textContent = (e.rounds || 0) + ' 轮 · ' + (e.elapsed || 0) + 's';
  const ready = $('dock-ready');
  if (ready) {
    ready.textContent = S.ready ? '已就绪' : '未就绪';
    ready.className = 'dock-ready' + (S.ready ? ' is-on' : '');
  }''')
io.open(jp, 'w', encoding='utf-8', newline='\n').write(j)
print('js tuned')
