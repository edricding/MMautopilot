using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

namespace HermesLite
{
    /// <summary>
    /// .mmap 脚本执行器：解释执行 steps 数组。
    /// 支持 tap / swipe / wait / detect / log / loop / branch。
    /// 在后台线程运行，可暂停/继续/停止。
    /// </summary>
    /// <summary>脚本运行中向用户发起的单选请求（弹窗），脚本阻塞等待结果。</summary>
    public class AskRequest
    {
        public string Id = "";
        public string Title = "";
        public string Desc = "";
        public System.Collections.Generic.List<string> Labels = new System.Collections.Generic.List<string>();
        public System.Collections.Generic.List<string> Values = new System.Collections.Generic.List<string>();
        public int Default = 0;
        public int Result = -1;          // -1 未选择 / -2 取消
        internal readonly ManualResetEvent Gate = new ManualResetEvent(false);
    }

    public class ScriptRunner
    {
        public enum State { Idle, Running, Paused, Stopped, Done, Error }

        public event Action<string> Logged;
        public event Action<AskRequest> Asked;

        private AskRequest _ask;
        private readonly Dictionary<string, string> _vars = new Dictionary<string, string>();
        private double _scaleX = 1.0;      // 脚本录制窗口尺寸 / 当前窗口尺寸
        private double _scaleY = 1.0;
        public event Action Changed;

        private State _state = State.Idle;
        private string _scriptName = "";
        private string _taskName = "";
        private string _message = "";
        private int _rounds;
        private int _progress;
        private DateTime _startedAt;
        private DateTime? _finishedAt;
        private int _totalRounds;
        private Thread _thread;
        private readonly ManualResetEvent _pauseGate = new ManualResetEvent(true);
        private volatile bool _stop;
        private readonly Random _rnd = new Random(Environment.TickCount);
        private IntPtr _hwnd;
        private int _winW = 1600, _winH = 1200;

        public State Current { get { return _state; } }
        public string ScriptName { get { return _scriptName; } }
        public string TaskName { get { return _taskName; } }
        public string Message { get { return _message; } }
        public int Rounds { get { return _rounds; } }
        public int Progress { get { return _progress; } }
        public DateTime StartedAt { get { return _startedAt; } }

        /// <summary>本次脚本配置的总轮数（loop.times）。</summary>
        public int TotalRounds { get { return _totalRounds; } }

        /// <summary>已运行秒数；脚本结束后冻结在结束时刻，不再增长。</summary>
        public int ElapsedSeconds
        {
            get
            {
                DateTime end = _finishedAt.HasValue ? _finishedAt.Value : DateTime.Now;
                double sec = (end - _startedAt).TotalSeconds;
                return sec < 0 ? 0 : (int)sec;
            }
        }
        public bool IsAlive { get { return _thread != null && _thread.IsAlive; } }

        private void Emit(string msg)
        {
            _message = msg;
            var h = Logged;
            if (h != null) h(msg);
        }

        private void Raise()
        {
            var h = Changed;
            if (h != null) h();
        }

        /// <summary>UI 侧：用户确认了某项。</summary>
        public void AnswerAsk(int index)
        {
            var a = _ask;
            if (a == null) return;
            a.Result = index;
            a.Gate.Set();
        }

        /// <summary>UI 侧：用户取消（且停止整个脚本）。</summary>
        public void CancelAsk()
        {
            var a = _ask;
            if (a == null) return;
            a.Result = -2;
            _stop = true;
            a.Gate.Set();
        }

        /// <summary>读取脚本变量（ask 的结果等）。</summary>
        public string Var(string key)
        {
            string v;
            return _vars.TryGetValue(key, out v) ? v : "";
        }

        public void Pause()
        {
            if (_state != State.Running) return;
            _state = State.Paused;
            _pauseGate.Reset();
            Emit("已暂停");
            Raise();
        }

        public void Resume()
        {
            if (_state != State.Paused) return;
            _state = State.Running;
            _pauseGate.Set();
            Emit("继续执行");
            Raise();
        }

