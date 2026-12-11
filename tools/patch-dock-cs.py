# -*- coding: utf-8 -*-
"""吸附小窗 C# 逻辑：窗口贴到游戏左侧、跟随移动、展开/关闭、启动参数覆盖"""
import io

repo = r'E:\Project\GIT\MMautopilot'
p = repo + r'\src\App.cs'
s = io.open(p, encoding='utf-8').read()

# 1) 字段
if '_dockTimer' not in s:
    s = s.replace('        private AutopilotEngine _engine;',
'''        private AutopilotEngine _engine;
        private bool _docked;
        private System.Windows.Threading.DispatcherTimer _dockTimer;
        private System.Windows.Rect _dockPrevBounds;
        private System.Windows.WindowState _dockPrevState;''')

# 2) 吸附相关方法（挂在 Bridge 类里，需要访问 _win / _bound）
anchor = '        // ---------------- 挂机引擎 ----------------'
methods = '''        // ---------------- 吸附小窗 ----------------
        private const double DockWidth = 320;

        private void EnterDock()
        {
            if (_docked) return;
            if (_bound == null) { Log("请先绑定游戏窗口"); return; }

            try
            {
                _dockPrevBounds = new System.Windows.Rect(_win.Left, _win.Top, _win.Width, _win.Height);
                _dockPrevState = _win.WindowState;

                W32.RECT gr;
                if (!W32.GetWindowRect(_bound.Handle, out gr)) { Log("读取游戏窗口位置失败"); return; }

                double gh = (gr.Bottom - gr.Top) / _dpiScale;
                double gy = gr.Top / _dpiScale;
                double gx = gr.Left / _dpiScale;
                double gRight = gr.Right / _dpiScale;

                var wa = SystemParameters.WorkArea;
                double x = gx - DockWidth;
                if (x < wa.Left) x = gRight;                  // 左边放不下就贴右边
                x = Math.Max(wa.Left, Math.Min(x, wa.Right - DockWidth));

                _win.WindowState = System.Windows.WindowState.Normal;
                _win.Left = x;
                _win.Top = Math.Max(wa.Top, gy);
                _win.Width = DockWidth;
                _win.Height = Math.Max(420, Math.Min(gh, wa.Height));
                _win.Topmost = true;
                _docked = true;

                StartDockFollow();
                Log("已吸附到游戏窗口左侧");
                PushStatus();
            }
            catch (Exception ex) { Log("吸附失败：" + ex.Message); }
        }

        private void ExitDock()
        {
            if (!_docked) return;
            StopDockFollow();
            try
            {
                _win.Topmost = false;
                _win.WindowState = _dockPrevState;
                if (_dockPrevState == System.Windows.WindowState.Normal && _dockPrevBounds.Width > 600)
                {
                    _win.Left = _dockPrevBounds.Left;
                    _win.Top = _dockPrevBounds.Top;
                    _win.Width = _dockPrevBounds.Width;
                    _win.Height = _dockPrevBounds.Height;
                }
            }
            catch { }
            _docked = false;
            Log("已展开大窗口");
            PushStatus();
        }

        private void StartDockFollow()
        {
            if (_dockTimer != null) return;
            _dockTimer = new System.Windows.Threading.DispatcherTimer();
            _dockTimer.Interval = TimeSpan.FromMilliseconds(250);
            _dockTimer.Tick += delegate { FollowGameWindow(); };
            _dockTimer.Start();
        }

        private void StopDockFollow()
        {
            if (_dockTimer == null) return;
            try { _dockTimer.Stop(); } catch { }
            _dockTimer = null;
        }

        /// <summary>游戏窗口移动 / 尺寸变化时，把吸附窗跟过去。</summary>
        private void FollowGameWindow()
        {
            if (!_docked || _bound == null) return;
            try
            {
                W32.RECT gr;
                if (!W32.GetWindowRect(_bound.Handle, out gr)) return;

                double gh = (gr.Bottom - gr.Top) / _dpiScale;
                double gy = gr.Top / _dpiScale;
                double gx = gr.Left / _dpiScale;
                double gRight = gr.Right / _dpiScale;

                var wa = SystemParameters.WorkArea;
                double x = gx - DockWidth;
                if (x < wa.Left) x = gRight;
                x = Math.Max(wa.Left, Math.Min(x, wa.Right - DockWidth));

                double top = Math.Max(wa.Top, gy);
                double h = Math.Max(420, Math.Min(gh, wa.Height));

                double eps = 1.5;
                if (Math.Abs(_win.Left - x) > eps || Math.Abs(_win.Top - top) > eps ||
                    Math.Abs(_win.Width - DockWidth) > eps || Math.Abs(_win.Height - h) > eps)
                {
                    _win.Left = x; _win.Top = top; _win.Width = DockWidth; _win.Height = h;
                }
            }
            catch { }
        }

        private double _dpiScale
        {
            get
            {
                try
                {
                    var src = System.Windows.PresentationSource.FromVisual(_win);
                    if (src != null && src.CompositionTarget != null) return src.CompositionTarget.TransformToDevice.M11;
                }
                catch { }
                return 1.0;
            }
        }

        // ---------------- 挂机引擎 ----------------'''
assert anchor in s
s = s.replace(anchor, methods, 1)

# 3) 指令：dock / quit
if 'case "dock"' not in s:
    s = s.replace('                    case "pkt":',
'''                    case "dock": if (arg == "on") EnterDock(); else ExitDock(); break;
                    case "quit": try { _win.Close(); } catch { } break;
                    case "pkt":''')

# 4) 状态 JSON 里加 dock
if '"dock\\":' not in s:
    s = s.replace('            sb.Append(",\\"pkt\\":{',
                  '            sb.Append(",\\"dock\\":").Append(_docked ? "true" : "false");\n            sb.Append(",\\"pkt\\":{')

# 5) StartEngine 支持 id|loops|gap 覆盖
old_start = '            if (_runner.Start(script, _bound.Handle, _bound.Width, _bound.Height))'
new_start = '''            if (_runner.Start(script, _bound.Handle, _bound.Width, _bound.Height))'''
if 'overrides' not in s and old_start in s:
    s = s.replace('''            Dictionary<string, object> script = null;''',
'''            // 支持 "id|loops|gapSec" 覆盖循环参数
            int ovLoops = 0, ovGap = -1;
            if (!string.IsNullOrEmpty(id) && id.IndexOf('|') >= 0)
            {
                string[] parts0 = id.Split('|');
                id = parts0[0];
                if (parts0.Length > 1) int.TryParse(parts0[1], out ovLoops);
                if (parts0.Length > 2) int.TryParse(parts0[2], out ovGap);
            }

            Dictionary<string, object> script = null;''')
    # 应用覆盖
    s = s.replace('''            if (script == null) { Log("脚本内容为空"); return; }''',
'''            if (script == null) { Log("脚本内容为空"); return; }

            // 应用界面上的循环参数覆盖
            try
            {
                if (ovLoops > 0 || ovGap >= 0)
                {
                    object lc;
                    Dictionary<string, object> loopCfg;
                    if (script.TryGetValue("loop", out lc) && lc is Dictionary<string, object>)
                        loopCfg = (Dictionary<string, object>)lc;
                    else { loopCfg = new Dictionary<string, object>(); script["loop"] = loopCfg; }
                    if (ovLoops > 0) loopCfg["times"] = ovLoops;
                    if (ovGap >= 0) loopCfg["intervalSec"] = ovGap;
                }
            }
            catch { }''')

io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('dock logic added:', 'EnterDock' in s, '| overrides:', 'ovLoops' in s, '| dock json:', '"dock\\":' in s)
