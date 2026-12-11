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
    public class ScriptRunner
    {
        public enum State { Idle, Running, Paused, Stopped, Done, Error }

        public event Action<string> Logged;
        public event Action Changed;

        private State _state = State.Idle;
        private string _scriptName = "";
        private string _taskName = "";
        private string _message = "";
        private int _rounds;
        private int _progress;
        private DateTime _startedAt;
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
                if (loopCfg != null)
                {
                    times = (int)Num(loopCfg, "times", 1);
                    intervalSec = (int)Num(loopCfg, "intervalSec", 0);
                    if (times <= 0) times = 1;
                }

                Emit("脚本开始：" + _scriptName);
                for (int round = 1; round <= times; round++)
                {
                    if (_stop) break;
                    _pauseGate.WaitOne();
                    if (_stop) break;

                    _rounds = round;
                    _progress = (int)((double)(round - 1) / times * 100);
                    Raise();
                    Emit("第 " + round + "/" + times + " 轮");

                    ExecSteps(steps, 0);
                    if (_stop) break;

                    if (intervalSec > 0 && round < times)
                    {
                        Emit("等待 " + intervalSec + " 秒后进入下一轮");
                        Sleep(intervalSec * 1000);
                    }
                }

                if (_stop)
                {
                    _state = State.Stopped;
                    Emit("脚本已停止");
                }
                else
                {
                    _state = State.Done;
                    _progress = 100;
                    Emit("脚本执行完成");
                }
                Raise();
            }
            catch (Exception ex)
            {
                _state = State.Error;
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
                        Tap((int)Num(step, "x", 0), (int)Num(step, "y", 0), Str(step, "desc", ""));
                        break;

                    case "swipe":
                        Swipe((int)Num(step, "x1", 0), (int)Num(step, "y1", 0),
                              (int)Num(step, "x2", 0), (int)Num(step, "y2", 0),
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

        // ---------------- 输入动作 ----------------

        private void Tap(int x, int y, string desc)
        {
            // 拟人化：坐标 ±2px，前后随机延迟
            int jx = x + _rnd.Next(-2, 3);
            int jy = y + _rnd.Next(-2, 3);
            Jitter(120, 380);

            bool ok = false;
            if (InterceptionInput.Available)
                ok = InterceptionInput.Click(_hwnd, jx, jy);
            if (!ok) Input.RealClick(_hwnd, jx, jy);

            Emit("点击 " + jx + "," + jy + (string.IsNullOrEmpty(desc) ? "" : " · " + desc));
            Jitter(80, 240);
        }

        private void Swipe(int x1, int y1, int x2, int y2, int ms)
        {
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
