using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MMRecorder
{
    /// <summary>一条录制事件。</summary>
    /// <summary>脚本里的一条截图需求（一个 find 步骤）。</summary>
    public class ShotTarget
    {
        public string Script = "";   // 脚本 id（相对路径）
        public string Name = "";     // 脚本显示名
        public string Folder = "";
        public string Tpl = "";      // 模板名
        public string Desc = "";
        public string Region = "";
    }

    public class RecEvent
    {
        public int T;
        public string Kind;   // move / down / up / wheel / keydown / keyup
        public int X, Y;
        public int Data;
        public string Key;
    }

    public static class Program
    {
        public static string AppDir
        {
            get { return Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location); }
        }

        [STAThread]
        public static void Main(string[] args)
        {
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.Run(new RecorderWindow());
        }
    }

    /// <summary>
    /// MMRecorder —— 独立录制工具，界面与 MMAutopilot 完全同一套（同 style.css / 同 token）。
    /// </summary>
    public class RecorderWindow : Window
    {
        private const int WH_MOUSE_LL = 14, WH_KEYBOARD_LL = 13;
        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_NOREPEAT = 0x4000;
        private const int VK_F5 = 0x74, VK_F9 = 0x78, VK_F10 = 0x79;

        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hMod, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct BROWSEINFO
        {
            public IntPtr hwndOwner;
            public IntPtr pidlRoot;
            public string pszDisplayName;
            public string lpszTitle;
            public uint ulFlags;
            public IntPtr lpfn;
            public IntPtr lParam;
            public int iImage;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHBrowseForFolder(ref BROWSEINFO bi);
        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern bool SHGetPathFromIDList(IntPtr pidl, StringBuilder path);

        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HTCAPTION = 0x2;

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] private struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] private struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr extra; }
        private delegate bool EnumProc(IntPtr h, IntPtr p);

        private readonly List<RecEvent> _events = new List<RecEvent>();
        private readonly IntPtr _game;
        private bool _recording;
        private DateTime _startAt;
        private int _lastMoveT = -1000, _lastX = -9999, _lastY = -9999;
        private HookProc _mouseProc, _keyProc;
        private IntPtr _mouseHook, _keyHook;
        private WebView2 _web;
        private GlowWindow _glow;
        private string _hint = "正在查找游戏窗口…";
        private string _outDir = "";
        private byte[] _shotPng;
        private string _shotDir = "";
        private System.Collections.Generic.List<ShotTarget> _shotTargets = new System.Collections.Generic.List<ShotTarget>();
        private int _catalogSeq;
        private int _catalogSent = -1;
        private int _shotW, _shotH;
        private int _shotSeq;
        private int _shotSent = -1;
        private string _toast = "";
        private string _toastKind = "";
        private int _toastSeq;

        /// <summary>诊断日志：MMRecorder.log（与 exe 同目录）。</summary>
        private static void LogLine(string m)
        {
            try
            {
                File.AppendAllText(Path.Combine(Program.AppDir, "MMRecorder.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + "  " + m + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }
        private DispatcherTimer _tick;

        public RecorderWindow()
        {
            _game = FindGameWindow();

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Width = 440;
            Height = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF5, 0xFC));
            Title = "MMRecorder";
            try
            {
                string ico = Path.Combine(Program.AppDir, "recorder.ico");
                if (File.Exists(ico)) Icon = BitmapFrame.Create(new Uri(ico, UriKind.Absolute));
            }
            catch { }

            var chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.ResizeBorderThickness = new Thickness(0);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.CornerRadius = new CornerRadius(0);
            WindowChrome.SetWindowChrome(this, chrome);

            _web = new WebView2();
            var frame = new Border();
            frame.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE9, 0xE4, 0xF6));
            frame.BorderThickness = new Thickness(1);
            frame.Child = _web;
            Content = frame;

            Loaded += OnLoaded;
            LocationChanged += delegate { SyncGlow(); };
            SizeChanged += delegate { SyncGlow(); };
            StateChanged += delegate { SyncGlow(); };
            Activated += delegate { BringGlowBehind(); };
            Closed += delegate
            {
                try { if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook); } catch { }
                try { if (_keyHook != IntPtr.Zero) UnhookWindowsHookEx(_keyHook); } catch { }
                try
                {
                    IntPtr h = new WindowInteropHelper(this).Handle;
                    UnregisterHotKey(h, 21);
                    UnregisterHotKey(h, 22);
                    UnregisterHotKey(h, 23);
                }
                catch { }
                try { if (_glow != null) _glow.Close(); } catch { }
            };
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(h).AddHook(WndProc);
                RegisterHotKey(h, 21, MOD_NOREPEAT, VK_F9);
                RegisterHotKey(h, 22, MOD_NOREPEAT, VK_F10);
                RegisterHotKey(h, 23, MOD_NOREPEAT, VK_F5);

                string profile = Path.Combine(Path.GetTempPath(), "MMRecorder-webview");
                var env = await CoreWebView2Environment.CreateAsync(null, profile);
                await _web.EnsureCoreWebView2Async(env);

                var core = _web.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDevToolsEnabled = true;
                core.Settings.IsZoomControlEnabled = false;
                core.WebMessageReceived += OnWebMessage;

                string ui = Path.Combine(Program.AppDir, "recorder-ui", "index.html");
                core.Navigate(new Uri(ui).AbsoluteUri);

                _mouseProc = MouseHook;
                _keyProc = KeyHook;
                IntPtr mod = GetModuleHandle(null);
                _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, mod, 0);
                _keyHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, mod, 0);

                _hint = _game != IntPtr.Zero
                    ? "已找到游戏窗口，坐标将换算为窗口内坐标"
                    : "未找到游戏窗口，坐标将按屏幕坐标记录";

                StartTick();

                // 霓虹光晕（与 MMAutopilot 同款）：独立透明层贴在窗口下面
                ApplyFrameStyle();
                _glow = new GlowWindow();
                _glow.Show();
                SyncGlow();
            }
            catch (Exception ex)
            {
                MessageBox.Show("MMRecorder 初始化失败：\n" + ex.Message, "MMRecorder");
            }
        }

        // ---------------- 霓虹光晕 ----------------

        private void ApplyFrameStyle()
        {
            try
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                int pref = 1;                                   // 直角
                DwmSetWindowAttribute(h, 33, ref pref, 4);
                int border = unchecked((int)0x00EFE7FA);        // 浅紫描边
                DwmSetWindowAttribute(h, 34, ref border, 4);
            }
            catch { }
        }

        private void SyncGlow()
        {
            if (_glow == null) return;
            if (WindowState == WindowState.Minimized)
            {
                _glow.Hide();
                return;
            }
            if (!_glow.IsVisible) _glow.Show();
            _glow.Left = Left - GlowWindow.GlowPad;
            _glow.Top = Top - GlowWindow.GlowPad;
            _glow.Width = ActualWidth + GlowWindow.GlowPad * 2;
            _glow.Height = ActualHeight + GlowWindow.GlowPad * 2;
            BringGlowBehind();
        }

        private void BringGlowBehind()
        {
            if (_glow == null || !_glow.IsVisible) return;
            try
            {
                IntPtr main = new WindowInteropHelper(this).Handle;
                IntPtr glow = new WindowInteropHelper(_glow).Handle;
                if (main == IntPtr.Zero || glow == IntPtr.Zero) return;
                SetWindowPos(glow, main, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            catch { }
        }

        private static IntPtr FindGameWindow()
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                if (!IsWindowVisible(h)) return true;
                var cls = new StringBuilder(256);
                GetClassName(h, cls, 256);
                if (cls.ToString() != "UnityWndClass") return true;
                var title = new StringBuilder(256);
                GetWindowText(h, title, 256);
                string t = title.ToString();
                if (t.IndexOf("瑪奇", StringComparison.Ordinal) >= 0 ||
                    t.IndexOf("Mabinogi", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    found = h;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        // ================= 消息 =================

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string msg = "";
            try { msg = e.TryGetWebMessageAsString(); } catch { }
            if (msg == null) msg = "";
            msg = msg.Trim();
            LogLine("msg <- " + (msg.Length > 70 ? msg.Substring(0, 70) + "..." : msg));
            if (msg == "pickdir") { PickDir(); return; }
            if (msg.StartsWith("shotsave:", StringComparison.Ordinal))
            {
                SaveShot(msg.Substring(9));
                return;
            }
            if (msg.StartsWith("save:", StringComparison.Ordinal))
            {
                SaveScript(msg.Substring(5));
                return;
            }
            if (msg.StartsWith("jserr:", StringComparison.Ordinal)) { LogLine("JS 错误：" + msg.Substring(6)); return; }
            if (msg == "scan") { ScanShotCatalog(); PushState(); return; }
            if (msg.StartsWith("shoot:", StringComparison.Ordinal))
            {
                string[] parts = msg.Substring(6).Split('|');
                if (parts.Length >= 2) BeginTemplateShot(parts[0], parts[1]);
                return;
            }
            switch (msg)
            {
                case "toggle": if (_recording) StopRecording(); else StartRecording(); break;
                case "save": SaveScript(""); break;
                case "shot": BeginShot(); break;
                case "shotcancel": _shotPng = null; PushState(); break;
                case "min": WindowState = WindowState.Minimized; break;
                case "close": Close(); break;
                case "drag":
                    try
                    {
                        IntPtr hw = new WindowInteropHelper(this).Handle;
                        ReleaseCapture();
                        SendMessage(hw, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                    }
                    catch { }
                    break;
            }
        }

        private void PushState()
        {
            if (_web == null || _web.CoreWebView2 == null) return;
            try
            {
                var sb = new StringBuilder();
                int ms = _recording ? (int)(DateTime.UtcNow - _startAt).TotalMilliseconds : (_events.Count > 0 ? _lastT : 0);
                sb.Append("{\"t\":\"state\",\"recording\":").Append(_recording ? "true" : "false")
                  .Append(",\"ms\":").Append(ms)
                  .Append(",\"count\":").Append(_events.Count)
                  .Append(",\"hint\":\"").Append(Esc(_hint))
                  .Append("\",\"dir\":\"").Append(Esc(DefaultDir()))
                  .Append("\",\"catalog\":")
                  .Append(_catalogSent == _catalogSeq ? "null" : CatalogJson())
                  .Append(",\"shot\":")
                  .Append(_shotPng != null && _shotSent != _shotSeq
                          ? ("{\"w\":" + _shotW + ",\"h\":" + _shotH + ",\"name\":\"截图 " + DateTime.Now.ToString("MM-dd HH-mm") + "\",\"dir\":\"" + Esc(ShotDir()) + "\"}")
                          : "null")
                  .Append(",\"toast\":\"").Append(_toastSent == _toastSeq ? "" : Esc(_toast))
                  .Append("\",\"toastKind\":\"").Append(Esc(_toastKind)).Append("\",\"log\":[");
                int start = Math.Max(0, _events.Count - 8);
                bool first = true;
                for (int i = start; i < _events.Count; i++)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(Esc(Fmt(_events[i]))).Append('"');
                }
                sb.Append("]}");
                if (_toastSent != _toastSeq) _toastSent = _toastSeq;
                if (_shotPng != null && _shotSent != _shotSeq) _shotSent = _shotSeq;
                if (_catalogSent != _catalogSeq) _catalogSent = _catalogSeq;
                _web.CoreWebView2.PostWebMessageAsJson(sb.ToString());
            }
            catch { }
        }

        /// <summary>把截图目标清单拼成 JSON。</summary>
        private string CatalogJson()
        {
            var sb = new StringBuilder();
            sb.Append("[");
            for (int i = 0; i < _shotTargets.Count; i++)
            {
                var t = _shotTargets[i];
                if (i > 0) sb.Append(',');
                bool exists = File.Exists(TemplatePath(t.Tpl));
                sb.Append("{\"script\":\"").Append(Esc(t.Script))
                  .Append("\",\"name\":\"").Append(Esc(t.Name))
                  .Append("\",\"folder\":\"").Append(Esc(t.Folder))
                  .Append("\",\"tpl\":\"").Append(Esc(t.Tpl))
                  .Append("\",\"desc\":\"").Append(Esc(t.Desc))
                  .Append("\",\"region\":\"").Append(Esc(t.Region))
                  .Append("\",\"exists\":").Append(exists ? "true" : "false")
                  .Append("}");
            }
            sb.Append("]");
            return sb.ToString();
        }

        private int _lastT;
        private int _toastSent = -1;

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n");
        }

        private static string Fmt(RecEvent e)
        {
            string t = (e.T / 1000.0).ToString("0.0") + "s";
            if (e.Kind == "keydown") return t + "  按键 " + e.Key;
            if (e.Kind == "down") return t + "  点击 (" + e.X + ", " + e.Y + ")" + (e.Data == 2 ? " 右键" : "");
            if (e.Kind == "wheel") return t + "  滚轮 " + (e.Data < 0 ? "↓" : "↑") + " @ (" + e.X + ", " + e.Y + ")";
            if (e.Kind == "move") return t + "  移动到 (" + e.X + ", " + e.Y + ")";
            return t + "  " + e.Kind;
        }

        // ================= 录制 =================

        private int NowMs() { return (int)(DateTime.UtcNow - _startAt).TotalMilliseconds; }

        private void StartRecording()
        {
            _events.Clear();
            _recording = true;
            _startAt = DateTime.UtcNow;
            _lastMoveT = -1000; _lastX = -9999; _lastY = -9999;
            _hint = "录制中：操作游戏即可，按 F10 停止";
            PushState();
        }

        private void StopRecording()
        {
            if (!_recording) return;
            _recording = false;
            _lastT = NowMs();
            _hint = _events.Count > 0 ? "已停止，可以保存脚本" : "没有录到内容，重新按 F9 开始";
            PushState();
        }

        private void AddEvent(string kind, int x, int y, int data, string key)
        {
            if (!_recording) return;
            var e = new RecEvent();
            e.T = NowMs();
            e.Kind = kind; e.X = x; e.Y = y; e.Data = data; e.Key = key;
            _events.Add(e);
            _lastT = e.T;
        }

        private void ToClient(ref POINT p)
        {
            if (_game != IntPtr.Zero) { try { ScreenToClient(_game, ref p); } catch { } }
        }

        // ================= 钩子 =================

        private IntPtr MouseHook(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && _recording)
            {
                try
                {
                    var d = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                    int msg = wParam.ToInt32();
                    POINT p = d.pt;
                    ToClient(ref p);
                    if (msg == 0x0200)
                    {
                        int t = NowMs();
                        if (t - _lastMoveT >= 60 && (Math.Abs(p.X - _lastX) > 8 || Math.Abs(p.Y - _lastY) > 8))
                        {
                            _lastMoveT = t; _lastX = p.X; _lastY = p.Y;
                            AddEvent("move", p.X, p.Y, 0, "");
                        }
                    }
                    else if (msg == 0x0201) AddEvent("down", p.X, p.Y, 1, "");
                    else if (msg == 0x0204) AddEvent("down", p.X, p.Y, 2, "");
                    else if (msg == 0x0202) AddEvent("up", p.X, p.Y, 1, "");
                    else if (msg == 0x0205) AddEvent("up", p.X, p.Y, 2, "");
                    else if (msg == 0x020A)
                    {
                        int delta = (short)((d.mouseData >> 16) & 0xFFFF);
                        AddEvent("wheel", p.X, p.Y, delta, "");
                    }
                }
                catch { }
            }
            return CallNextHookEx(_mouseHook, code, wParam, lParam);
        }

        private IntPtr KeyHook(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && _recording)
            {
                try
                {
                    var d = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    int vk = (int)d.vkCode;
                    if (vk == VK_F9 || vk == VK_F10) return CallNextHookEx(_keyHook, code, wParam, lParam);
                    int msg = wParam.ToInt32();
                    if (msg == 0x0100) AddEvent("keydown", 0, 0, vk, VkToChar(vk));
                    else if (msg == 0x0101) AddEvent("keyup", 0, 0, vk, VkToChar(vk));
                }
                catch { }
            }
            return CallNextHookEx(_keyHook, code, wParam, lParam);
        }

        private static string VkToChar(int vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return ((char)('a' + (vk - 0x41))).ToString();
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk == 0x20) return "space";
            if (vk == 0x0D) return "enter";
            if (vk == 0x1B) return "esc";
            if (vk == 0x09) return "tab";
            return "vk" + vk;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == 21) { if (!_recording) StartRecording(); }
                else if (id == 22) { if (_recording) StopRecording(); }
                else if (id == 23) { BeginShot(); }
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void StartTick()
        {
            _tick = new DispatcherTimer();
            _tick.Interval = TimeSpan.FromMilliseconds(140);
            _tick.Tick += delegate { PushState(); };
            _tick.Start();
            PushState();
        }

        // ================= 保存 =================

        /// <summary>F5：隐藏自己，拖拽选区，松开后截屏并弹出命名窗。</summary>
        private void BeginShot()
        {
            try
            {
                LogLine("shot: begin");
                var wasState = WindowState;
                Hide();
                var overlay = new CaptureOverlayWindow();
                overlay.Finished += delegate(bool ok)
                {
                    System.Drawing.Rectangle? rect = overlay.PickedPixels;
                    Show();
                    WindowState = wasState == WindowState.Minimized ? WindowState.Normal : wasState;
                    Activate();
                    if (!ok || !rect.HasValue) return;

                    // 等遮罩消失、画面稳定后再截
                    var timer = new System.Windows.Threading.DispatcherTimer();
                    timer.Interval = TimeSpan.FromMilliseconds(160);
                    timer.Tick += delegate
                    {
                        timer.Stop();
                        CaptureNow(rect.Value);
                    };
                    timer.Start();
                };
                overlay.Show();
                overlay.Activate();
            }
            catch (Exception ex)
            {
                Show();
                SetToast("截图模式启动失败：" + ex.Message, "err");
                PushState();
            }
        }

        /// <summary>真正截图并弹出保存窗。</summary>
        private void CaptureNow(System.Drawing.Rectangle r)
        {
            try
            {
                using (var bmp = new System.Drawing.Bitmap(r.Width, r.Height))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                        g.CopyFromScreen(r.Left, r.Top, 0, 0, new System.Drawing.Size(r.Width, r.Height));

                    using (var ms = new MemoryStream())
                    {
                        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        _shotPng = ms.ToArray();
                    }
                }
                _shotW = r.Width;
                _shotH = r.Height;
                _shotSeq = Environment.TickCount;
                LogLine("shot: captured " + _shotW + "x" + _shotH);
                PushState();
            }
            catch (Exception ex)
            {
                SetToast("截图失败：" + ex.Message, "err");
                PushState();
            }
        }

        /// <summary>保存刚才截的图：name 为文件名（不含扩展名），dir 可指定目录。</summary>
        private void SaveShot(string payload)
        {
            try
            {
                if (_shotPng == null) { SetToast("没有待保存的截图", "err"); PushState(); return; }
                string name = "", dir = "";
                if (!string.IsNullOrEmpty(payload) && payload.TrimStart().StartsWith("{"))
                {
                    var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var d = ser.Deserialize<Dictionary<string, object>>(payload);
                    if (d != null)
                    {
                        if (d.ContainsKey("name")) name = Convert.ToString(d["name"]);
                        if (d.ContainsKey("dir")) dir = Convert.ToString(d["dir"]);
                    }
                }
                if (!string.IsNullOrEmpty(dir)) _shotDir = dir;
                name = SanitizeName(name);
                if (string.IsNullOrEmpty(name)) name = "截图 " + DateTime.Now.ToString("MM-dd HH-mm-ss");

                string targetDir = ShotDir();
                Directory.CreateDirectory(targetDir);
                string file = name + ".png";
                File.WriteAllBytes(Path.Combine(targetDir, file), _shotPng);
                _shotPng = null;
                _shotSent = -1;
                LogLine("shot saved: " + Path.Combine(targetDir, file));
                SetToast("截图已保存：" + Path.Combine(targetDir, file), "ok");
                PushState();
            }
            catch (Exception ex)
            {
                SetToast("保存截图失败：" + ex.Message, "err");
                PushState();
            }
        }

        /// <summary>扫 scripts 目录，收集所有脚本里的 find 步骤（需要截图的地方）。</summary>
        private void ScanShotCatalog()
        {
            _shotTargets.Clear();
            try
            {
                string dir = Path.Combine(Program.AppDir, "scripts");
                if (!Directory.Exists(dir)) { LogLine("scan: scripts 目录不存在"); return; }

                string[] files = Directory.GetFiles(dir, "*.mmap", SearchOption.AllDirectories);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                ser.MaxJsonLength = 8 * 1024 * 1024;

                foreach (string file in files)
                {
                    try
                    {
                        var root = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
                        if (root == null) continue;
                        string id = "";
                        try { id = file.Substring(dir.Length).TrimStart('\\', '/'); } catch { id = Path.GetFileName(file); }
                        id = id.Substring(0, id.Length - Path.GetExtension(id).Length).Replace('\\', '/');

                        string name = root.ContainsKey("name") ? Convert.ToString(root["name"]) : Path.GetFileNameWithoutExtension(file);
                        string folder = id.Contains("/") ? id.Substring(0, id.LastIndexOf('/')) : "";

                        object stepsObj;
                        if (!root.TryGetValue("steps", out stepsObj)) continue;
                        var steps = stepsObj as System.Collections.IList;
                        if (steps == null) continue;

                        CollectFinds(steps, id, name, folder);
                    }
                    catch (Exception ex) { LogLine("scan " + Path.GetFileName(file) + " 失败：" + ex.Message); }
                }
                LogLine("scan: " + _shotTargets.Count + " 个截图目标");
                _catalogSeq++;
            }
            catch (Exception ex) { LogLine("scan failed: " + ex.Message); }
        }

        private void CollectFinds(System.Collections.IList steps, string id, string name, string folder)
        {
            foreach (object o in steps)
            {
                var step = o as Dictionary<string, object>;
                if (step == null) continue;
                string op = step.ContainsKey("op") ? Convert.ToString(step["op"]) : "";
                if (op == "find" && step.ContainsKey("template"))
                {
                    var t = new ShotTarget();
                    t.Script = id; t.Name = name; t.Folder = folder;
                    t.Tpl = Convert.ToString(step["template"]);
                    t.Desc = step.ContainsKey("desc") ? Convert.ToString(step["desc"]) : t.Tpl;
                    t.Region = "";
                    object rg;
                    if (step.TryGetValue("region", out rg) && rg is System.Collections.IList)
                    {
                        var arr = (System.Collections.IList)rg;
                        var parts = new System.Collections.Generic.List<string>();
                        foreach (object v in arr) parts.Add(Convert.ToString(v));
                        t.Region = string.Join(",", parts.ToArray());
                    }
                    _shotTargets.Add(t);
                }
                // loop / branch 里的子步骤也扫
                foreach (string k in new string[] { "steps", "then", "else" })
                {
                    object sub;
                    if (step.TryGetValue(k, out sub))
                    {
                        var list = sub as System.Collections.IList;
                        if (list != null) CollectFinds(list, id, name, folder);
                    }
                }
            }
        }

        private string TemplatePath(string tpl)
        {
            return Path.Combine(Program.AppDir, "templates", "detect", tpl + ".png");
        }

        /// <summary>给某条脚本的某个模板截图：拖拽选区后直接覆盖保存到 templates/detect。</summary>
        private void BeginTemplateShot(string scriptId, string tpl)
        {
            try
            {
                LogLine("shoot: " + scriptId + " / " + tpl);
                var wasState = WindowState;
                Hide();
                var overlay = new CaptureOverlayWindow();
                overlay.Finished += delegate(bool ok)
                {
                    System.Drawing.Rectangle? rect = overlay.PickedPixels;
                    Show();
                    WindowState = wasState == WindowState.Minimized ? WindowState.Normal : wasState;
                    Activate();
                    if (!ok || !rect.HasValue) return;

                    var timer = new System.Windows.Threading.DispatcherTimer();
                    timer.Interval = TimeSpan.FromMilliseconds(160);
                    timer.Tick += delegate
                    {
                        timer.Stop();
                        SaveTemplateShot(rect.Value, scriptId, tpl);
                    };
                    timer.Start();
                };
                overlay.Show();
                overlay.Activate();
            }
            catch (Exception ex)
            {
                Show();
                SetToast("截图失败：" + ex.Message, "err");
                PushState();
            }
        }

        private void SaveTemplateShot(System.Drawing.Rectangle r, string scriptId, string tpl)
        {
            try
            {
                string path = TemplatePath(tpl);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var bmp = new System.Drawing.Bitmap(r.Width, r.Height))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                        g.CopyFromScreen(r.Left, r.Top, 0, 0, new System.Drawing.Size(r.Width, r.Height));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                LogLine("template saved: " + path + " (" + r.Width + "x" + r.Height + ")");
                SetToast("已保存模板 " + tpl + ".png（" + r.Width + "×" + r.Height + "）", "ok");
                ScanShotCatalog();
                PushState();
            }
            catch (Exception ex)
            {
                SetToast("保存模板失败：" + ex.Message, "err");
                PushState();
            }
        }

        /// <summary>选择保存目录（系统文件夹选择框）。</summary>
        private void PickDir()
        {
            try
            {
                var bi = new BROWSEINFO();
                bi.hwndOwner = new WindowInteropHelper(this).Handle;
                bi.lpszTitle = "选择脚本保存位置";
                bi.ulFlags = 0x0041;                 // RETURNONLYFSDIRS | NEWDIALOGSTYLE
                IntPtr pidl = SHBrowseForFolder(ref bi);
                if (pidl == IntPtr.Zero) return;
                var sb = new StringBuilder(1024);
                if (SHGetPathFromIDList(pidl, sb))
                {
                    _outDir = sb.ToString();
                    LogLine("pickdir -> " + _outDir);
                    PushState();
                }
            }
            catch (Exception ex) { LogLine("pickdir failed: " + ex.Message); }
        }

        private string ShotDir()
        {
            if (!string.IsNullOrEmpty(_shotDir) && Directory.Exists(_shotDir)) return _shotDir;
            string d = Path.Combine(Program.AppDir, "shots");
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }

        private string DefaultDir()
        {
            if (!string.IsNullOrEmpty(_outDir) && Directory.Exists(_outDir)) return _outDir;
            string d = Path.Combine(Program.AppDir, "scripts");
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }

        private void SaveScript(string payload)
        {
            // payload 是 JSON：{file,name,type,author,desc,minutes,dir}
            string wantedName = "";
            string dispName = "", type = "自定义", author = "录制", desc = "", dir = "";
            int minutes = 5;
            int postDelay = 3;
            try
            {
                if (!string.IsNullOrEmpty(payload) && payload.TrimStart().StartsWith("{"))
                {
                    var ser = new JavaScriptSerializer();
                    var d = ser.Deserialize<Dictionary<string, object>>(payload);
                    if (d != null)
                    {
                        if (d.ContainsKey("file")) wantedName = Convert.ToString(d["file"]);
                        if (d.ContainsKey("name")) dispName = Convert.ToString(d["name"]);
                        if (d.ContainsKey("type")) type = Convert.ToString(d["type"]);
                        if (d.ContainsKey("author")) author = Convert.ToString(d["author"]);
                        if (d.ContainsKey("desc")) desc = Convert.ToString(d["desc"]);
                        if (d.ContainsKey("dir")) dir = Convert.ToString(d["dir"]);
                        int m0;
                        if (d.ContainsKey("minutes") && int.TryParse(Convert.ToString(d["minutes"]), out m0)) minutes = m0;
                        int pd0;
                        if (d.ContainsKey("postDelay") && int.TryParse(Convert.ToString(d["postDelay"]), out pd0)) postDelay = pd0;
                    }
                }
                else wantedName = payload;
            }
            catch (Exception ex)
            {
                LogLine("save payload parse error: " + ex.Message);
                SetToast("保存失败：参数解析错误", "err");
                PushState();
                return;
            }
            if (string.IsNullOrEmpty(wantedName)) wantedName = "";

            if (!string.IsNullOrEmpty(dir)) _outDir = dir;
            wantedName = SanitizeName(wantedName);
            if (string.IsNullOrEmpty(dispName)) dispName = wantedName;
            if (minutes < 1) minutes = 1; if (minutes > 600) minutes = 600;
            if (postDelay < 0) postDelay = 0; if (postDelay > 600) postDelay = 600;
            LogLine("save: events=" + _events.Count);
            if (_events.Count == 0)
            {
                _hint = "还没有录制内容，先按 F9 开始录制";
                SetToast("还没有录制内容，先按 F9 开始录制", "err");
                PushState();
                return;
            }
            try
            {
                int steps = Save(wantedName, dispName, type, author, desc, minutes, postDelay);
                string savedPath = Path.Combine(_outDir, _lastFile);
                string extra = "";
                if (!string.IsNullOrEmpty(_lastSynced))
                {
                    extra = "（已同步到 bin\\scripts）";
                    LogLine("save ok (synced): " + _lastSynced);
                }
                _hint = "已保存 " + steps + " 步：" + savedPath + extra;
                SetToast("已保存 " + steps + " 步：" + savedPath + extra, "ok");
                LogLine("save ok: " + _lastFile + " steps=" + steps);
                PushState();
            }
            catch (Exception ex)
            {
                _hint = "保存失败：" + ex.Message;
                SetToast("保存失败：" + ex.Message, "err");
                LogLine("save failed: " + ex.Message);
                PushState();
            }
        }

        private void SetToast(string text, string kind)
        {
            _toast = text;
            _toastKind = kind;
            _toastSeq = Environment.TickCount;
        }

        private string _lastFile = "";
        private string _lastSynced = "";

        private static string SanitizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            name = name.Trim();
            foreach (char ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
            name = name.Replace('/', '_').Replace('\\', '_');
            if (name.Length > 60) name = name.Substring(0, 60);
            return name;
        }

        private int Save(string wantedName, string dispName, string type, string author, string desc, int minutes, int postDelay)
        {
            var steps = new List<string>();
            int lastT = 0;
            int i = 0;
            while (i < _events.Count)
            {
                var e = _events[i];

                if (e.Kind == "wheel")
                {
                    int sign = Math.Sign(e.Data);
                    int times = 1;
                    int j = i + 1;
                    while (j < _events.Count && _events[j].Kind == "wheel" && Math.Sign(_events[j].Data) == sign) { times++; j++; }
                    AddWait(steps, e.T - lastT);
                    steps.Add("{\"op\":\"scroll\",\"x\":" + e.X + ",\"y\":" + e.Y + ",\"delta\":" + (sign * 120) + ",\"times\":" + times + "}");
                    lastT = _events[j - 1].T;
                    i = j;
                    continue;
                }

                if (e.Kind == "keydown")
                {
                    AddWait(steps, e.T - lastT);
                    steps.Add("{\"op\":\"key\",\"key\":\"" + e.Key + "\"}");
                    lastT = e.T;
                    i++;
                    continue;
                }

                if (e.Kind == "down")
                {
                    int x0 = e.X, y0 = e.Y, button = e.Data, t0 = e.T;
                    int j = i + 1, lx = x0, ly = y0;
                    while (j < _events.Count && _events[j].Kind != "up")
                    {
                        if (_events[j].Kind == "move") { lx = _events[j].X; ly = _events[j].Y; }
                        j++;
                    }
                    int t1 = j < _events.Count ? _events[j].T : t0;
                    AddWait(steps, t0 - lastT);
                    if (Math.Abs(lx - x0) > 12 || Math.Abs(ly - y0) > 12)
                        steps.Add("{\"op\":\"swipe\",\"x1\":" + x0 + ",\"y1\":" + y0 + ",\"x2\":" + lx + ",\"y2\":" + ly + ",\"ms\":" + Math.Max(120, t1 - t0) + "}");
                    else
                        steps.Add("{\"op\":\"tap\",\"x\":" + x0 + ",\"y\":" + y0 + (button == 2 ? ",\"right\":true" : "") + "}");
                    lastT = t1;
                    i = j + 1;
                    continue;
                }
                i++;
            }

            string dir = DefaultDir();
            Directory.CreateDirectory(dir);
            string stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
            string id = "user-" + stamp;
            if (!string.IsNullOrEmpty(wantedName))
            {
                _lastFile = wantedName + ".mmap";
                id = wantedName;
            }
            else
            {
                _lastFile = id + ".mmap";
            }
            string json = "{\n"
                + "  \"format\": \"mmap\",\n"
                + "  \"version\": 1,\n"
                + "  \"id\": \"" + id + "\",\n"
                + "  \"name\": \"" + J(dispName) + "\",\n"
                + "  \"type\": \"" + J(type) + "\",\n"
                + "  \"author\": \"" + J(author) + "\",\n"
                + "  \"description\": \"" + J(string.IsNullOrEmpty(desc) ? ("由 MMRecorder 录制生成，共 " + steps.Count + " 步。") : desc) + "\",\n"
                + "  \"estMinutes\": " + minutes + ",\n"
                + "  \"postDelaySec\": " + postDelay + ",\n"
                + "  \"loop\": { \"times\": 1, \"intervalSec\": 0, \"onError\": \"retry\", \"retry\": 1 },\n"
                + "  \"steps\": [\n    " + string.Join(",\n    ", steps.ToArray()) + "\n  ]\n"
                + "}\n";
            File.WriteAllText(Path.Combine(dir, _lastFile), json, new UTF8Encoding(false));
            _outDir = dir;
            _lastSynced = TrySyncToRuntime(dir, _lastFile);
            return steps.Count;
        }

        /// <summary>如果保存到仓库源码的 scripts 目录，顺手复制一份到 bin\scripts（主程序只读那里）。</summary>
        private string TrySyncToRuntime(string dir, string fileName)
        {
            try
            {
                string binDir = Program.AppDir.TrimEnd('\\');
                string runtimeScripts = Path.Combine(binDir, "scripts");
                string repoRoot = Path.GetDirectoryName(binDir);
                if (string.IsNullOrEmpty(repoRoot)) return "";
                string repoScripts = Path.Combine(repoRoot, "scripts");

                string d = dir.TrimEnd('\\');
                if (d.Equals(runtimeScripts.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "";
                if (!d.StartsWith(repoScripts, StringComparison.OrdinalIgnoreCase)) return "";

                string rel = d.Substring(repoScripts.Length).TrimStart('\\');
                string destDir = Path.Combine(runtimeScripts, rel);
                Directory.CreateDirectory(destDir);
                string dest = Path.Combine(destDir, fileName);
                File.Copy(Path.Combine(dir, fileName), dest, true);
                LogLine("sync -> " + dest);
                return dest;
            }
            catch (Exception ex)
            {
                LogLine("sync failed: " + ex.Message);
                return "";
            }
        }

        private static string J(string v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            return v.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }

        private static void AddWait(List<string> steps, int ms)
        {
            if (ms < 30) return;
            if (ms > 3000) ms = 3000;
            steps.Add("{\"op\":\"wait\",\"ms\":" + ms + "}");
        }
    }

    /// <summary>
    /// 霓虹光晕窗口：透明分层窗口，贴在主窗口正下方，紫色辉光溢出到桌面。
    /// 与 MMAutopilot 的 GlowWindow 完全一致。
    /// </summary>
    public class GlowWindow : Window
    {
        public const int GlowPad = 48;

        public GlowWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowActivated = false;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            IsHitTestVisible = false;
            Topmost = false;

            var root = new Grid();

            var wide = new Border();
            wide.CornerRadius = new CornerRadius(3);
            wide.BorderThickness = new Thickness(5);
            wide.BorderBrush = new SolidColorBrush(Color.FromRgb(0x6D, 0x3B, 0xF5));
            wide.Margin = new Thickness(GlowPad);
            wide.Effect = new System.Windows.Media.Effects.BlurEffect
            {
                Radius = 30,
                RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality
            };
            root.Children.Add(wide);

            var halo = new Border();
            halo.CornerRadius = new CornerRadius(3);
            halo.BorderThickness = new Thickness(10);
            halo.BorderBrush = new SolidColorBrush(Color.FromRgb(0x8B, 0x5C, 0xF6));
            halo.Margin = new Thickness(GlowPad);
            halo.Opacity = 0.55;
            halo.Effect = new System.Windows.Media.Effects.BlurEffect
            {
                Radius = 46,
                RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality
            };
            root.Children.Add(halo);

            var core = new Border();
            core.CornerRadius = new CornerRadius(3);
            core.BorderThickness = new Thickness(2);
            core.BorderBrush = new SolidColorBrush(Color.FromRgb(0xA8, 0x8B, 0xFF));
            core.Margin = new Thickness(GlowPad);
            core.Effect = new System.Windows.Media.Effects.BlurEffect
            {
                Radius = 8,
                RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality
            };
            root.Children.Add(core);

            Content = root;
        }
    }
}