        public void Stop()
        {
            _stop = true;
            _pauseGate.Set();
            if (_state == State.Running || _state == State.Paused)
            {
                _state = State.Stopped;
                Emit("已停止");
                Raise();
            }
        }

        /// <summary>启动执行。script 为 .mmap 解析后的字典。</summary>
        public bool Start(Dictionary<string, object> script, IntPtr hwnd, int winW, int winH)
        {
            if (_state == State.Running || _state == State.Paused) return false;
            if (script == null) return false;

            _hwnd = hwnd;
            _winW = winW > 0 ? winW : 1600;
            _winH = winH > 0 ? winH : 1200;
            _scriptName = Str(script, "name", "未命名脚本");
            _taskName = Str(script, "id", _scriptName);
            _rounds = 0;
            _progress = 0;
            _stop = false;
            _pauseGate.Set();
            _startedAt = DateTime.Now;
            _finishedAt = null;
            _totalRounds = 0;
            _state = State.Running;
            Raise();

            _thread = new Thread(delegate () { RunBody(script); });
            _thread.IsBackground = true;
            _thread.Start();
            return true;
        }

        private void RunBody(Dictionary<string, object> script)
        {
            try
            {
                List<object> steps = GetList(script, "steps");
                Dictionary<string, object> loopCfg = GetDict(script, "loop");

                int times = 1;
                int intervalSec = 0;
                int postDelay = (int)Num(script, "postDelaySec", 0);

                // 录制时的窗口客户区尺寸：和当前窗口不一致时按比例换算坐标
                int recW = (int)Num(script, "recordClientW", 0);
                int recH = (int)Num(script, "recordClientH", 0);
                _scaleX = 1.0; _scaleY = 1.0;
                if (recW > 100 && recH > 100 && _winW > 100 && _winH > 100)
                {
                    _scaleX = (double)_winW / recW;
                    _scaleY = (double)_winH / recH;
                    if (Math.Abs(_scaleX - 1.0) > 0.02 || Math.Abs(_scaleY - 1.0) > 0.02)
                        Emit("窗口尺寸和录制时不同（录制 " + recW + "x" + recH + " → 现在 " + _winW + "x" + _winH
                             + "），坐标按比例换算 " + _scaleX.ToString("0.000") + "x" + _scaleY.ToString("0.000"));
                }
                int retry = 0;
                if (loopCfg != null)
                {
                    times = (int)Num(loopCfg, "times", 1);
                    intervalSec = (int)Num(loopCfg, "intervalSec", 0);
                    retry = (int)Num(loopCfg, "retry", 0);
                    if (times <= 0) times = 1;
                    if (retry < 0) retry = 0;
                    if (retry > 10) retry = 10;
                }

                _totalRounds = times;
                Emit("脚本开始：" + _scriptName);
                for (int round = 1; round <= times; round++)
                {
                    if (_stop) break;
                    _pauseGate.WaitOne();
                    if (_stop) break;

                    _rounds = round;
                    _progress = (int)((double)(round - 1) / times * 100);
                    Raise();
                    Emit("第 " + round + " 轮开始（共 " + times + " 轮）");

                    // 失败重试：本轮抛异常时重跑，最多 retry 次
                    int tries = 0;
                    while (true)
                    {
                        try
                        {
                            ExecSteps(steps, 0);
                            break;
                        }
                        catch (Exception ex)
                        {
                            if (_stop) break;
                            if (tries < retry)
                            {
                                tries++;
                                Emit("本轮出错，重试 " + tries + "/" + retry + "：" + ex.Message);
                                Sleep(800);
                                if (_stop) break;
                                continue;
                            }
                            throw;
                        }
                    }
                    if (_stop) break;

                    if (round < times && (postDelay > 0 || intervalSec > 0))
                    {
                        int total = Math.Max(0, postDelay) + Math.Max(0, intervalSec);
                        string note = postDelay > 0 && intervalSec > 0
                            ? ("（脚本间隔 " + postDelay + "s + 循环间隔 " + intervalSec + "s）")
                            : (postDelay > 0 ? ("（脚本间隔 " + postDelay + "s）") : ("（循环间隔 " + intervalSec + "s）"));
                        Emit("等待 " + total + " 秒后进入第 " + (round + 1) + " 轮" + note);
                        if (postDelay > 0) Sleep(postDelay * 1000);
                        if (_stop) break;
                        if (intervalSec > 0) Sleep(intervalSec * 1000);
                    }
                }

                if (_stop)
                {
                    _state = State.Stopped;
                    _finishedAt = DateTime.Now;
                    Emit("脚本已停止");
                }
                else
                {
                    _state = State.Done;
                    _finishedAt = DateTime.Now;
                    _progress = 100;
                    Emit("脚本执行完成");
                }
                Raise();
            }
            catch (Exception ex)
            {
                _state = State.Error;
                _finishedAt = DateTime.Now;
                Emit("脚本出错：" + ex.Message);
                Raise();
            }
        }

