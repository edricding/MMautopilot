using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Threading;
using System.Windows.Threading;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using SD = System.Drawing;
using SDI = System.Drawing.Imaging;

namespace HermesLite
{
    // =====================================================================
    //  入口
    // =====================================================================
    public static class Program
    {
        public static string ShotPath = null;
        public static bool DemoMode = false;
        public static string StartPage = "";
        public static string TokenOverride = null;            // --token=xxx：固定远程 API 令牌
        public static int CornerRadius = 0;   // 0 = 用 DWM 原生平滑圆角；>0 = 用区域裁剪，半径更大但有 1px 阶梯

        /// <summary>
        /// 把采集到的坐标写回脚本：按 tap 步骤的 desc 匹配目标 Key。
        /// scrollto 步骤写 x/y 与 tapX/tapY。
        /// </summary>
        public static int SaveCalibration(string scriptId, List<CalibTarget> targets)
        {
            string file = Path.Combine(ScriptStore.Dir, scriptId + ".mmap");
            if (!File.Exists(file)) return 0;
            string json = File.ReadAllText(file, Encoding.UTF8);
            var ser = new JavaScriptSerializer();
            var root = ser.Deserialize<Dictionary<string, object>>(json);
            if (root == null) return 0;

            object stepsObj;
            if (!root.TryGetValue("steps", out stepsObj)) return 0;
            List<object> steps = stepsObj as List<object>;
            if (steps == null) return 0;

            var map = new Dictionary<string, CalibTarget>();
            foreach (var t in targets) if (t.Done) map[t.Key] = t;

            int saved = 0;
            foreach (var so in steps)
            {
                var step = so as Dictionary<string, object>;
                if (step == null) continue;
                string op = step.ContainsKey("op") ? Convert.ToString(step["op"]) : "";
                string desc = step.ContainsKey("desc") ? Convert.ToString(step["desc"]) : "";

                string desc2 = step.ContainsKey("desc2") ? Convert.ToString(step["desc2"]) : "";

                CalibTarget hit;
                if (!map.TryGetValue(desc, out hit)) continue;

                if (op == "tap")
                {
                    step["x"] = hit.X;
                    step["y"] = hit.Y;
                    saved++;
                }
                else if (op == "scrollto")
                {
                    step["x"] = hit.X; step["y"] = hit.Y; saved++;
                    CalibTarget hit2;
                    if (desc2.Length > 0 && map.TryGetValue(desc2, out hit2))
                    { step["tapX"] = hit2.X; step["tapY"] = hit2.Y; }
                }
                else if (op == "scroll" || op == "tap")
                {
                    step["x"] = hit.X; step["y"] = hit.Y; saved++;
                }
            }

            var opt = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            File.WriteAllText(file, opt.Serialize(root), new UTF8Encoding(false));
            return saved;
        }

        public static void L(string m)
        {
            try
            {
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "boot.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + "  " + m + "\r\n");
            }
            catch { }
        }