        private void ExecSteps(List<object> steps, int depth)
        {
            if (steps == null || depth > 6) return;
            for (int i = 0; i < steps.Count; i++)
            {
                if (_stop) return;
                _pauseGate.WaitOne();
                if (_stop) return;

                Dictionary<string, object> step = steps[i] as Dictionary<string, object>;
                if (step == null) continue;

                string op = Str(step, "op", "");
                switch (op)
                {
                    case "log":
                        Emit(Str(step, "message", ""));
                        break;

                    case "wait":
                        Sleep((int)Num(step, "ms", 500));
                        break;

                    case "tap":
                        Tap(SX((int)Num(step, "x", 0)), SY((int)Num(step, "y", 0)), Str(step, "desc", ""));
                        break;

                    case "swipe":
                        Swipe(SX((int)Num(step, "x1", 0)), SY((int)Num(step, "y1", 0)),
                              SX((int)Num(step, "x2", 0)), SY((int)Num(step, "y2", 0)),
                              (int)Num(step, "ms", 300));
                        break;

                    case "loop":
                        {
                            int times = (int)Num(step, "times", 1);
                            List<object> sub = GetList(step, "steps");
                            for (int k = 0; k < times; k++)
                            {
                                if (_stop) return;
                                Emit("子循环 " + (k + 1) + "/" + times);
                                ExecSteps(sub, depth + 1);
                            }
                        }
                        break;

                    case "detect":
                        {
                            bool ok = Detect(step);
                            if (!ok)
                            {
                                Emit("检测超时：" + Str(step, "expect", "?"));
                            }
                        }
                        break;

                    case "ask":
                        {
                            var req = new AskRequest();
                            req.Id = Str(step, "id", "choice");
                            req.Title = Str(step, "title", "请选择");
                            req.Desc = Str(step, "desc", "");
                            req.Default = (int)Num(step, "default", 0);
                            System.Collections.Generic.List<object> opts = GetList(step, "options");
                            if (opts != null)
                            {
                                for (int k = 0; k < opts.Count; k++)
                                {
                                    var o = opts[k] as Dictionary<string, object>;
                                    if (o == null) { req.Labels.Add(Convert.ToString(opts[k])); req.Values.Add(Convert.ToString(opts[k])); continue; }
                                    req.Labels.Add(Str(o, "label", Convert.ToString(k + 1)));
                                    req.Values.Add(Str(o, "value", Str(o, "label", "")));
                                }
                            }
                            if (req.Labels.Count == 0) { Emit("ask 步骤没有选项，跳过"); break; }

                            _ask = req;
                            Emit("等待选择：" + req.Title);
                            var handler = Asked;
                            if (handler != null) handler(req);

                            // 阻塞等待用户响应（可被停止打断）
                            while (!req.Gate.WaitOne(200))
                            {
                                if (_stop) { _ask = null; return; }
                            }
                            _ask = null;

                            if (req.Result == -2) { _stop = true; Emit("用户取消，脚本停止"); return; }
                            if (req.Result < 0 || req.Result >= req.Values.Count) { _stop = true; Emit("没有有效选择，脚本停止"); return; }

                            _vars["ask_" + req.Id] = req.Values[req.Result];
                            _vars["ask_" + req.Id + "_idx"] = req.Result.ToString();
                            Emit("已选择：" + req.Labels[req.Result]);
                        }
                        break;

                    case "find":
                        {
                            string tplName = Str(step, "template", "");
                            List<object> rg = GetList(step, "region");
                            bool click = !step.ContainsKey("click") || Convert.ToBoolean(step["click"]);
                            int timeout = (int)Num(step, "timeoutMs", 3000);
                            int interval = (int)Num(step, "intervalMs", 250);
                            double minScore = Num(step, "minScore", 0.10);
                            List<object> offs = GetList(step, "clickOffset");
                            int odx = offs != null && offs.Count > 0 ? (int)Num2(offs, 0) : 0;
                            int ody = offs != null && offs.Count > 1 ? (int)Num2(offs, 1) : 0;
                            if (tplName.Length == 0) { Emit("find 步骤缺少 template"); break; }
                            FindAndClick(tplName, rg, click, timeout, interval, minScore,
                                         Str(step, "desc", ""), odx, ody);
                        }
                        break;

                    case "key":
                        {
                            string k = Str(step, "key", "");
                            if (k.Length > 0) KeyPress(k);
                        }
                        break;

                    case "scroll":
                        {
                            Scroll(SX((int)Num(step, "x", 0)), SY((int)Num(step, "y", 0)),
                                   (int)Num(step, "delta", -120), (int)Num(step, "times", 1));
                        }
                        break;

                    case "scrollto":
                        {
                            // 把列表滚到顶部：先向上滚多次，再向下滚 index 次，最后点固定行
                            int up = (int)Num(step, "up", 10);
                            int x = SX((int)Num(step, "x", 0)), y = SY((int)Num(step, "y", 0));
                            Scroll(x, y, -120, up);
                            Sleep(300);
                            string idxStr = Str(step, "indexVar", "");
                            int idx = 0;
                            if (idxStr.Length > 0) int.TryParse(Var(idxStr), out idx);
                            if (idx > 0) { Scroll(x, y, 120, idx); Sleep(300); }
                            Tap(SX((int)Num(step, "tapX", 0)), SY((int)Num(step, "tapY", 0)), "选择列表项");
                        }
                        break;

                    case "branch":
                        {
                            bool ok = Detect(step);
                            List<object> branch = ok ? GetList(step, "then") : GetList(step, "else");
                            ExecSteps(branch, depth + 1);
                        }
                        break;

                    default:
                        Emit("未知指令：" + op);
                        break;
                }
            }
        }