    private static Mutex _singleInstance = null;
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindow(string cls, string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    /// <summary>只允许一个 MMAutopilot 实例；重复启动时把已有窗口叫到前面并退出。</summary>
    private static bool EnsureSingleInstance(string[] args)
    {
        // --shot 是命令行截图工具，可以和主程序同时跑
        for (int i = 0; i < args.Length; i++)
            if (args[i].StartsWith("--shot=")) return true;
        bool createdNew;
        _singleInstance = new Mutex(true, "Local\\MMAutopilot.SingleInstance", out createdNew);
        if (createdNew) return true;
        try
        {
            if (_singleInstance.WaitOne(0)) return true;   // 上一个进程异常退出留下的锁，已接管
        }
        catch (AbandonedMutexException) { return true; }
        IntPtr hwnd = FindWindow(null, "MMAutopilot");
        if (hwnd != IntPtr.Zero)
        {
            ShowWindow(hwnd, 9);          // SW_RESTORE
            SetForegroundWindow(hwnd);
        }
        else
        {
            System.Windows.MessageBox.Show("MMAutopilot 已经在运行了。", "MMAutopilot",
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        }
        return false;
    }
    [STAThread]
        public static void Main(string[] args)
        {
            L("main start");
            if (!EnsureSingleInstance(args)) { L("another instance is running, exit"); return; }
            try { W32.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith("--shot=")) ShotPath = args[i].Substring(7);
                if (args[i] == "--demo") DemoMode = true;
                if (args[i].StartsWith("--page=")) StartPage = args[i].Substring(7);
                if (args[i].StartsWith("--token=")) TokenOverride = args[i].Substring(8);
                if (args[i].StartsWith("--radius=")) { int r; if (int.TryParse(args[i].Substring(9), out r) && r > 0) CornerRadius = r; }
            }
            try
            {
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    L("UNHANDLED " + e.ExceptionObject);
                };
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    L("DISPATCHER " + e.Exception);
                    e.Handled = true;
                };
                app.Run(new MainWindow());
            }
            catch (Exception ex) { L("FATAL " + ex); }
        }
    }

    // =====================================================================
    //  主窗口：无边框 + 圆角 + 1px 紫色描边，内容全部交给 WebView2
    // =====================================================================
    public class MainWindow : Window
    {
        private WebView2 _web;
        private Bridge _bridge;
        private GlowWindow _glow;

        public static string AppDir
        {
            get { return Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location); }
        }

        public MainWindow()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            MinWidth = 1040;
            MinHeight = 720;
            Width = 1260;
            Height = 880;
            Title = "MMAutopilot";
            Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF5, 0xFC));
            try
            {
                string ico = Path.Combine(AppDir, "app.ico");
                if (File.Exists(ico)) Icon = BitmapFrame.Create(new Uri(ico, UriKind.Absolute));
            }
            catch { }

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.ResizeBorderThickness = new Thickness(6);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.CornerRadius = new CornerRadius(0);
            chrome.UseAeroCaptionButtons = false;
            WindowChrome.SetWindowChrome(this, chrome);

            _web = new WebView2();
            Content = _web;

            Loaded += OnLoaded;
            if (Program.CornerRadius > 0) SizeChanged += delegate { ApplyRoundRegion(); };
        }

        /// <summary>把窗口裁成圆角：区域外的像素真正透明（能看到桌面）。</summary>
        public void ApplyRoundRegion()
        {
            try
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                if (h == IntPtr.Zero) return;
                int w = (int)Math.Round(ActualWidth);
                int ht = (int)Math.Round(ActualHeight);
                if (w <= 0 || ht <= 0) return;
                int r = Program.CornerRadius;               // 圆角半径（像素）
                IntPtr rgn = W32.CreateRoundRectRgn(0, 0, w + 1, ht + 1, r * 2, r * 2);
                W32.SetWindowRgn(h, rgn, true);
            }
            catch { }
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            ApplyFrameStyle();

            // 霓虹光晕：独立透明层，贴在主窗口正下方
            _glow = new GlowWindow();
            _glow.Show();
            SyncGlow();
            LocationChanged += delegate { SyncGlow(); };
            SizeChanged += delegate { SyncGlow(); };
            StateChanged += delegate { SyncGlow(); };
            Activated += delegate { BringGlowBehind(); };

            try
            {
                string udf = Path.Combine(AppDir, "webview-profile");
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, udf, null);
                await _web.EnsureCoreWebView2Async(env);

                CoreWebView2 core = _web.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDevToolsEnabled = true;
                core.Settings.IsZoomControlEnabled = false;

                string ui = Path.Combine(AppDir, "ui", "index.html");
                core.WebMessageReceived += OnWebMessage;

                _bridge = new Bridge(this, core);
                try { _bridge.InitHotkeys(new System.Windows.Interop.WindowInteropHelper(this).Handle); }
                catch (Exception hkEx) { Program.L("hotkey init failed: " + hkEx.Message); }
                core.NavigationCompleted += OnNavigationCompleted;
        int port = _bridge != null ? _bridge.ApiPort : 0;
                Program.L("navigate: port=" + port + " ui=" + ui);
                if (port > 0)
                    core.Navigate("http://127.0.0.1:" + port + "/ui/index.html");
                else
                    core.Navigate(new Uri(ui).AbsoluteUri);
            }
            catch (Exception ex)
            {
                Program.L("webview init failed: " + ex);
                MessageBox.Show("WebView2 初始化失败：\n" + ex.Message, "玛奇M Autopilot");
            }
        }

        /// <summary>DWM 圆角 + 1px 描边（Win11）。</summary>
        private void ApplyFrameStyle()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;            try
            {
                int pref = 1;                                  // DWMWCP_DONOTROUND：直角
                W32.DwmSetWindowAttribute(h, 33, ref pref, 4);
            }
            catch { }
            try
            {
                int border = unchecked((int)0x00EFE7FA);    // ABGR：浅紫描边
                W32.DwmSetWindowAttribute(h, 34, ref border, 4);
            }
            catch { }
        }

        private async void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (!e.IsSuccess) return;
            if (!string.IsNullOrEmpty(Program.StartPage))
            {
                string js = "activatePage('" + Program.StartPage + "')";
                try { await _web.CoreWebView2.ExecuteScriptAsync(js); } catch { }
                if (Program.CornerRadius > 0)
                {
                    string css = "document.documentElement.style.setProperty('--r-win','" + Program.CornerRadius + "px')";
                    try { await _web.CoreWebView2.ExecuteScriptAsync(css); } catch { }
                }
                if (Program.DemoMode)
                {
                    try { await _web.CoreWebView2.ExecuteScriptAsync("selectScripts(['dungeon','mine','fishing'])"); } catch { }
                }
            }
            if (Program.ShotPath == null) return;
            await System.Threading.Tasks.Task.Delay(1800);
            try
            {
                using (FileStream fs = File.Create(Program.ShotPath))
                    await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                Program.L("shot saved " + Program.ShotPath);
            }
            catch (Exception ex) { Program.L("shot failed " + ex.Message); }
            Close();
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)        {
            string msg;
            try { msg = e.TryGetWebMessageAsString(); }
            catch { return; }
            if (string.IsNullOrEmpty(msg)) return;
            if (_bridge != null) _bridge.Handle(msg);
        }

        /// <summary>标题栏拖拽：交给系统非客户区移动，比 DragMove 稳。</summary>
        public void StartWindowDrag()
        {
            try
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                W32.ReleaseCapture();
                W32.SendMessage(h, 0xA1, new IntPtr(2), IntPtr.Zero);
            }
            catch { }
        }

        public void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        // ---------------- 霓虹光晕 ----------------
        private void SyncGlow()
        {
            if (_glow == null) return;
            if (WindowState == WindowState.Minimized || WindowState == WindowState.Maximized)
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

        /// <summary>把光晕窗口压到主窗口下面（z 序）。</summary>
        private void BringGlowBehind()
        {
            if (_glow == null || !_glow.IsVisible) return;
            try
            {
                IntPtr main = new WindowInteropHelper(this).Handle;
                IntPtr glow = new WindowInteropHelper(_glow).Handle;
                if (main == IntPtr.Zero || glow == IntPtr.Zero) return;
                W32.SetWindowPos(glow, main, 0, 0, 0, 0, W32.SWP_NOMOVE | W32.SWP_NOSIZE | 0x0010);
            }
            catch { }
        }
    }

    // =====================================================================
    //  霓虹光晕窗口：一个透明的分层窗口，贴在主窗口正下方，辉光溢出到桌面
    // =====================================================================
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

            Grid root = new Grid();
            root.Margin = new Thickness(0);

            Border wide = new Border();
            wide.CornerRadius = new CornerRadius(3);
            wide.BorderThickness = new Thickness(5);
            wide.BorderBrush = new SolidColorBrush(Color.FromRgb(0x6D, 0x3B, 0xF5));
            wide.Margin = new Thickness(GlowPad);
            wide.Opacity = 1.0;
            wide.Effect = new System.Windows.Media.Effects.BlurEffect
            {
                Radius = 30,
                RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality
            };
            root.Children.Add(wide);

            Border halo = new Border();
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

            Border core = new Border();
            core.CornerRadius = new CornerRadius(3);
            core.BorderThickness = new Thickness(2);
            core.BorderBrush = new SolidColorBrush(Color.FromRgb(0xA8, 0x8B, 0xFF));
            core.Margin = new Thickness(GlowPad);
            core.Opacity = 1.0;
            core.Effect = new System.Windows.Media.Effects.BlurEffect
            {
                Radius = 8,
                RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality
            };
            root.Children.Add(core);

            Content = root;

            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                int ex = W32.GetWindowLong(h, W32.GWL_EXSTYLE);
                W32.SetWindowLong(h, W32.GWL_EXSTYLE, ex | 0x00000020 | 0x08000000 | 0x00000080);
            };
        }
    }

    // =====================================================================
    //  JS ⇄ C# 桥：一个后端，两套前端（网页 UI + 远程 HTTP API）
    // =====================================================================
    public class Bridge
    {
        private readonly MainWindow _win;
        private IntPtr _hotkeyHwnd = IntPtr.Zero;
        private bool _cursorClipped;
        private bool _clipErrLogged;
        private System.Windows.Threading.DispatcherTimer _clipTimer;
        private readonly CoreWebView2 _core;
        private readonly List<WindowInfo> _windows = new List<WindowInfo>();
        private readonly List<string> _events = new List<string>();

        // ---- 远程控制（Cardputer 等小设备）----
        private readonly List<string> _rcLines = new List<string>();   // "seq|HH:mm:ss|msg"
        private long _rcSeq;
        private readonly System.Threading.ManualResetEventSlim _rcSignal = new System.Threading.ManualResetEventSlim(false);
        private bool _rcEnded;
        private string _rcEndSummary = "";
        private string _rcLastLine = "";
        private string _notifyUrl = "";
        private ScriptRunner.State _rcPrevState = ScriptRunner.State.Idle;
        private DateTime _rcRunStart = DateTime.MinValue;

        private WindowInfo _bound;
        private ScreenSig _baseline;
        private AutopilotEngine _engine;
        private bool _docked;
        private System.Windows.Threading.DispatcherTimer _dockTimer;
        private System.Windows.Rect _dockPrevBounds;
        private System.Windows.WindowState _dockPrevState;
        private ScriptRunner _runner;
        private ApiServer _api;
        private DispatcherTimer _previewTimer;
        private DispatcherTimer _tickTimer;

        private string _loginState = "unknown";
        private double _loginScore;
        private string _lastLog = "就绪";
        private List<ScriptInfo> _scripts = new List<ScriptInfo>();
        private List<string> _queue = new List<string>();
        private int _queuePos = -1;
        private int _qLoops = 0, _qGap = -1, _qRetry = -1;
        private string _qOrder = "seq";
        private bool _queueStopped;
        private DispatcherTimer _queueTimer;
        private HudInfo _hud = new HudInfo();
        private DateTime _hudAt = DateTime.MinValue;
        private long _scriptSig = -1;
        private int _tickCount;
        private volatile bool _heavyRunning;
        private volatile bool _verified;     // 本次校验是否完全通过
        private volatile bool _busy;
        private volatile string _busyLabel = "";
        private volatile string _verifyState = "idle";   // idle / running / ok / fail
        private volatile string _verifyMsg = "";
        private bool _scanning;

        public Bridge(MainWindow win, CoreWebView2 core)
        {
            _win = win;
            _core = core;

            _runner = new ScriptRunner();
            _runner.Logged += delegate(string m) { Log(m); };
            _runner.Asked += delegate(AskRequest req) { OnUi(delegate { PushAsk(req); }); };
            _runner.Changed += delegate { OnUi(delegate { PushStatus(); MaybeAdvanceQueue(); }); };
            _clipTimer = new System.Windows.Threading.DispatcherTimer();
            _clipTimer.Interval = TimeSpan.FromMilliseconds(250);
            _clipTimer.Tick += delegate { SyncCursorClip(); };
            _clipTimer.Start();
            _win.Closed += delegate { ReleaseCursorClip(); };

            _engine = new AutopilotEngine(_win.Dispatcher);
            _engine.Changed += delegate(EngineStatus s) { PushStatus(); };
            _engine.Logged += delegate(string m) { Log(m); };

            _tickTimer = new DispatcherTimer();
            _tickTimer.Interval = TimeSpan.FromSeconds(1);
            _tickTimer.Tick += delegate
            {
                _tickCount++;
                if (_tickCount % 8 == 0)                 // 每 16 秒才检查一次脚本目录
                {
                    long sig = ScriptStore.Signature();
                    if (sig != _scriptSig) LoadScripts();
                }
                PushStatus();
            };
            _tickTimer.Start();

            StartApi();
            LoadScripts();
            Log("就绪");
            Scan();    // 启动只扫描一次
        }

        // ---------------- JS 指令 ----------------
        public void Handle(string msg)
        {
            try
            {
                int sep = msg.IndexOf(':');
                string cmd = sep < 0 ? msg : msg.Substring(0, sep);
                string arg = sep < 0 ? "" : msg.Substring(sep + 1);

                switch (cmd)
                {
                    case "scan": Scan(); break;
                    case "bind": BindIndex(arg); break;
                    case "auto": AutoBind(); break;
                    case "dock": if (arg == "on") EnterDock(); else ExitDock(); break;
                    case "log": InjectJs("setLogPanel(" + (arg == "off" ? "false" : "true") + ")"); break;
                    case "quit": try { _win.Close(); } catch { } break;
                    case "pkt":
                        if (arg == "off") { PacketSniffer.Stop(); }
                        else
                        {
                            string dump = Path.Combine(MainWindow.AppDir, "packet-dump.txt");
                            if (PacketSniffer.Start(dump)) Log("抓包中，数据写入 " + dump);
                        }
                        break;
                    case "verify": RunHeavy("校验", delegate { FullVerify(); }); break;
                    case "calibrate": RunHeavy("校验", delegate { FullVerify(); }); break;
                    case "iclick": InterceptionClickAt(arg); break;
                    case "click": ClickAt(arg); break;
                    case "rclick": RealClickAt(arg); break;
                    case "sclick": SendInputClickAt(arg); break;
                    case "esc": if (_bound != null) { EnsureForeground(_bound.Handle); System.Threading.Thread.Sleep(120); Input.RealKeyEx(0x1B); } break;
                    case "readhud": RunHeavy("读取信息", delegate { ReadHud(true); }); break;
                    case "panel": RunHeavy("校验", delegate { FullVerify(); }); break;
                    case "readpanel": RunHeavy("校验", delegate { FullVerify(); }); break;
                    case "detect": CheckLogin(); break;
                    case "locate": Locate(); break;
                    case "top": ToggleTopmost(); break;
                    case "start": StartEngine(arg); break;
                    case "queue": StartEngine("queue:" + arg); break;
                    case "pause": PauseScript(); break;
                    case "resume": PauseScript(); break;
                    case "stop": StopScript(); break;
                    case "askok": { int ix = 0; int.TryParse(arg, out ix); _runner.AnswerAsk(ix); break; }
                    case "askcancel": _runner.CancelAsk(); break;
                    case "eval": InjectJs(arg); break;
                    case "capture": CaptureRegion(arg); break;
                    case "key": PressKeyTest(arg); break;
                    case "clipdbg": ClipDebug(); break;
                    case "probe": ProbeTemplate(arg); break;
                    case "evalr": EvalLogged(arg); break;
                    case "jserr": Log("JS 错误：" + arg); break;
                    case "status": PushStatus(); break;
                    case "import": ImportScripts(); break;
                    case "folder": ScriptStore.OpenFolder(); Log("已打开脚本库文件夹"); break;
                    case "rescan": LoadScripts(); PushStatus(); Log("脚本库已刷新：" + _scripts.Count + " 个脚本"); break;
                    case "drag": _win.StartWindowDrag(); break;
                    case "max": _win.ToggleMaximize(); break;
                    case "min": _win.WindowState = WindowState.Minimized; break;
                    case "close": _win.Close(); break;
                    default: Log("未知指令 " + cmd); break;
                }
            }
            catch (Exception ex) { Log("指令失败 " + ex.Message); }
        }

        // ---------------- 窗口扫描 ----------------
        private void Scan()
        {
            _scanning = true;
            PushStatus();
            DispatcherTimer t = new DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(180);
            t.Tick += delegate
            {
                t.Stop();
                _windows.Clear();
                List<WindowInfo> found = Scanner.Scan(System.Diagnostics.Process.GetCurrentProcess().Id);
                for (int i = 0; i < found.Count; i++) _windows.Add(found[i]);
                _scanning = false;
                Log(found.Count == 0 ? "未发现可接入窗口" : ("扫描到 " + found.Count + " 个窗口"));
                PushStatus();
                if (Program.DemoMode && _windows.Count > 0) Bind(_windows[0]);
                // 全手动：不再自动绑定/自动校验
            };
            t.Start();
        }

        /// <summary>
        /// 全自动接入：发现游戏窗口 → 自动绑定 → 自动校准 → 自动检测 → 读角色信息。
        /// 全程不需要用户点任何按钮。
        /// </summary>
        private bool _autoDone = false;

        private void AutoPipeline()
        {
            if (_autoDone || _bound != null) return;

            WindowInfo game = null;
            for (int i = 0; i < _windows.Count; i++)
                if (_windows[i].Rank == 0) { game = _windows[i]; break; }
            if (game == null) return;

            _autoDone = true;
            Log("检测到游戏窗口：" + game.Title + "，自动接入");
            try { Bind(game); }
            catch (Exception ex) { Log("绑定异常：" + ex.Message); }

            // 按流程：绑定后立刻做一次自动校验
            try
            {
                Log("已接入游戏窗口，开始自动校验…");
                _busy = true;
                _busyLabel = "校验";
                PushStatus();
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { FullVerify(); }
                    catch (Exception ex) { Log("自动校验失败：" + ex.Message); }
                    finally
                    {
                        _busy = false;
                        _busyLabel = "";
                        OnUi(delegate { PushStatus(); });
                    }
                });
            }
            catch (Exception ex) { Log("启动自动校验失败：" + ex.Message); }
        }

        /// <summary>启动后如果没见过游戏窗口，每 4 秒重扫一次，最多 15 次。</summary>
        private void StartAutoRetry()
        {
            int tries = 0;
            DispatcherTimer rt = new DispatcherTimer();
            rt.Interval = TimeSpan.FromMilliseconds(1200);
            rt.Tick += delegate
            {
                tries++;
                if (_autoDone || _bound != null || tries > 40) { rt.Stop(); return; }
                if (!_scanning) Scan();
            };
            rt.Start();
        }

        private void BindIndex(string arg)
        {
            int idx;
            if (!int.TryParse(arg, out idx)) return;
            if (idx < 0 || idx >= _windows.Count) return;
            Bind(_windows[idx]);
        }

        private void AutoBind()
        {
            for (int i = 0; i < _windows.Count; i++)
            {
                if (_windows[i].Rank == 0) { Bind(_windows[i]); return; }
            }
            if (_windows.Count > 0) Bind(_windows[0]);
        }

        private void Bind(WindowInfo wi)
        {
            _bound = wi;
            try
            {
                W32.RECT crb;
                if (W32.GetClientRect(wi.Handle, out crb))
                {
                    int cw = crb.Right - crb.Left, ch = crb.Bottom - crb.Top;
                    if (cw > 100 && ch > 100) { wi.Width = cw; wi.Height = ch; }
                }
            }
            catch { }
            _verified = false;
            _loginState = _baseline != null ? _loginState : "unknown";
            Log("已绑定 " + wi.Title);

            // 预览放到后台抓，避免绑定瞬间卡住界面
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { PushPreview(); } catch { }
            });
            PushStatus();
            // 注意：这里不做 ReadHud —— 读信息交给校验流程（在后台线程）

            if (Program.DemoMode)
            {
                _engine.Start("dungeon-farm");
                _engine.DemoSeed(42, 312, 5);
            }
        }

        private void PushPreview()
        {
            if (_bound == null) return;
            if (!W32.IsWindow(_bound.Handle))
            {
                if (_previewTimer != null) _previewTimer.Stop();
                _bound = null;
                Log("目标窗口已关闭");
                PushStatus();
                return;
            }

            SD.Bitmap bmp = Cap.Capture(_bound.Handle, 560);
            if (bmp == null) return;
            try
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, SDI.ImageFormat.Png);
                    string b64 = Convert.ToBase64String(ms.ToArray());
                    Post("{\"t\":\"preview\",\"img\":\"data:image/png;base64," + b64 + "\"}");
                }
            }
            finally { bmp.Dispose(); }
        }

        /// <summary>给 HTTP /api/preview 用：把绑定窗口截成 PNG 字节。</summary>
        private byte[] PreviewPng()
        {
            if (_bound == null) return null;
            SD.Bitmap bmp = Cap.Capture(_bound.Handle, 0);
            if (bmp == null) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, SDI.ImageFormat.Png);
                    return ms.ToArray();
                }
            }
            finally { bmp.Dispose(); }
        }

        /// <summary>确保游戏窗口在前台；抢不到返回 false（这时绝不能发真实鼠标点击）。</summary>
        private bool EnsureForeground(IntPtr h)
        {
            try
            {
                if (W32.GetForegroundWindow() == h) return true;
                ForceForeground(h);
                if (W32.GetForegroundWindow() == h) return true;

                W32.SwitchToThisWindow(h, true);
                Thread.Sleep(200);
                if (W32.GetForegroundWindow() == h) return true;

                W32.SetForegroundWindow(h);
                Thread.Sleep(200);
                return W32.GetForegroundWindow() == h;
            }
            catch { return false; }
        }

        /// <summary>
        /// 真正把窗口切到前台。直接 SetForegroundWindow 会被系统忽略，
        /// 这里临时 attach 到前台窗口的输入线程再切。
        /// </summary>
        private void ForceForeground(IntPtr h)
        {
            try
            {
                if (W32.IsIconic(h)) W32.ShowWindow(h, 9);
                IntPtr fg = W32.GetForegroundWindow();
                if (fg == h) return;

                uint fgThread = 0;
                if (fg != IntPtr.Zero)
                {
                    uint pid;
                    fgThread = W32.GetWindowThreadProcessId(fg, out pid);
                }
                uint me = W32.GetCurrentThreadId();

                bool attached = fgThread != 0 && W32.AttachThreadInput(fgThread, me, true);
                W32.BringWindowToTop(h);
                W32.SetForegroundWindow(h);
                // 注意：绝对不要用 HWND_TOPMOST 去顶窗口，一旦没恢复回来
                // 游戏就会一直压在本程序上面（表现为拖不动、点不到关闭）
                if (attached) W32.AttachThreadInput(fgThread, me, false);
                Thread.Sleep(250);
            }
            catch { }
        }

        /// <summary>当前画面是不是「持有的貨幣」面板（用一次小范围 OCR 判断标题）。</summary>
        private bool LooksLikeCurrencyPanel(SD.Bitmap bmp)
        {
            if (bmp == null) return false;
            try
            {
                var area = new System.Drawing.Rectangle(0, 0, bmp.Width, (int)(bmp.Height * 0.18));
                var ws = Ocr.ReadWords(bmp, area, 1, false);
                for (int i = 0; i < ws.Count; i++)
                {
                    string t = ws[i].Text ?? "";
                    if (t.IndexOf("貨幣") >= 0 || t.IndexOf("持有") >= 0 || t.IndexOf("金幣") >= 0)
                        return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>本程序自己的窗口句柄（验证结束后把焦点还回来）。</summary>
        private IntPtr AppHwnd
        {
            get
            {
                try { return new System.Windows.Interop.WindowInteropHelper(_win).Handle; }
                catch { return IntPtr.Zero; }
            }
        }

        // ---------------- 校验流程（主界面 → 点金币图标 → 读面板 → ESC） ----------------
        /// <summary>
        /// 一次完整校验：
        ///   1. 必须在主界面（能识别到 HUD 上的金币图标）
        ///   2. 点金币图标打开「持有的貨幣」面板
        ///   3. 面板里读到 金幣/銀幣/魔族貢品
        ///   4. 读到之后才 ESC 回主界面
        /// 任何一步失败 → 本次校验失败，返回 false（绝不乱按 ESC）。
        /// </summary>
        private bool FullVerify()
        {
            _verifyState = "running";
            _verifyMsg = "";
            PushStatus();
            bool ok = false;
            try
            {
                ok = FullVerifyCore();
                _verifyState = ok ? "ok" : "fail";
                _verifyMsg = ok ? "" : (_verifyMsg.Length > 0 ? _verifyMsg : "数据读取失败，请重新点击校验");
                return ok;
            }
            finally
            {
                // 验证期间游戏被切到前台会盖住本程序，结束后把焦点还回来
                IntPtr self = AppHwnd;
                if (self != IntPtr.Zero) { ForceForeground(self); }
            }
        }

        private bool FullVerifyCore()
        {
            if (_bound == null) { Log("校验失败：未绑定窗口"); return false; }
            DateTime t0 = DateTime.Now;

            // ---- 0) 保证处于主界面：找不到金币图标就先 ESC（关掉残留面板）再重试一次 ----
            {
                bool mainScreen = false;
                for (int t = 0; t < 2; t++)
                {
                    SD.Bitmap pre = Cap.Capture(_bound.Handle, 0);
                    double ps;
                    System.Drawing.Point? pi = null;
                    if (pre != null)
                    {
                        try { pi = HudReader.FindGoldIcon(pre, out ps); }
                        finally { pre.Dispose(); }
                    }
                    if (pi.HasValue) { mainScreen = true; break; }
                    Log("未检测到主界面，按 ESC 归位（" + (t + 1) + "）");
                    Input.RealEsc();
                    Thread.Sleep(700);
                }
                if (!mainScreen) { _verifyMsg = "未检测到游戏主界面（可能不在游戏内）"; Log("校验失败：" + _verifyMsg); return false; }
            }

            // ---- 1) 主界面判断 + 定位金币图标（模板匹配，不走 OCR）----
            SD.Bitmap bmp = Cap.Capture(_bound.Handle, 0);
            if (bmp == null) { Log("校验失败：截图失败"); return false; }

            double score;
            System.Drawing.Point? icon;
            try { icon = HudReader.FindGoldIcon(bmp, out score); }
            finally { bmp.Dispose(); }

            if (icon == null)
            {
                // 可能停在货币面板里（上次校验没关掉）→ 检测到面板就按 ESC 恢复
                if (LooksLikeCurrencyPanel(bmp))
                {
                    Input.RealEsc();
                    Thread.Sleep(600);
                    _verifyMsg = "检测到货币面板未关闭，已按 ESC 关闭，请重新点击校验";
                    Log(_verifyMsg);
                }
                else
                {
                    _verifyMsg = "未检测到游戏主界面，请确认游戏在前台且已进入游戏";
                    Log("校验失败：" + _verifyMsg);
                }
                return false;
            }

            // 截图坐标 → 客户区坐标
            int bx = 8, by = 31;
            W32.RECT wr, cr;
            if (W32.GetWindowRect(_bound.Handle, out wr) && W32.GetClientRect(_bound.Handle, out cr))
            {
                int outerW = wr.Right - wr.Left, outerH = wr.Bottom - wr.Top;
                int clientW = cr.Right - cr.Left, clientH = cr.Bottom - cr.Top;
                bx = Math.Max(0, (outerW - clientW) / 2);
                by = Math.Max(0, outerH - clientH - bx);
            }
            int cx = icon.Value.X - bx;
            int cy = icon.Value.Y - by;

            // ---- 2/3) 点金币图标 → 读面板；没打开就重新点（最多 3 次）----
            PanelReader.Result pr = new PanelReader.Result();
            for (int attempt = 0; attempt < 3 && !pr.Ok; attempt++)
            {
                EnsureForeground(_bound.Handle);
                Thread.Sleep(150);
                bool clicked = false;
                if (InterceptionInput.Available) clicked = InterceptionInput.Click(_bound.Handle, cx, cy);
                if (!clicked) { Log("校验失败：驱动级点击不可用"); return false; }
                if (attempt == 0) Log("点击金币图标 " + cx + "," + cy);
                else Log("面板没有打开，重新点击金币图标（第 " + (attempt + 1) + " 次）");
                Thread.Sleep(1100);                      // 面板动画

                for (int readTry = 0; readTry < 2 && !pr.Ok; readTry++)
                {
                    SD.Bitmap pb = Cap.Capture(_bound.Handle, 0);
                    if (pb == null) { Thread.Sleep(250); continue; }
                    try { pr = PanelReader.Read(pb); }
                    finally { pb.Dispose(); }
                    Program.L("panel debug: " + pr.Debug);
                    if (!pr.Ok) Thread.Sleep(250);
                }
            }

            if (!pr.Ok)
            {
                _verifyMsg = "货币面板没有打开或读取失败";
                Log("校验失败：" + _verifyMsg);
                return false;                        // 不按 ESC
            }


            // ---- 4) 读到了 → ESC 回主界面 ----
            Input.RealEsc();
            Thread.Sleep(450);

            // ---- 5) 名字/等级：只 OCR 一次左上角小块 ----
            SD.Bitmap hb = Cap.Capture(_bound.Handle, 0);
            if (hb != null)
            {
                try
                {
                    string nm = _hud.Name;
                    int lv = _hud.Level;
                    HudReader.ReadNameLevel(hb, ref nm, ref lv);
                    bool bad = string.IsNullOrEmpty(nm) || nm.IndexOf("貨幣") >= 0 || nm.IndexOf("金幣") >= 0 ||
                               nm.IndexOf("銀幣") >= 0 || nm.IndexOf("魔") >= 0 || nm.IndexOf("持有") >= 0;
                    if (!bad) _hud.Name = nm;
                    if (lv > 0) _hud.Level = lv;
                }
                finally { hb.Dispose(); }
            }

            if (pr.Gold >= 0) _hud.Gold = pr.Gold;
            if (pr.Silver >= 0) { _hud.Silver = pr.Silver; _hud.SilverCap = pr.SilverCap; }
            if (pr.Tribute >= 0) { _hud.Tribute = pr.Tribute; _hud.TributeCap = pr.TributeCap; }
            _hud.Ok = true;
            _hudAt = DateTime.Now;

            // 按约定：金币/银币/魔族贡品 三个都必须拿到，缺一个就算本次校验失败
            if (_hud.Gold < 0 || _hud.Silver < 0 || _hud.Tribute < 0)
            {
                _verified = false;
                _verifyMsg = "数据读取失败（数值不全），请重新点击校验";
                Log("校验失败：数值不全（金币 " + _hud.Gold + " · 银币 " + _hud.Silver +
                    " · 魔族贡品 " + _hud.Tribute + "）");
                return false;
            }
            _verified = true;
            _loginState = "in_game";
            _loginScore = 1.0;

            Log("校验通过（" + (int)(DateTime.Now - t0).TotalMilliseconds + "ms）：" +
                (_hud.Name.Length > 0 ? _hud.Name : "角色") +
                ( _hud.Level > 0 ? (" Lv." + _hud.Level) : "") +
                " · 金币 " + _hud.Gold + " · 银币 " + _hud.Silver + "/" + _hud.SilverCap +
                " · 魔族贡品 " + _hud.Tribute + "/" + _hud.TributeCap);
            return true;
        }

        // ---------------- 点击 / 按键 ----------------
        /// <summary>arg 形如 "640,520"（窗口客户区坐标）</summary>
        private void ClickAt(string arg)
        {
            if (_bound == null) { Log("请先绑定窗口"); return; }
            int x, y;
            if (!ParseXY(arg, out x, out y)) { Log("坐标格式应为 x,y"); return; }
            try { W32.SetForegroundWindow(_bound.Handle); Thread.Sleep(120); } catch { }
            // Unity 类游戏忽略 PostMessage，优先用驱动级点击
            if (InterceptionInput.Available && InterceptionInput.Click(_bound.Handle, x, y)) { Log("点击 " + x + "," + y); return; }
            Input.RealClick(_bound.Handle, x, y);
        }

        private void InterceptionClickAt(string arg)
        {
            if (_bound == null) { Log("请先绑定窗口"); return; }
            int x, y;
            if (!ParseXY(arg, out x, out y)) { Log("坐标格式应为 x,y"); return; }
            // 驱动级点击是硬件事件：点在哪个窗口上就作用在哪个窗口，不要求提前切前台
            if (!EnsureForeground(_bound.Handle)) Log("（窗口未在前台，仍尝试驱动级点击）");
            if (!InterceptionInput.Click(_bound.Handle, x, y)) { Log("驱动级点击不可用（驱动没装？）"); return; }
            Log("驱动级点击 " + x + "," + y);
        }

        private void SendInputClickAt(string arg)
        {
            if (_bound == null) { Log("请先绑定窗口"); return; }
            int x, y;
            if (!ParseXY(arg, out x, out y)) { Log("坐标格式应为 x,y"); return; }
            if (!EnsureForeground(_bound.Handle)) { Log("窗口不在前台，取消点击"); return; }
            Input.SendInputClick(_bound.Handle, x, y);
        }

        private void RealClickAt(string arg)
        {
            if (_bound == null) { Log("请先绑定窗口"); return; }
            int x, y;
            if (!ParseXY(arg, out x, out y)) { Log("坐标格式应为 x,y"); return; }
            try { W32.SetForegroundWindow(_bound.Handle); Thread.Sleep(150); } catch { }
            Input.RealClick(_bound.Handle, x, y);
        }

        private static bool ParseXY(string arg, out int x, out int y)
        {
            x = y = -1;
            if (string.IsNullOrEmpty(arg)) return false;
            string[] p = arg.Split(',');
            if (p.Length != 2) return false;
            return int.TryParse(p[0].Trim(), out x) && int.TryParse(p[1].Trim(), out y);
        }

        // ---------------- HUD 读取（角色 / 货币 / 是否在游戏界面） ----------------
        private void ReadHud(bool manual)
        {
            if (_bound == null) { if (manual) Log("请先绑定窗口"); return; }
            // 不抢游戏的前台：抢焦点会把游戏顶到本程序上面，用户就点不到窗口了。
            // PrintWindow 一般能拿到窗口自己的画面；确实拿不到时再单独处理。
            SD.Bitmap bmp = Cap.Capture(_bound.Handle, 0);
            if (bmp == null) { if (manual) Log("读取失败：无法截取画面"); return; }
            try
            {
                _hud = HudReader.Read(bmp);
                Program.L("hud raw: " + _hud.Raw);

                _hudAt = DateTime.Now;
                if (manual)
                {
                    if (_hud.Ok)
                        Log("已读取 " + (_hud.Name.Length > 0 ? _hud.Name : "角色") +
                            ( _hud.Level > 0 ? (" Lv." + _hud.Level) : "") +
                            " · 金币 " + _hud.Gold + " · 银币 " + _hud.Silver + "/" + _hud.SilverCap + " · 魔族贡品 " + _hud.Tribute + "/" + _hud.TributeCap);
                    else
                        Log("未读到 HUD · 可能不在游戏主界面（设置/背包/过场）");
                }
            }
            finally { bmp.Dispose(); }
            PushStatus();
        }

        // ---------------- 登录检测 ----------------
        /// <summary>
        /// 把游戏窗口统一成 1600x1200 的「视窗模式」。
        /// 这样 HUD 位置、按钮坐标在所有用户机器上都是同一套，脚本更好写。
        /// </summary>
        private void NormalizeGameWindow()
        {
            if (_bound == null) return;
            try
            {
                IntPtr h = _bound.Handle;
                if (W32.IsIconic(h)) W32.ShowWindow(h, 9);          // 最小化 → 还原

                int style = W32.GetWindowLong(h, W32.GWL_STYLE);
                int exStyle = W32.GetWindowLong(h, W32.GWL_EXSTYLE2);

                // 全屏（WS_POPUP 或没有标题栏）→ 改成带边框的视窗模式
                bool needStyle = (style & W32.WS_POPUP) != 0 || (style & W32.WS_CAPTION) == 0;
                if (needStyle)
                {
                    int s = style;
                    s &= ~W32.WS_POPUP;
                    s |= W32.WS_CAPTION | W32.WS_SYSMENU | W32.WS_THICKFRAME | W32.WS_MINIMIZEBOX | W32.WS_MAXIMIZEBOX;
                    W32.SetWindowLong(h, W32.GWL_STYLE, s);
                    style = s;
                    Log("已把游戏切到视窗模式");
                }

                // 目标客户区 1600x1200 → 换算成带边框的窗口尺寸
                W32.RECT rc = new W32.RECT();
                rc.Right = 1600; rc.Bottom = 1200;
                W32.AdjustWindowRectEx(ref rc, style, false, exStyle);
                int outerW = rc.Right - rc.Left;
                int outerH = rc.Bottom - rc.Top;

                W32.RECT wr;
                W32.GetWindowRect(h, out wr);
                W32.SetWindowPos(h, IntPtr.Zero, wr.Left, wr.Top, outerW, outerH, 0x0004 | 0x0010 | 0x0020);
                System.Threading.Thread.Sleep(700);

                W32.RECT cr;
                bool ok = W32.GetClientRect(h, out cr) &&
                          Math.Abs((cr.Right - cr.Left) - 1600) <= 8 &&
                          Math.Abs((cr.Bottom - cr.Top) - 1200) <= 8;

                if (!ok)
                {
                    // 再试一次：直接 MoveWindow（有些 Unity 窗口忽略 SetWindowPos 的尺寸）
                    W32.MoveWindow(h, wr.Left, wr.Top, outerW, outerH, true);
                    System.Threading.Thread.Sleep(600);
                    ok = W32.GetClientRect(h, out cr) &&
                         Math.Abs((cr.Right - cr.Left) - 1600) <= 8 &&
                         Math.Abs((cr.Bottom - cr.Top) - 1200) <= 8;
                }

                if (W32.GetClientRect(h, out cr))
                {
                    _bound.Width = cr.Right - cr.Left;
                    _bound.Height = cr.Bottom - cr.Top;
                }

                if (ok)
                    Log("游戏窗口统一为 " + _bound.Width + "x" + _bound.Height + "（视窗模式）");
                else
                    Log("无法自动调整窗口尺寸（当前 " + _bound.Width + "x" + _bound.Height +
                        "）：请在游戏设置里改为「视窗模式 · 1600×1200」，之后点状态校准重新读取");
            }
            catch (Exception ex) { Log("调整游戏窗口失败：" + ex.Message); }
        }

        private void Calibrate()
        {
            if (_bound == null) { Log("请先绑定窗口"); return; }
            NormalizeGameWindow();     // 统一成 1600x1200 视窗再校准
            SD.Bitmap bmp = Cap.Capture(_bound.Handle, 0);
            if (bmp == null) { Log("校准失败：无法截取画面"); return; }
            try
            {
                _baseline = Vision.Compute(bmp);
                _loginState = "in_game";
                _loginScore = 1.0;
                Log("基准画面已校准");
            }
            finally { bmp.Dispose(); }
            PushStatus();

            // 校准完成后：读面板拿准确的金币/银币/魔族贡品，再从 HUD 补角色名/等级
            FullVerify();   // 完整校验：主界面 → 点图标 → 读面板 → ESC
            PushPreview();
        }

        private void CheckLogin()
        {
            if (_bound == null) { Log("请先绑定窗口"); return; }
            if (_baseline == null) { Log("请先校准基准画面"); return; }
            SD.Bitmap bmp = Cap.Capture(_bound.Handle, 0);
            if (bmp == null) { Log("检测失败：无法截取画面"); return; }
            try
            {
                ScreenSig cur = Vision.Compute(bmp);
                double g, h;
                double sim = Vision.Compare(_baseline, cur, out g, out h);
                _loginScore = sim;
                if (sim >= 0.90) { _loginState = "in_game"; Log(string.Format("检测：已登录 · 相似度 {0:P0}", sim)); }
                else if (sim >= 0.72) { _loginState = "unstable"; Log(string.Format("检测：画面波动 · 相似度 {0:P0}", sim)); }
                else { _loginState = "not_login"; Log(string.Format("检测：未登录 · 相似度 {0:P0}", sim)); }
            }
            finally { bmp.Dispose(); }
            PushStatus();
        }

        // ---------------- 窗口操作 ----------------
        private void Locate()
        {
            if (_bound == null) return;
            try { W32.ShowWindow(_bound.Handle, W32.SW_RESTORE); } catch { }
            try { W32.SetForegroundWindow(_bound.Handle); } catch { }
            W32.RECT r;
            if (!W32.GetWindowRect(_bound.Handle, out r)) return;
            HighlightWindow hl = new HighlightWindow(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            hl.Show();
            Log("已定位目标窗口");
        }

        private void ToggleTopmost()
        {
            if (_bound == null) return;
            bool toTop = !_topmost;
            W32.SetWindowPos(_bound.Handle, toTop ? W32.HWND_TOPMOST : W32.HWND_NOTOPMOST, 0, 0, 0, 0,
                W32.SWP_NOMOVE | W32.SWP_NOSIZE);
            _topmost = toTop;
            Log(toTop ? "窗口已置顶" : "已取消置顶");
            PushStatus();
        }
        private bool _topmost;

        /// <summary>本地 HTTP 端口（界面通过它加载，同源轮询状态）。</summary>
        public int ApiPort { get { return _api != null ? _api.Port : 0; } }

        // ---------------- 脚本库 ----------------
        private void LoadScripts()
        {
            _scripts = ScriptStore.Load();
            _scriptSig = ScriptStore.Signature();
        }

        private void ImportScripts()
        {
            try
            {
                Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
                dlg.Title = "导入脚本";
                dlg.Filter = "MMap 脚本 (*.mmap)|*.mmap|所有文件 (*.*)|*.*";
                dlg.Multiselect = true;
                dlg.InitialDirectory = ScriptStore.Dir;
                bool? ok = dlg.ShowDialog(_win);
                if (ok != true) { Log("已取消导入"); return; }

                int skipped;
                int n = ScriptStore.Import(dlg.FileNames, out skipped);
                LoadScripts();
                Log(n > 0 ? ("已导入 " + n + " 个脚本") : "没有可导入的 .mmap 文件");
            }
            catch (Exception ex) { Log("导入失败：" + ex.Message); }
            PushStatus();
        }

        /// <summary>在主线程执行一段 JS（用于切换小窗/大窗视图）。</summary>
        /// <summary>执行 JS 并把返回结果写进日志（调试用）。</summary>
        private async void EvalLogged(string js)
        {
            try
            {
                if (_core == null) { Log("evalr: core null"); return; }
                string r = await _core.ExecuteScriptAsync(js);
                Log("evalr: " + (r == null ? "null" : r.Length > 300 ? r.Substring(0, 300) : r));
            }
            catch (Exception ex) { Log("evalr fail: " + ex.Message); }
        }

        private void InjectJs(string script)
        {
            try
            {
                OnUi(delegate
                {
                    try { if (_core != null) _core.ExecuteScriptAsync("try{" + script + "}catch(e){}"); }
                    catch { }
                });
            }
            catch { }
        }

        // ---------------- 吸附小窗 ----------------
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

                _win.MinWidth = DockWidth;      // 吸附态允许窄窗
                _win.MinHeight = 420;
                _win.WindowState = System.Windows.WindowState.Normal;
                _win.Left = x;
                _win.Top = Math.Max(wa.Top, gy);
                _win.Width = DockWidth;
                _win.Height = Math.Max(420, Math.Min(gh, wa.Height));
                _win.Topmost = true;
                _docked = true;

                if (_win.Visibility != System.Windows.Visibility.Visible) _win.Show();
                StartDockFollow();
                InjectJs("setDockMode(true)");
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
            try { if (_win.Visibility != System.Windows.Visibility.Visible) _win.Show(); } catch { }
            _win.MinWidth = 1040;               // 恢复大窗最小尺寸
            _win.MinHeight = 720;
            InjectJs("setDockMode(false)");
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
                // 游戏最小化：隐藏小窗并保持原位，恢复后再显示（不再追到屏幕左上角）
                if (W32.IsIconic(_bound.Handle))
                {
                    if (_win.Visibility == System.Windows.Visibility.Visible) _win.Hide();
                    return;
                }
                if (_win.Visibility != System.Windows.Visibility.Visible) _win.Show();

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

        // ---------------- 挂机引擎 ----------------
        /// <summary>把脚本的「选择请求」推给页面弹窗。</summary>
        /// <summary>把脚本的「选择请求」推给页面弹窗。</summary>
        private void PushAsk(AskRequest req)
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("{\"t\":\"ask\",\"id\":\"").Append(Esc(req.Id))
                  .Append("\",\"title\":\"").Append(Esc(req.Title))
                  .Append("\",\"desc\":\"").Append(Esc(req.Desc))
                  .Append("\",\"default\":").Append(req.Default)
                  .Append(",\"options\":[");
                for (int i = 0; i < req.Labels.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"label\":\"").Append(Esc(req.Labels[i]))
                      .Append("\",\"value\":\"").Append(Esc(i < req.Values.Count ? req.Values[i] : ""))
                      .Append("\"}");
                }
                sb.Append("]}");
                Post(sb.ToString());
            }
            catch (Exception ex) { Log("推送选择请求失败：" + ex.Message); }
        }

        /// <summary>打开坐标采集器（置顶小窗 + 全局热键）。</summary>
        /// <summary>截取游戏窗口的一块区域存成 PNG（用来自制模板）。arg: name,x,y,w,h</summary>
        /// <summary>模板自检：在指定区域找一次模板，把结果写进日志。arg: template,x,y,w,h</summary>
        /// <summary>窗口边框偏移：截图是全窗口，客户区坐标 = 截图坐标 - (bx,by)。</summary>
        private void BorderOffset(out int bx, out int by)
        {
            bx = 8; by = 31;
            try
            {
                W32.RECT wr, cr;
                if (_bound != null && W32.GetWindowRect(_bound.Handle, out wr) && W32.GetClientRect(_bound.Handle, out cr))
                {
                    int outerW = wr.Right - wr.Left, outerH = wr.Bottom - wr.Top;
                    int clientW = cr.Right - cr.Left, clientH = cr.Bottom - cr.Top;
                    bx = Math.Max(0, (outerW - clientW) / 2);
                    by = Math.Max(0, outerH - clientH - bx);
                }
            }
            catch { }
        }

        private void ProbeTemplate(string arg)
        {
            try
            {
                if (_bound == null) { Log("请先绑定游戏窗口"); return; }
                string[] parts = (arg ?? "").Split(',');
                string name = parts.Length > 0 ? parts[0].Trim() : "";
                if (name.Length == 0) { Log("用法：probe:模板名,x,y,w,h"); return; }
                int x = parts.Length > 1 ? int.Parse(parts[1].Trim()) : 0;
                int y = parts.Length > 2 ? int.Parse(parts[2].Trim()) : 0;
                int w = parts.Length > 3 ? int.Parse(parts[3].Trim()) : 0;
                int h = parts.Length > 4 ? int.Parse(parts[4].Trim()) : 0;

                string tplPath = Path.Combine(MainWindow.AppDir, "templates", "detect", name + ".png");
                if (!File.Exists(tplPath)) { Log("模板不存在：" + tplPath); return; }

                using (var tpl = new SD.Bitmap(tplPath))
                using (var shot = Cap.Capture(_bound.Handle, 0))
                {
                    if (shot == null) { Log("截图失败"); return; }
                    if (w <= 0) w = shot.Width - x;
                    if (h <= 0) h = shot.Height - y;
                    if (x + w > shot.Width) w = shot.Width - x;
                    if (y + h > shot.Height) h = shot.Height - y;

                    using (var crop = new SD.Bitmap(w, h))
                    {
                        using (var g = SD.Graphics.FromImage(crop))
                            g.DrawImage(shot, new SD.Rectangle(0, 0, w, h), new SD.Rectangle(x, y, w, h), SD.GraphicsUnit.Pixel);

                        double score;
                        var hit = PanelReader.FindIcon(crop, tpl, out score, h);
                        int samples = 0;
                        for (int ty = 0; ty < tpl.Height; ty += 3)
                            for (int tx = 0; tx < tpl.Width; tx += 3) samples++;
                        double norm = samples <= 0 ? 1 : score / (samples * 3.0 * 255.0);

                        if (hit.HasValue)
                        {
                            int bx, by;
                            BorderOffset(out bx, out by);
                            Log("probe " + name + "：截图(" + (x + hit.Value.X) + "," + (y + hit.Value.Y) + ") 客户区("
                                + (x + hit.Value.X - bx) + "," + (y + hit.Value.Y - by) + ") 误差 " + norm.ToString("0.000"));
                        }
                        else
                            Log("probe " + name + "：未找到（区域 " + x + "," + y + " " + w + "x" + h + "）");
                    }
                }
            }
            catch (Exception ex) { Log("probe 失败：" + ex.Message); }
        }

        /// <summary>测试键盘输入：key:tab / key:f5 等（真实输入，带扫描码）。</summary>
        /// <summary>排查鼠标锁定：打印状态并尝试一次锁定。</summary>
        private void ClipDebug()
        {
            try
            {
                EngineStatus st = _engine != null ? _engine.Status : null;
                Log("clipdbg: runner=" + (_runner != null ? _runner.Current.ToString() : "null")
                    + " engine=" + (st != null ? st.State.ToString() : "null")
                    + " bound=" + (_bound != null ? _bound.Handle.ToString() : "null")
                    + " clipped=" + _cursorClipped);
                if (_bound != null && _bound.Handle != IntPtr.Zero)
                {
                    RECT rc;
                    bool got = GetClientRect(_bound.Handle, out rc);
                    Log("clipdbg: clientRect ok=" + got + " " + rc.Left + "," + rc.Top + " " + (rc.Right - rc.Left) + "x" + (rc.Bottom - rc.Top));
                    POINT p = new POINT(); p.X = rc.Left; p.Y = rc.Top;
                    ClientToScreen(_bound.Handle, ref p);
                    RECT clip; clip.Left = p.X; clip.Top = p.Y;
                    clip.Right = p.X + (rc.Right - rc.Left); clip.Bottom = p.Y + (rc.Bottom - rc.Top);
                    bool ok = ClipCursor(ref clip);
                    Log("clipdbg: ClipCursor -> " + ok + " 范围 " + clip.Left + "," + clip.Top + " - " + clip.Right + "," + clip.Bottom);
                }
            }
            catch (Exception ex) { Log("clipdbg 失败：" + ex.Message); }
        }

        private void PressKeyTest(string key)
        {
            try
            {
                if (_bound == null) { Log("请先绑定游戏窗口"); return; }
                int vk = ScriptRunner.VkFor(key);
                if (vk <= 0) { Log("不认识的按键：" + key); return; }
                EnsureForeground(_bound.Handle);
                System.Threading.Thread.Sleep(250);
                Input.RealKeyEx(vk);
                Log("已发送按键：" + key + " (vk=" + vk + ")");
            }
            catch (Exception ex) { Log("发送按键失败：" + ex.Message); }
        }

        private void CaptureRegion(string arg)
        {
            try
            {
                if (_bound == null) { Log("请先绑定游戏窗口"); return; }
                string[] parts = (arg ?? "").Split(',');
                string name = parts.Length > 0 && parts[0].Trim().Length > 0 ? parts[0].Trim() : "shot";
                int x = parts.Length > 1 ? int.Parse(parts[1].Trim()) : 0;
                int y = parts.Length > 2 ? int.Parse(parts[2].Trim()) : 0;
                int w = parts.Length > 3 ? int.Parse(parts[3].Trim()) : 0;
                int h = parts.Length > 4 ? int.Parse(parts[4].Trim()) : 0;

                var bmp = Cap.Capture(_bound.Handle, 0);
                if (bmp == null) { Log("截图为空"); return; }
                try
                {
                    if (w <= 0) w = bmp.Width - x;
                    if (h <= 0) h = bmp.Height - y;
                    if (x < 0) x = 0; if (y < 0) y = 0;
                    if (x + w > bmp.Width) w = bmp.Width - x;
                    if (y + h > bmp.Height) h = bmp.Height - y;

                    string dir = Path.Combine(MainWindow.AppDir, "templates", "detect");
                    Directory.CreateDirectory(dir);
                    using (var crop = new SD.Bitmap(w, h))
                    {
                        using (var g = SD.Graphics.FromImage(crop))
                                g.DrawImage(bmp, new SD.Rectangle(0, 0, w, h), new SD.Rectangle(x, y, w, h), SD.GraphicsUnit.Pixel);
                        crop.Save(Path.Combine(dir, name + ".png"), SDI.ImageFormat.Png);
                    }
                    Log("已截图 " + name + ".png  (" + x + "," + y + " " + w + "x" + h + ")");
                }
                finally { bmp.Dispose(); }
            }
            catch (Exception ex) { Log("截图失败：" + ex.Message); }
        }

        private void StartCalibration(string id)
        {
            try
            {
                if (_bound == null) { Log("请先绑定游戏窗口再采集坐标"); return; }
                string sid = string.IsNullOrEmpty(id) ? CurrentScriptId() : id;
                if (string.IsNullOrEmpty(sid)) { Log("没有可采集的脚本"); return; }
                string name = sid;
                try
                {
                    string f = Path.Combine(MainWindow.AppDir, "scripts", sid + ".mmap");
                    if (File.Exists(f))
                    {
                        var ser = new JavaScriptSerializer();
                        var d = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(f, Encoding.UTF8));
                        if (d != null && d.ContainsKey("name")) name = Convert.ToString(d["name"]);
                    }
                }
                catch { }
                var w = new CalibratorWindow(_bound.Handle, sid, name);
                w.Show();
                Log("已打开坐标采集器：" + name);
            }
            catch (Exception ex) { Log("打开采集器失败：" + ex.Message); }
        }

        private string CurrentScriptId()
        {
            try
            {
                foreach (var s in ScriptStore.Load())
                    if (_runner != null && s.Name == _runner.ScriptName) return s.Id;
            }
            catch { }
            return "life-woodcutting";
        }

        private void StartEngine(string id)
        {
            if (_bound == null) { Log("请先绑定游戏窗口"); return; }
            if (!_verified) { Log("请先点「校验」完成校验，再启动脚本"); return; }

            // queue:<id1;id2;...>|loops|gap|retry|order
            if (!string.IsNullOrEmpty(id) && id.StartsWith("queue:", StringComparison.Ordinal))
            {
                StartQueue(id.Substring(6));
                return;
            }

            // 旧格式：id|loops|gap|retry  （先拆参数，再按 id 找脚本）
            int ovLoops = 0, ovGap = -1, ovRetry = -1;
            if (!string.IsNullOrEmpty(id) && id.IndexOf('|') >= 0)
            {
                string[] parts = id.Split('|');
                id = parts[0];
                if (parts.Length > 1) int.TryParse(parts[1], out ovLoops);
                if (parts.Length > 2) int.TryParse(parts[2], out ovGap);
                if (parts.Length > 3) int.TryParse(parts[3], out ovRetry);
            }

            _queue.Clear();
            _queuePos = -1;
            _queueStopped = false;
            RcReset();
            StartScript(id, ovLoops, ovGap, ovRetry);
        }

        /// <summary>按「执行方案」启动一串脚本：顺序或随机，逐个跑完再换下一个。</summary>
        private void StartQueue(string payload)
        {
            try
            {
                string idsPart = payload;
                int loops = 0, gap = -1, retry = -1, pos = payload.LastIndexOf('|');
                string order = "seq";
                string[] seg = payload.Split('|');
                if (seg.Length >= 5)
                {
                    idsPart = seg[0];
                    int.TryParse(seg[1], out loops);
                    int.TryParse(seg[2], out gap);
                    int.TryParse(seg[3], out retry);
                    order = seg[4];
                }

                var ids = new List<string>();
                foreach (string one in idsPart.Split(';'))
                {
                    string t = one.Trim();
                    if (t.Length > 0) ids.Add(t);
                }
                if (ids.Count == 0) { Log("执行队列为空"); return; }

                if (string.Equals(order, "rand", StringComparison.OrdinalIgnoreCase))
                {
                    var rnd = new Random(Environment.TickCount);
                    for (int i = ids.Count - 1; i > 0; i--)
                    {
                        int j = rnd.Next(i + 1);
                        string tmp = ids[i]; ids[i] = ids[j]; ids[j] = tmp;
                    }
                }

                _queue = ids;
                _queuePos = 0;
                _qLoops = loops; _qGap = gap; _qRetry = retry; _qOrder = order;
                _queueStopped = false;
                RcReset();

                Log("执行队列启动：" + _queue.Count + " 个脚本（" + (_qOrder == "rand" ? "随机" : "顺序") + "），循环 "
                    + (_qLoops > 0 ? _qLoops.ToString() : "脚本默认") + " 次");
                StartScript(_queue[_queuePos], _qLoops, _qGap, _qRetry);
            }
            catch (Exception ex) { Log("启动队列失败：" + ex.Message); }
        }

        /// <summary>启动单个脚本（内部方法，队列复用）。</summary>
        private void StartScript(string id, int ovLoops, int ovGap, int ovRetry)
        {
            string file = null;
            var list = ScriptStore.Load();
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(list[i].Name, id, StringComparison.OrdinalIgnoreCase))
                { file = list[i].File; break; }
            }
            if (file == null && !string.IsNullOrEmpty(id) && id.EndsWith(".mmap") && File.Exists(id)) file = id;
            if (file == null && list.Count > 0) file = list[0].File;
            if (file == null) { Log("没有可用脚本（scripts 目录为空）"); return; }
            if (!Path.IsPathRooted(file)) file = Path.Combine(ScriptStore.Dir, file);
            if (!File.Exists(file)) { Log("脚本文件不存在：" + file); return; }

            Dictionary<string, object> script = null;
            try
            {
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                ser.MaxJsonLength = 8 * 1024 * 1024;
                script = ser.DeserializeObject(File.ReadAllText(file)) as Dictionary<string, object>;
            }
            catch (Exception ex) { Log("脚本解析失败：" + ex.Message); return; }
            if (script == null) { Log("脚本内容为空"); return; }

            try
            {
                if (ovLoops > 0 || ovGap >= 0 || ovRetry >= 0)
                {
                    object lc;
                    Dictionary<string, object> loopCfg;
                    if (script.TryGetValue("loop", out lc) && lc is Dictionary<string, object>)
                        loopCfg = (Dictionary<string, object>)lc;
                    else { loopCfg = new Dictionary<string, object>(); script["loop"] = loopCfg; }
                    if (ovLoops > 0) loopCfg["times"] = ovLoops;
                    if (ovGap >= 0) loopCfg["intervalSec"] = ovGap;
                    if (ovRetry >= 0) loopCfg["retry"] = ovRetry;
                }
            }
            catch { }

            if (_runner.Start(script, _bound.Handle, _bound.Width, _bound.Height))
                Log("启动脚本：" + _runner.ScriptName + "（" + Path.GetFileName(file) + "）"
                    + (_queue.Count > 0 ? "  [" + (_queuePos + 1) + "/" + _queue.Count + "]" : ""));
            else
                Log("脚本已在运行中");
        }

        /// <summary>一个脚本结束后，按队列继续下一个。</summary>
        private void MaybeAdvanceQueue()
        {
            try
            {
                if (_queue.Count == 0 || _queuePos < 0) return;
                if (_runner == null) return;
                ScriptRunner.State st = _runner.Current;
                if (st != ScriptRunner.State.Done && st != ScriptRunner.State.Error && st != ScriptRunner.State.Stopped) return;

                if (_queueStopped) { _queue.Clear(); _queuePos = -1; return; }

                int next = _queuePos + 1;
                if (next >= _queue.Count)
                {
                    string summary = "队列完成，共 " + _queue.Count + " 个脚本";
                    Log("执行队列完成，共 " + _queue.Count + " 个脚本");
                    _queue.Clear(); _queuePos = -1;
                    RcFinish("done", summary);
                    return;
                }

                _queuePos = next;
                int gapSec = _qGap > 0 ? _qGap : 0;
                if (gapSec > 0)
                {
                    Log("等待 " + gapSec + " 秒后执行下一个脚本");
                    if (_queueTimer != null) { try { _queueTimer.Stop(); } catch { } }
                    _queueTimer = new DispatcherTimer();
                    _queueTimer.Interval = TimeSpan.FromSeconds(gapSec);
                    _queueTimer.Tick += delegate
                    {
                        try { _queueTimer.Stop(); } catch { }
                        if (_queueStopped || _queue.Count == 0) return;
                        StartScript(_queue[_queuePos], _qLoops, _qGap, _qRetry);
                    };
                    _queueTimer.Start();
                }
                else
                {
                    StartScript(_queue[_queuePos], _qLoops, _qGap, _qRetry);
                }
            }
            catch (Exception ex) { Log("队列推进失败：" + ex.Message); }
        }

        private void StopScript()
        {
            _queueStopped = true;
            try { if (_queueTimer != null) _queueTimer.Stop(); } catch { }
            if (_runner != null) _runner.Stop();
            _engine.Stop();
            RcFinish("stopped", "手动停止");
        }

        private void PauseScript()
        {
            if (_runner != null && _runner.Current == ScriptRunner.State.Running) _runner.Pause();
            else if (_runner != null && _runner.Current == ScriptRunner.State.Paused) _runner.Resume();
        }

        // ---------------- HTTP API ----------------
        private void StartApi()
        {
            _api = new ApiServer();
            _api.SeedToken = Program.TokenOverride;
            _api.StatusProvider = StatusJson;
            _api.PreviewProvider = PreviewPng;
            _api.PlainProvider = PlainStatus;
            _api.CommandHandler = OnRemoteCommand;
        _api.RcHandler = RcRequest;
            _api.Logged = delegate(string m) { Log(m); };

            int port;
            if (!_api.Start(8737, out port))
            {
                Log("远程 API 启动失败：端口被占用");
            }
        }

        private string OnRemoteCommand(string cmd, string arg)
        {
            string c = (cmd == null) ? "" : cmd.ToLowerInvariant();
            bool unknown = false;

            _win.Dispatcher.Invoke(new Action(delegate
            {
                switch (c)
                {
                    case "evalr": EvalLogged(arg); break;
                    case "probe": ProbeTemplate(arg); break;
                    case "key": PressKeyTest(arg); break;
                    case "clipdbg": ClipDebug(); break;
                    case "capture": CaptureRegion(arg); break;
                    case "eval": InjectJs(arg); break;
                    case "start": StartEngine(arg); break;
                    case "queue": StartEngine("queue:" + arg); break;
                    case "stop": StopScript(); break;
                    case "pause": PauseScript(); break;
                    case "resume": PauseScript(); break;
                    case "scan": Scan(); break;
                    case "bind": AutoBind(); break;
                    case "detect": CheckLogin(); break;
                    case "verify": RunHeavy("校验", delegate { FullVerify(); }); break;                    case "dock": if (arg == "on") EnterDock(); else ExitDock(); break;
                    case "log": InjectJs("setLogPanel(" + (arg == "off" ? "false" : "true") + ")"); break;
                    case "quit": try { _win.Close(); } catch { } break;
                    case "pkt":
                        if (arg == "off") { PacketSniffer.Stop(); }
                        else
                        {
                            string dump = Path.Combine(MainWindow.AppDir, "packet-dump.txt");
                            if (PacketSniffer.Start(dump)) Log("抓包中，数据写入 " + dump);
                        }
                        break;

                    case "calibrate": RunHeavy("校验", delegate { FullVerify(); }); break;
                    case "readhud": RunHeavy("读取信息", delegate { ReadHud(true); }); break;
                    case "iclick": InterceptionClickAt(arg); break;
                    case "click": ClickAt(arg); break;
                    case "rclick": RealClickAt(arg); break;
                    case "esc": if (_bound != null) { EnsureForeground(_bound.Handle); System.Threading.Thread.Sleep(120); Input.RealKeyEx(0x1B); } break;
                    case "panel": RunHeavy("校验", delegate { FullVerify(); }); break;
                    case "readpanel": RunHeavy("校验", delegate { FullVerify(); }); break;
                    case "folder": ScriptStore.OpenFolder(); break;
                    case "import": ImportScripts(); break;
                    case "status": break;
                    default: unknown = true; break;
                }
                if (!unknown) Log("远程指令 " + c);
            }));

            if (unknown) return "{\"ok\":false,\"err\":\"unknown cmd\"}";
            return StatusJson();
        }

        // ---------------- 状态输出 ----------------
        private static string Esc(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
        }

        public string PlainStatus()
        {
            EngineStatus e = _engine.Status;
            return string.Format("ok=1 login={0} score={1:0.00} game={2} engine={3} prog={4} kills={5} task={6}",
                _loginState, _loginScore, (_bound != null) ? 1 : 0,
                e.StateCode, e.Progress, e.Kills, e.TaskId);
        }

        // ================= 远程控制 API（给 Cardputer 这类小设备用） =================

        private static string RcGet(Dictionary<string, string> q, string key, string fallback)
        {
            string v;
            if (q != null && q.TryGetValue(key, out v) && v != null) return v.Trim();
            return fallback;
        }

        private string RcStateCode()
        {
            ScriptRunner.State st = _runner != null ? _runner.Current : ScriptRunner.State.Idle;
            return st == ScriptRunner.State.Running ? "running"
                 : st == ScriptRunner.State.Paused ? "paused"
                 : st == ScriptRunner.State.Done ? "done"
                 : st == ScriptRunner.State.Error ? "error"
                 : st == ScriptRunner.State.Stopped ? "stopped" : "idle";
        }

        private string RcStateJson()
        {
            int elapsed = 0;
            try
            {
                if (!_rcEnded && _rcRunStart != DateTime.MinValue) elapsed = (int)(DateTime.Now - _rcRunStart).TotalSeconds;
                if (elapsed < 0) elapsed = 0;
            }
            catch { }
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true")
              .Append(",\"seq\":").Append(_rcSeq)
              .Append(",\"state\":\"").Append(RcStateCode()).Append("\"")
              .Append(",\"task\":\"").Append(Esc(_runner != null ? _runner.ScriptName : "")).Append("\"")
              .Append(",\"round\":").Append(_runner != null ? _runner.Rounds : 0)
              .Append(",\"rounds\":").Append(_runner != null ? _runner.TotalRounds : 0)
              .Append(",\"elapsed\":").Append(elapsed)
              .Append(",\"ready\":").Append(_verified ? "true" : "false")
              .Append(",\"gold\":").Append(_hud.Gold)
              .Append(",\"ended\":").Append(_rcEnded ? "true" : "false")
              .Append(",\"endedText\":\"").Append(Esc(_rcEndSummary)).Append("\"")
              .Append(",\"last\":\"").Append(Esc(_rcLastLine)).Append("\"")
              .Append("}");
            return sb.ToString();
        }

        private static long RcLineSeq(string line)
        {
            int p1 = line.IndexOf('|');
            long v;
            return (p1 > 0 && long.TryParse(line.Substring(0, p1), out v)) ? v : 0;
        }

        private static string RcLineText(string line)
        {
            int p1 = line.IndexOf('|');
            if (p1 < 0) return line;
            int p2 = line.IndexOf('|', p1 + 1);
            return p2 < 0 ? line : line.Substring(p2 + 1);
        }

        /// <summary>/api/rc/* 统一入口：state / state.txt / wait / notify。</summary>
        private string RcRequest(Dictionary<string, string> q)
        {
            try
            {
                string mode = RcGet(q, "mode", "state");

                if (mode == "notify")
                {
                    string url = RcGet(q, "url", "");
                    _notifyUrl = url;
                    try
                    {
                        string f = Path.Combine(MainWindow.AppDir, "notify-url.txt");
                        if (string.IsNullOrEmpty(url)) { if (File.Exists(f)) File.Delete(f); }
                        else File.WriteAllText(f, url, new UTF8Encoding(false));
                    }
                    catch { }
                    Log(string.IsNullOrEmpty(url) ? "远程通知已关闭" : ("远程通知地址：" + url));
                    return "{\"ok\":true,\"notify\":\"" + Esc(url) + "\"}";
                }

                if (mode == "state" || mode == "state.txt")
                {
                    if (mode.EndsWith(".txt"))
                    {
                        int el = _rcRunStart == DateTime.MinValue ? 0 : (int)(DateTime.Now - _rcRunStart).TotalSeconds;
                        if (el < 0) el = 0;
                        return RcStateCode() + "|" + (_runner != null ? _runner.ScriptName : "")
                             + "|" + (_runner != null ? _runner.Rounds : 0) + "/" + (_runner != null ? _runner.TotalRounds : 0)
                             + "|" + el + "s|seq=" + _rcSeq + "|gold=" + _hud.Gold
                             + "|ended=" + (_rcEnded ? "1" : "0")
                             + "|" + (_rcEnded ? _rcEndSummary : _rcLastLine);
                    }
                    return RcStateJson();
                }

                if (mode == "wait" || mode == "log")
                {
                    long since;
                    if (!long.TryParse(RcGet(q, "since", "0"), out since)) since = 0;
                    int timeout;
                    if (!int.TryParse(RcGet(q, "timeout", "25"), out timeout)) timeout = 25;
                    if (timeout < 0) timeout = 0;
                    if (timeout > 30) timeout = 30;

                    DateTime deadline = DateTime.Now.AddSeconds(timeout);
                    while (!_rcEnded && _rcSeq <= since && DateTime.Now < deadline)
                    {
                        int ms = (int)Math.Max(50, Math.Min(500, (deadline - DateTime.Now).TotalMilliseconds));
                        try { _rcSignal.Wait(ms); } catch { }
                        try { _rcSignal.Reset(); } catch { }
                    }

                    StringBuilder sb = new StringBuilder();
                    sb.Append("{\"ok\":true,\"seq\":").Append(_rcSeq)
                      .Append(",\"ended\":").Append(_rcEnded ? "true" : "false")
                      .Append(",\"endedText\":\"").Append(Esc(_rcEndSummary)).Append("\"")
                      .Append(",\"lines\":[");
                    bool first = true;
                    for (int i = 0; i < _rcLines.Count; i++)
                    {
                        if (RcLineSeq(_rcLines[i]) <= since) continue;
                        if (!first) sb.Append(',');
                        first = false;
                        sb.Append('"').Append(Esc(RcLineText(_rcLines[i]))).Append('"');
                    }
                    sb.Append("],\"last\":\"").Append(Esc(_rcLastLine)).Append("\"}");
                    return sb.ToString();
                }

                return "{\"ok\":false,\"err\":\"unknown mode\"}";
            }
            catch (Exception ex) { return "{\"ok\":false,\"err\":\"" + Esc(ex.Message) + "\"}"; }
        }

        /// <summary>挂机结束（完成/停止/出错）：置标记、唤醒长轮询、推 webhook。</summary>
        private void RcFinish(string state, string summary)
        {
            if (_rcEnded) return;
            _rcEnded = true;
            _rcEndSummary = summary;
            try { _rcSignal.Set(); } catch { }
            Log("挂机结束：" + summary);

            if (string.IsNullOrEmpty(_notifyUrl)) return;
            int el = _runner != null ? _runner.ElapsedSeconds : 0;
            if (el < 0) el = 0;
            string payload = "{\"event\":\"done\",\"state\":\"" + state + "\",\"task\":\"" + Esc(_runner != null ? _runner.ScriptName : "")
                + "\",\"rounds\":" + (_runner != null ? _runner.Rounds : 0)
                + ",\"elapsed\":" + el
                + ",\"message\":\"" + Esc(summary) + "\"}";
            string url = _notifyUrl;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    System.Net.HttpWebRequest req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                    req.Method = "POST";
                    req.ContentType = "application/json";
                    req.ServicePoint.Expect100Continue = false;   // 小设备服务器通常不处理 100-continue
                    req.Timeout = 5000;
                    req.ReadWriteTimeout = 5000;
                    byte[] b = Encoding.UTF8.GetBytes(payload);
                    req.ContentLength = b.Length;
                    using (Stream st = req.GetRequestStream()) st.Write(b, 0, b.Length);
                    using (System.Net.WebResponse resp = req.GetResponse()) { }
                    Log("结束通知已推送：" + url);
                }
                catch (Exception ex) { Log("结束通知推送失败：" + ex.Message); }
            });
        }

        private void RcReset()
        {
            _rcEnded = false;
            _rcEndSummary = "";
            _rcRunStart = DateTime.Now;
            try { _rcSignal.Set(); } catch { }
        }

        public string StatusJson()
        {
            EngineStatus eng = _engine.Status;
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"t\":\"status\",\"login\":\"").Append(_loginState)
              .Append("\",\"score\":").Append(_loginScore.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))
              .Append(",\"scanning\":").Append(_scanning ? "true" : "false")
              .Append(",\"topmost\":").Append(_topmost ? "true" : "false")
              .Append(",\"bound\":");
            if (_bound == null) sb.Append("null");
            else
            {
                sb.Append("{\"title\":\"").Append(Esc(_bound.Title))
                  .Append("\",\"proc\":\"").Append(Esc(_bound.ProcessName))
                  .Append("\",\"cls\":\"").Append(Esc(_bound.ClassName))
                  .Append("\",\"w\":").Append(_bound.Width)
                  .Append(",\"h\":").Append(_bound.Height)
                  .Append(",\"handle\":\"0x").Append(_bound.Handle.ToInt64().ToString("X")).Append("\"}");
            }
            if (_runner != null && _runner.Current != ScriptRunner.State.Idle)
            {
                ScriptRunner.State rs = _runner.Current;
                string code = rs == ScriptRunner.State.Running ? "running"
                            : rs == ScriptRunner.State.Paused ? "paused"
                            : rs == ScriptRunner.State.Done ? "done"
                            : rs == ScriptRunner.State.Error ? "error" : "idle";
                string text = rs == ScriptRunner.State.Running ? "挂机中"
                            : rs == ScriptRunner.State.Paused ? "已暂停"
                            : rs == ScriptRunner.State.Done ? "已完成"
                            : rs == ScriptRunner.State.Error ? "出错" : "待机";
                sb.Append(",\"engine\":{\"state\":\"").Append(code)
                  .Append("\",\"text\":\"").Append(Esc(text))
                  .Append("\",\"task\":\"").Append(Esc(_runner.ScriptName))
                  .Append("\",\"progress\":").Append(_runner.Progress)
                  .Append(",\"rounds\":").Append(_runner.Rounds)
                  .Append(",\"total\":").Append(_runner.TotalRounds)
                  .Append(",\"kills\":0")
                  .Append(",\"elapsed\":").Append(_runner.ElapsedSeconds)
                  .Append(",\"message\":\"").Append(Esc(_runner.Message)).Append("\"")
                  .Append("}");
            }
            else
            {
            sb.Append(",\"engine\":{\"state\":\"").Append(eng.StateCode)
              .Append("\",\"text\":\"").Append(Esc(eng.StateText))
              .Append("\",\"task\":\"").Append(Esc(eng.TaskName))
              .Append("\",\"progress\":").Append(eng.Progress)
              .Append(",\"rounds\":").Append(eng.Rounds)
              .Append(",\"kills\":").Append(eng.Kills)
              .Append(",\"elapsed\":").Append((int)eng.Elapsed.TotalSeconds)
              .Append("}");
            }
            sb.Append(",\"api\":{\"ip\":\"").Append(Esc(ApiServer.LocalIp()))
              .Append("\",\"port\":").Append(_api != null ? _api.Port : 0)
              .Append(",\"token\":\"").Append(_api != null ? Esc(_api.Token) : "").Append("\"}");
            sb.Append(",\"events\":[");
            for (int i = 0; i < _events.Count && i < 40; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("\"").Append(Esc(_events[i])).Append("\"");
            }
            sb.Append("],\"log\":\"").Append(Esc(_lastLog)).Append("\"");
            sb.Append(",\"account\":{\"ok\":").Append(_hud.Ok ? "true" : "false")
              .Append(",\"name\":\"").Append(Esc(_hud.Name))
              .Append("\",\"level\":").Append(_hud.Level)
              .Append(",\"gold\":").Append(_hud.Gold)
              .Append(",\"silver\":").Append(_hud.Silver)
              .Append(",\"silverCap\":").Append(_hud.SilverCap)
              .Append(",\"tribute\":").Append(_hud.Tribute)
              .Append(",\"tributeCap\":").Append(_hud.TributeCap)
              .Append(",\"age\":").Append(_hudAt == DateTime.MinValue ? 999 : (int)(DateTime.Now - _hudAt).TotalSeconds)
              .Append("}");
            sb.Append(",\"verifyState\":\"").Append(Esc(_verifyState)).Append("\"");
            sb.Append(",\"verifyMsg\":\"").Append(Esc(_verifyMsg)).Append("\"");
            sb.Append(",\"dock\":").Append(_docked ? "true" : "false");
            sb.Append(",\"pkt\":{\"running\":").Append(PacketSniffer.Running ? "true" : "false")
              .Append(",\"packets\":").Append(PacketSniffer.PacketsSeen)
              .Append(",\"frames\":").Append(PacketSniffer.FramesSeen).Append("}");
            sb.Append(",\"busy\":").Append(_busy ? "true" : "false");
            sb.Append(",\"busyLabel\":\"").Append(Esc(_busyLabel)).Append("\"");
            bool isReady = _bound != null && _verified && _hud.Ok && _verifyState == "ok";
            sb.Append(",\"ready\":").Append(isReady ? "true" : "false");
            sb.Append(",\"readyReason\":\"").Append(
                _bound == null ? "未绑定窗口" :
                !_hud.Ok ? "不在游戏主界面" :
                !_verified ? "未完成校验" : "准备完毕").Append("\"");
            sb.Append(",\"scripts\":[");
            for (int i = 0; i < _scripts.Count; i++)
            {
                ScriptInfo sc = _scripts[i];
                if (i > 0) sb.Append(",");
                sb.Append("{\"id\":\"").Append(Esc(sc.Id))
                  .Append("\",\"name\":\"").Append(Esc(sc.Name))
                  .Append("\",\"type\":\"").Append(Esc(sc.Type))
                  .Append("\",\"author\":\"").Append(Esc(sc.Author))
                  .Append("\",\"desc\":\"").Append(Esc(sc.Desc))
                  .Append("\",\"folder\":\"").Append(Esc(sc.Folder))
                  .Append("\",\"file\":\"").Append(Esc(sc.File))
                  .Append("\",\"minutes\":").Append(sc.Minutes)
                  .Append(",\"postDelay\":").Append(sc.PostDelay)
                  .Append(",\"steps\":").Append(sc.Steps)
                  .Append(",\"kb\":").Append(Math.Max(1, sc.Size / 1024))
                  .Append(",\"broken\":").Append(sc.Broken ? "true" : "false")
                  .Append("}");
            }
            sb.Append("],\"windows\":[");
            for (int i = 0; i < _windows.Count; i++)
            {
                WindowInfo w = _windows[i];
                if (i > 0) sb.Append(",");
                sb.Append("{\"i\":").Append(i)
                  .Append(",\"title\":\"").Append(Esc(w.Title))
                  .Append("\",\"proc\":\"").Append(Esc(w.ProcessName))
                  .Append("\",\"w\":").Append(w.Width)
                  .Append(",\"h\":").Append(w.Height)
                  .Append(",\"handle\":\"0x").Append(w.Handle.ToInt64().ToString("X8"))
                  .Append("\",\"game\":").Append(w.Rank == 0 ? "true" : "false").Append("}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        /// <summary>切回 UI 线程执行（耗时的采集/OCR 都放到后台，避免窗口卡死）。</summary>
        private void OnUi(Action a)
        {
            try
            {
                if (_win.Dispatcher.CheckAccess()) a();
                else _win.Dispatcher.BeginInvoke(a);
            }
            catch { }
        }

        private void Log(string msg)
        {
            if (!_win.Dispatcher.CheckAccess())
            {
                OnUi(delegate { Log(msg); });
                return;
            }
            _lastLog = msg;
            _events.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + msg);
            while (_events.Count > 80) _events.RemoveAt(_events.Count - 1);

            _rcSeq++;
            _rcLastLine = msg;
            _rcLines.Add(_rcSeq + "|" + DateTime.Now.ToString("HH:mm:ss") + "|" + msg);
            while (_rcLines.Count > 300) _rcLines.RemoveAt(0);
            try { _rcSignal.Set(); } catch { }

            PushStatus();
        }

        public void PushStatus()
        {
            if (!_win.Dispatcher.CheckAccess())
            {
                OnUi(delegate { PushStatus(); });
                return;
            }

            try
            {
                ScriptRunner.State cur = _runner != null ? _runner.Current : ScriptRunner.State.Idle;
                bool wasBusy = _rcPrevState == ScriptRunner.State.Running || _rcPrevState == ScriptRunner.State.Paused;
                if (wasBusy && !_rcEnded)
                {
                    if (cur == ScriptRunner.State.Done) RcFinish("done", "脚本执行完成");
                    else if (cur == ScriptRunner.State.Error) RcFinish("error", "脚本出错");
                    else if (cur == ScriptRunner.State.Stopped) RcFinish("stopped", "脚本已停止");
                }
                _rcPrevState = cur;
            }
            catch { }

            Post(StatusJson());
        }

        /// <summary>耗时操作：同一时间只跑一个，避免重复点击堆积。</summary>
        private void RunHeavy(string name, Action work)
        {
            if (_heavyRunning)
            {
                Log("正在" + name + "，请稍候…");
                return;
            }
            _heavyRunning = true;
            _busy = true;
            _busyLabel = name;
            PushStatus();                 // 立刻把 busy 推给界面（局部 loading）
            Log("开始" + name + "…");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { work(); }
                catch (Exception ex) { Log(name + "失败：" + ex.Message); }
                finally
                {
                    _heavyRunning = false;
                    _busy = false;
                    _busyLabel = "";
                    OnUi(delegate { PushStatus(); });
                }
            });
        }

        // ---------------- F7 / F8 全局热键 + 挂机期间锁定鼠标 ----------------

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ClipCursor(ref RECT rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ClipCursor(IntPtr rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT pt);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_START = 0x31;      // F7
        private const int HOTKEY_STOP = 0x32;       // F8

        /// <summary>在主窗口句柄上注册 F7（开始挂机）/ F8（停止挂机）。</summary>
        public void InitHotkeys(IntPtr hwnd)
        {
            try
            {
                _hotkeyHwnd = hwnd;
                RegisterHotKey(hwnd, HOTKEY_START, 0, 0x76);   // VK_F7
                RegisterHotKey(hwnd, HOTKEY_STOP, 0, 0x77);    // VK_F8
                System.Windows.Interop.HwndSource src = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
                if (src != null) src.AddHook(HotkeyWndProc);
                Log("热键已注册：F7 开始挂机 · F8 停止挂机");
            }
            catch (Exception ex) { Log("热键注册失败：" + ex.Message); }
        }

        private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HOTKEY_START) { InjectJs("window.__hotkey && window.__hotkey('start')"); handled = true; }
                else if (id == HOTKEY_STOP) { InjectJs("window.__hotkey && window.__hotkey('stop')"); handled = true; }
            }
            return IntPtr.Zero;
        }

        /// <summary>挂机中把鼠标锁在游戏窗口客户区内，停止后释放。</summary>
        private void SyncCursorClip()
        {
            try
            {
                bool runnerBusy = _runner != null
                                  && (_runner.Current == ScriptRunner.State.Running || _runner.Current == ScriptRunner.State.Paused);
                EngineStatus st = _engine != null ? _engine.Status : null;
                bool engineBusy = st != null && (st.State == EngineState.Running || st.State == EngineState.Paused);
                bool shouldClip = (runnerBusy || engineBusy)
                                  && _bound != null && _bound.Handle != IntPtr.Zero;

                if (shouldClip)
                {
                    RECT rc;
                    if (!GetClientRect(_bound.Handle, out rc)) { ReleaseCursorClip(); return; }
                    POINT p = new POINT();
                    p.X = rc.Left; p.Y = rc.Top;
                    ClientToScreen(_bound.Handle, ref p);
                    RECT clip;
                    clip.Left = p.X;
                    clip.Top = p.Y;
                    clip.Right = p.X + (rc.Right - rc.Left);
                    clip.Bottom = p.Y + (rc.Bottom - rc.Top);
                    if (clip.Right - clip.Left < 50 || clip.Bottom - clip.Top < 50) { ReleaseCursorClip(); return; }
                    if (!_cursorClipped)
                    {
                        ClipCursor(ref clip);
                        _cursorClipped = true;
                        Log("鼠标已锁定在游戏窗口内（F8 停止后释放）");
                    }
                    else
                    {
                        ClipCursor(ref clip);           // 窗口移动时同步更新范围
                    }
                }
                else if (_cursorClipped)
                {
                    ReleaseCursorClip();
                    Log("鼠标锁定已解除");
                }
            }
            catch (Exception ex)
            {
                if (!_clipErrLogged) { _clipErrLogged = true; Log("鼠标锁定失败：" + ex.Message); }
            }
        }

        private void ReleaseCursorClip()
        {
            try { if (_cursorClipped) { ClipCursor(IntPtr.Zero); _cursorClipped = false; } }
            catch { }
        }

        private void Post(string json)
        {
            if (!_win.Dispatcher.CheckAccess())
            {
                OnUi(delegate { Post(json); });
                return;
            }
            try
            {
                if (json.StartsWith("{\"t\":\"status\""))
                {
                    try
                    {
                        System.IO.File.WriteAllText(
                            System.IO.Path.Combine(MainWindow.AppDir, "last-status.json"),
                            "bound=" + (json.IndexOf("\"bound\":{") >= 0 ? "yes" : "null") + "\r\n" + json);
                    }
                    catch { }
                }
                _core.PostWebMessageAsJson(json);
            }
            catch (Exception ex) { Program.L("push fail: " + ex.Message); }
        }
    }
}