        // ---------------- 键盘 / 滚轮 ----------------

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int cmd);

        /// <summary>点击前确认游戏窗口在前台，避免把点击发到本程序或桌面。</summary>
        private bool EnsureGameForeground()
        {
            if (_hwnd == IntPtr.Zero) return false;
            if (GetForegroundWindow() == _hwnd) return true;
            try
            {
                if (IsIconic(_hwnd)) ShowWindow(_hwnd, 9);
                SetForegroundWindow(_hwnd);
                Sleep(250);
            }
            catch { }
            return GetForegroundWindow() == _hwnd;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref Point pt);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern void mouse_event(uint flags, uint dx, uint dy, int data, UIntPtr extra);

        private const uint WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;

        /// <summary>向游戏窗口发一个按键（单字符，如 "c"）。</summary>

        /// <summary>
        /// 在游戏窗口的指定区域内查找模板图；找到后（可选）点击中心点。
        /// region 为 [x, y, w, h]（窗口客户区坐标），省略则整窗搜索。
        /// </summary>
        private void FindAndClick(string tplName, List<object> region, bool click,
                                  int timeoutMs, int intervalMs, double minScore, string desc,
                                  int offX, int offY)
        {
            string tplPath = Path.Combine(MainWindow.AppDir, "templates", "detect", tplName + ".png");
            if (!File.Exists(tplPath))
            {
                Emit("找不到模板：" + tplPath);
                return;
            }

            Bitmap tpl = null;
            try { tpl = new Bitmap(tplPath); }
            catch (Exception ex) { Emit("模板加载失败：" + ex.Message); return; }

            int x0 = 0, y0 = 0, rw = 0, rh = 0;
            if (region != null && region.Count >= 4)
            {
                x0 = (int)Num2(region, 0); y0 = (int)Num2(region, 1);
                rw = (int)Num2(region, 2); rh = (int)Num2(region, 3);
            }

            DateTime deadline = DateTime.Now.AddMilliseconds(Math.Max(200, timeoutMs));
            int tries = 0;
            try
            {
                while (!_stop && DateTime.Now < deadline)
                {
                    tries++;
                    Bitmap shot = Cap.Capture(_hwnd, 0);
                    if (shot == null) { Sleep(Math.Max(80, intervalMs)); continue; }

                    try
                    {
                        int cx = x0, cy = y0;
                        int cw = rw > 0 ? rw : shot.Width - x0;
                        int ch = rh > 0 ? rh : shot.Height - y0;
                        if (cx < 0) cx = 0;
                        if (cy < 0) cy = 0;
                        if (cx + cw > shot.Width) cw = shot.Width - cx;
                        if (cy + ch > shot.Height) ch = shot.Height - cy;
                        if (cw <= tpl.Width || ch <= tpl.Height)
                        {
                            Emit("查找区域太小或越界");
                            return;
                        }

                        using (Bitmap crop = new Bitmap(cw, ch))
                        {
                            using (Graphics g = Graphics.FromImage(crop))
                                g.DrawImage(shot, new Rectangle(0, 0, cw, ch),
                                            new Rectangle(cx, cy, cw, ch), GraphicsUnit.Pixel);

                            double score;
                            System.Drawing.Point? hit = PanelReader.FindIcon(crop, tpl, out score, ch);
                            if (hit.HasValue)
                            {
                                // score 是采样点绝对差总和，换算成 0~1 的相对误差
                                int samples = 0;
                                for (int ty = 0; ty < tpl.Height; ty += 3)
                                    for (int tx = 0; tx < tpl.Width; tx += 3) samples++;
                                double norm = samples <= 0 ? 1 : score / (samples * 3.0 * 255.0);

                                if (norm <= minScore)
                                {
                                    int px = cx + hit.Value.X;
                                    int py = cy + hit.Value.Y;
                                    Emit("找到「" + (string.IsNullOrEmpty(desc) ? tplName : desc) + "」(" + px + "," + py
                                         + ") 误差 " + norm.ToString("0.000") + "，第 " + tries + " 次查找");
                                    if (click) Tap(px + offX, py + offY, string.IsNullOrEmpty(desc) ? tplName : desc);
                                    return;
                                }
                            }
                        }
                    }
                    finally { shot.Dispose(); }

                    Sleep(Math.Max(80, intervalMs));
                }
                Emit("未找到「" + (string.IsNullOrEmpty(desc) ? tplName : desc) + "」，已超时（" + timeoutMs + "ms）");
            }
            finally { if (tpl != null) tpl.Dispose(); }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out SRECT r);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out SRECT r);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct SRECT { public int L, T, R, B; }

        /// <summary>窗口边框偏移量：截图是全窗口，客户区坐标 = 截图坐标 - (bx,by)。</summary>
        private void BorderOffset(out int bx, out int by)
        {
            bx = 8; by = 31;
            try
            {
                SRECT wr, cr;
                if (_hwnd != IntPtr.Zero && GetWindowRect(_hwnd, out wr) && GetClientRect(_hwnd, out cr))
                {
                    int outerW = wr.R - wr.L, outerH = wr.B - wr.T;
                    int clientW = cr.R - cr.L, clientH = cr.B - cr.T;
                    bx = Math.Max(0, (outerW - clientW) / 2);
                    by = Math.Max(0, outerH - clientH - bx);
                }
            }
            catch { }
        }

        private static double Num2(List<object> arr, int index)
        {
            if (arr == null || index >= arr.Count) return 0;
            try { return Convert.ToDouble(arr[index]); } catch { return 0; }
        }


        /// <summary>按键名 → 虚拟键码。支持 tab/space/enter/esc/shift/ctrl/alt/f1..f12/方向键/单字符。</summary>
        public static int VkFor(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            string k = key.Trim().ToLowerInvariant();
            switch (k)
            {
                case "tab": return 0x09;
                case "enter": case "return": return 0x0D;
                case "esc": case "escape": return 0x1B;
                case "space": return 0x20;
                case "shift": return 0x10;
                case "ctrl": case "control": return 0x11;
                case "alt": return 0x12;
                case "backspace": return 0x08;
                case "delete": case "del": return 0x2E;
                case "up": return 0x26;
                case "down": return 0x28;
                case "left": return 0x25;
                case "right": return 0x27;
                case "home": return 0x24;
                case "end": return 0x23;
                case "pageup": return 0x21;
                case "pagedown": return 0x22;
            }
            if (k.Length == 1)
            {
                char ch = k[0];
                if (ch >= 'a' && ch <= 'z') return 0x41 + (ch - 'a');
                if (ch >= '0' && ch <= '9') return 0x30 + (ch - '0');
                return (int)ch;
            }
            if (k.Length >= 2 && k[0] == 'f')
            {
                int n;
                if (int.TryParse(k.Substring(1), out n) && n >= 1 && n <= 24) return 0x70 + (n - 1);
            }
            return 0;
        }

        private void KeyPress(string key)
        {
            if (_hwnd == IntPtr.Zero) return;
            if (!EnsureGameForeground()) { Emit("游戏窗口不在前台，跳过按键 " + key); return; }
            int vk = VkFor(key);
            if (vk <= 0) { Emit("不认识的按键：" + key); return; }
            Jitter(120, 260);

            // 优先真实键盘输入（带扫描码），PostMessage 对 Unity 类游戏常常无效
            bool ok = false;
            try { Input.RealKeyEx(vk); ok = true; }
            catch (Exception ex) { Emit("真实按键失败：" + ex.Message); }
            if (!ok)
            {
                PostMessage(_hwnd, WM_KEYDOWN, (IntPtr)vk, IntPtr.Zero);
                Sleep(60);
                PostMessage(_hwnd, WM_KEYUP, (IntPtr)vk, IntPtr.Zero);
            }
            Emit("按键：" + key + (ok ? "" : "（PostMessage 回退）"));
        }

        /// <summary>鼠标移到窗口内坐标后滚动滚轮（delta<0 向下）。</summary>
        private void Scroll(int x, int y, int delta, int times)
        {
            if (!EnsureGameForeground()) { Emit("游戏窗口不在前台，跳过滚轮"); return; }
            Point pt = new Point(x, y);
            ClientToScreen(_hwnd, ref pt);
            SetCursorPos(pt.X, pt.Y);
            Sleep(80);
            for (int i = 0; i < Math.Abs(times); i++)
            {
                mouse_event(MOUSEEVENTF_WHEEL, 0, 0, delta, UIntPtr.Zero);
                Sleep(120);
            }
        }

        // ---------------- 输入动作 ----------------

        private int SX(int x) { return _scaleX == 1.0 ? x : (int)Math.Round(x * _scaleX); }
        private int SY(int y) { return _scaleY == 1.0 ? y : (int)Math.Round(y * _scaleY); }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref TPOINT pt);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct TPOINT { public int X, Y; }

        private void Tap(int x, int y, string desc)
        {
            if (!EnsureGameForeground())
            {
                Emit("游戏窗口不在前台，跳过点击 " + x + "," + y);
                return;
            }
            // 拟人化：坐标 ±2px，前后随机延迟
            int jx = x + _rnd.Next(-2, 3);
            int jy = y + _rnd.Next(-2, 3);
            Jitter(120, 380);

            bool ok = false;
            if (InterceptionInput.Available)
                ok = InterceptionInput.Click(_hwnd, jx, jy);
            if (!ok) Input.RealClick(_hwnd, jx, jy);

            int scrX = jx, scrY = jy;
            try { TPOINT p = new TPOINT(); p.X = jx; p.Y = jy; if (ClientToScreen(_hwnd, ref p)) { scrX = p.X; scrY = p.Y; } } catch { }
            Emit("点击 client(" + jx + "," + jy + ") screen(" + scrX + "," + scrY + ")"
                 + (string.IsNullOrEmpty(desc) ? "" : " · " + desc));
            Jitter(80, 240);
        }

        private void Swipe(int x1, int y1, int x2, int y2, int ms)
        {
            if (!EnsureGameForeground())
            {
                Emit("游戏窗口不在前台，跳过滑动");
                return;
            }
            Jitter(80, 200);
            if (InterceptionInput.Available)
                InterceptionInput.Swipe(_hwnd, x1, y1, x2, y2, ms);
            else
                Input.RealClick(_hwnd, x2, y2);
            Emit("滑动 " + x1 + "," + y1 + " → " + x2 + "," + y2);
            Jitter(80, 200);
        }

        // ---------------- 画面检测 ----------------

        private bool Detect(Dictionary<string, object> step)
        {
            string expect = Str(step, "expect", "");
            int timeout = (int)Num(step, "timeoutMs", 3000);
            List<object> region = GetList(step, "region");

            string tplPath = Path.Combine(MainWindow.AppDir, "templates", "detect", expect + ".png");
            if (!File.Exists(tplPath))
            {
                Emit("检测跳过（缺少模板 " + expect + ".png）");
                return true;      // 没有模板时不做阻断，避免脚本卡死
            }

            Bitmap tpl = null;
            try { tpl = new Bitmap(tplPath); } catch { }
            if (tpl == null) return true;

            DateTime deadline = DateTime.Now.AddMilliseconds(Math.Max(200, timeout));
            while (DateTime.Now < deadline)
            {
                if (_stop) { tpl.Dispose(); return false; }
                _pauseGate.WaitOne();

                Bitmap bmp = Cap.Capture(_hwnd, 0);
                if (bmp != null)
                {
                    try
                    {
                        Rectangle box = new Rectangle(0, 0, bmp.Width, bmp.Height);
                        if (region != null && region.Count >= 4)
                        {
                            int x1 = (int)Convert.ToDouble(region[0]);
                            int y1 = (int)Convert.ToDouble(region[1]);
                            int x2 = (int)Convert.ToDouble(region[2]);
                            int y2 = (int)Convert.ToDouble(region[3]);
                            box = new Rectangle(
                                Math.Max(0, x1), Math.Max(0, y1),
                                Math.Max(1, Math.Min(bmp.Width, x2) - Math.Max(0, x1)),
                                Math.Max(1, Math.Min(bmp.Height, y2) - Math.Max(0, y1)));
                        }
                        if (Vision.FindTemplate(bmp, tpl, box, 72)) { tpl.Dispose(); return true; }
                    }
                    finally { bmp.Dispose(); }
                }
                Sleep(180);
            }
            tpl.Dispose();
            return false;
        }

        // ---------------- 工具 ----------------

        private void Jitter(int minMs, int maxMs)
        {
            Sleep(_rnd.Next(minMs, maxMs));
        }

        private void Sleep(int ms)
        {
            if (ms <= 0) return;
            int left = ms;
            while (left > 0 && !_stop)
            {
                _pauseGate.WaitOne();
                int chunk = Math.Min(120, left);
                Thread.Sleep(chunk);
                left -= chunk;
            }
        }

        private static string Str(Dictionary<string, object> d, string key, string def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return v.ToString();
            return def;
        }

        private static double Num(Dictionary<string, object> d, string key, double def)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return def;
            try { return Convert.ToDouble(v); } catch { return def; }
        }

        private static List<object> GetList(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v))
            {
                List<object> l = v as List<object>;
                if (l != null) return l;
                object[] arr = v as object[];
                if (arr != null) return new List<object>(arr);
            }
            return new List<object>();
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v)) return v as Dictionary<string, object>;
            return null;
        }
    }
}
