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

namespace MMRecorder
{
    /// <summary>一条录制事件。</summary>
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
    /// MMRecorder —— 独立录制工具：F9 开始 / F10 停止 / 保存为 .mmap。
    /// 风格与 MMautopilot 一致：白底、紫主色、圆角卡片。
    /// </summary>
    public class RecorderWindow : Window
    {
        private const int WH_MOUSE_LL = 14, WH_KEYBOARD_LL = 13;
        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_NOREPEAT = 0x4000;
        private const int VK_F9 = 0x78, VK_F10 = 0x79;

        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hMod, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] private struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] private struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr extra; }
        private delegate bool EnumProc(IntPtr h, IntPtr p);

        // 设计 token（与 MMautopilot 一致）
        private static readonly Color CBg = Color.FromRgb(0xF7, 0xF5, 0xFC);
        private static readonly Color CCard = Colors.White;
        private static readonly Color CLine = Color.FromRgb(0xE9, 0xE4, 0xF6);
        private static readonly Color CInk = Color.FromRgb(0x1E, 0x17, 0x33);
        private static readonly Color CInk2 = Color.FromRgb(0x63, 0x5B, 0x7C);
        private static readonly Color CInk3 = Color.FromRgb(0x9A, 0x92, 0xB0);
        private static readonly Color CViolet = Color.FromRgb(0x6D, 0x3B, 0xF5);
        private static readonly Color CVioletSoft = Color.FromRgb(0xF1, 0xEB, 0xFF);
        private static readonly Color CRed = Color.FromRgb(0xD5, 0x38, 0x4A);
        private static readonly Color CGreen = Color.FromRgb(0x0E, 0x9B, 0x6C);

        private readonly List<RecEvent> _events = new List<RecEvent>();
        private readonly IntPtr _game;
        private bool _recording;
        private DateTime _startAt;
        private int _lastMoveT = -1000, _lastX = -9999, _lastY = -9999;
        private HookProc _mouseProc, _keyProc;
        private IntPtr _mouseHook, _keyHook;

        private TextBlock _stateText, _countText, _timerText, _hintText, _logText;
        private Border _stateDot;
        private Button _toggle, _save;
        private DispatcherTimer _tick;

        public RecorderWindow()
        {
            _game = FindGameWindow();

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Width = 440;
            Height = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(CBg);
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

            BuildUi();
            StartTick();

            Loaded += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(h).AddHook(WndProc);
                RegisterHotKey(h, 21, MOD_NOREPEAT, VK_F9);
                RegisterHotKey(h, 22, MOD_NOREPEAT, VK_F10);

                _mouseProc = MouseHook;
                _keyProc = KeyHook;
                IntPtr mod = GetModuleHandle(null);
                _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, mod, 0);
                _keyHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, mod, 0);

                _hintText.Text = _game != IntPtr.Zero
                    ? "已找到游戏窗口，坐标将换算为窗口内坐标"
                    : "未找到游戏窗口，坐标将按屏幕坐标记录";
            };

            Closed += delegate
            {
                try { if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook); } catch { }
                try { if (_keyHook != IntPtr.Zero) UnhookWindowsHookEx(_keyHook); } catch { }
                try
                {
                    IntPtr h = new WindowInteropHelper(this).Handle;
                    UnregisterHotKey(h, 21);
                    UnregisterHotKey(h, 22);
                }
                catch { }
            };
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
                if (title.ToString().IndexOf("瑪奇", StringComparison.Ordinal) >= 0 ||
                    title.ToString().IndexOf("Mabinogi", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    found = h;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        // ================= UI =================

        private void BuildUi()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });      // 标题栏
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });      // 状态卡
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 记录列表
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });      // 按钮

            // ---- 标题栏 ----
            var bar = new Border();
            bar.Height = 52;
            bar.Background = new SolidColorBrush(CVioletSoft);
            bar.BorderBrush = new SolidColorBrush(CLine);
            bar.BorderThickness = new Thickness(0, 0, 0, 1);
            bar.Padding = new Thickness(16, 0, 10, 0);

            var barGrid = new Grid();
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var logo = new Image();
            logo.Width = 20; logo.Height = 20;
            logo.Margin = new Thickness(0, 0, 10, 0);
            try
            {
                string ico = Path.Combine(Program.AppDir, "recorder.ico");
                if (File.Exists(ico))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(ico, UriKind.Absolute);
                    bmp.DecodePixelWidth = 40;
                    bmp.EndInit();
                    logo.Source = bmp;
                }
            }
            catch { }
            barGrid.Children.Add(logo);

            var brand = new TextBlock();
            brand.Text = "MMRecorder";
            brand.FontSize = 13;
            brand.FontWeight = FontWeights.SemiBold;
            brand.Foreground = new SolidColorBrush(CInk);
            brand.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(brand, 1);
            barGrid.Children.Add(brand);

            var drag = new Border();
            drag.Background = Brushes.Transparent;
            drag.MouseLeftButtonDown += delegate { try { DragMove(); } catch { } };
            Grid.SetColumn(drag, 2);
            barGrid.Children.Add(drag);

            var close = new Button();
            close.Content = "×";
            close.Width = 30; close.Height = 30;
            close.Background = Brushes.Transparent;
            close.Foreground = new SolidColorBrush(CInk3);
            close.BorderThickness = new Thickness(0);
            close.FontSize = 16;
            close.Cursor = System.Windows.Input.Cursors.Hand;
            close.Click += delegate { Close(); };
            Grid.SetColumn(close, 3);
            barGrid.Children.Add(close);

            bar.Child = barGrid;
            Grid.SetRow(bar, 0);
            root.Children.Add(bar);

            // ---- 状态卡 ----
            var stateCard = new Border();
            stateCard.Background = new SolidColorBrush(CCard);
            stateCard.CornerRadius = new CornerRadius(14);
            stateCard.BorderBrush = new SolidColorBrush(CLine);
            stateCard.BorderThickness = new Thickness(1);
            stateCard.Margin = new Thickness(16, 16, 16, 0);
            stateCard.Padding = new Thickness(18, 16, 18, 16);

            var st = new StackPanel();

            var topRow = new StackPanel { Orientation = Orientation.Horizontal };
            _stateDot = new Border();
            _stateDot.Width = 8; _stateDot.Height = 8;
            _stateDot.CornerRadius = new CornerRadius(4);
            _stateDot.Background = new SolidColorBrush(CInk3);
            _stateDot.VerticalAlignment = VerticalAlignment.Center;
            _stateDot.Margin = new Thickness(0, 0, 7, 0);
            topRow.Children.Add(_stateDot);

            _stateText = new TextBlock();
            _stateText.Text = "待机";
            _stateText.FontSize = 12;
            _stateText.FontWeight = FontWeights.SemiBold;
            _stateText.Foreground = new SolidColorBrush(CInk2);
            _stateText.VerticalAlignment = VerticalAlignment.Center;
            topRow.Children.Add(_stateText);
            st.Children.Add(topRow);

            _timerText = new TextBlock();
            _timerText.Text = "00:00";
            _timerText.FontFamily = new FontFamily("Consolas");
            _timerText.FontSize = 40;
            _timerText.FontWeight = FontWeights.SemiBold;
            _timerText.Foreground = new SolidColorBrush(CInk);
            _timerText.Margin = new Thickness(0, 10, 0, 0);
            st.Children.Add(_timerText);

            _countText = new TextBlock();
            _countText.Text = "0 个事件";
            _countText.FontSize = 11;
            _countText.Foreground = new SolidColorBrush(CInk3);
            _countText.Margin = new Thickness(0, 2, 0, 0);
            st.Children.Add(_countText);

            _hintText = new TextBlock();
            _hintText.Text = "正在查找游戏窗口…";
            _hintText.FontSize = 11;
            _hintText.TextWrapping = TextWrapping.Wrap;
            _hintText.Foreground = new SolidColorBrush(CInk3);
            _hintText.Margin = new Thickness(0, 12, 0, 0);
            st.Children.Add(_hintText);

            stateCard.Child = st;
            Grid.SetRow(stateCard, 1);
            root.Children.Add(stateCard);

            // ---- 最近记录 ----
            var logCard = new Border();
            logCard.Background = new SolidColorBrush(CCard);
            logCard.CornerRadius = new CornerRadius(14);
            logCard.BorderBrush = new SolidColorBrush(CLine);
            logCard.BorderThickness = new Thickness(1);
            logCard.Margin = new Thickness(16, 12, 16, 0);
            logCard.Padding = new Thickness(16, 12, 16, 12);

            var logStack = new StackPanel();
            var logHead = new TextBlock();
            logHead.Text = "最近记录";
            logHead.FontSize = 10;
            logHead.FontWeight = FontWeights.SemiBold;
            logHead.Foreground = new SolidColorBrush(CInk3);
            logHead.Margin = new Thickness(0, 0, 0, 8);
            logStack.Children.Add(logHead);

            _logText = new TextBlock();
            _logText.Text = "还没有记录";
            _logText.FontFamily = new FontFamily("Consolas");
            _logText.FontSize = 11;
            _logText.LineHeight = 20;
            _logText.Foreground = new SolidColorBrush(CInk2);
            logStack.Children.Add(_logText);

            logCard.Child = logStack;
            Grid.SetRow(logCard, 2);
            root.Children.Add(logCard);

            // ---- 按钮区 ----
            var foot = new StackPanel();
            foot.Margin = new Thickness(16, 12, 16, 16);

            _toggle = new Button();
            _toggle.Height = 46;
            _toggle.Content = "F9 开始录制";
            _toggle.FontSize = 13;
            _toggle.FontWeight = FontWeights.SemiBold;
            _toggle.Foreground = Brushes.White;
            _toggle.Background = new SolidColorBrush(CViolet);
            _toggle.BorderThickness = new Thickness(0);
            _toggle.Cursor = System.Windows.Input.Cursors.Hand;
            _toggle.Click += delegate { if (_recording) StopRecording(); else StartRecording(); };
            foot.Children.Add(_toggle);

            _save = new Button();
            _save.Height = 40;
            _save.Content = "保存脚本";
            _save.Margin = new Thickness(0, 8, 0, 0);
            _save.FontSize = 12;
            _save.Foreground = new SolidColorBrush(CViolet);
            _save.Background = new SolidColorBrush(CVioletSoft);
            _save.BorderThickness = new Thickness(0);
            _save.Cursor = System.Windows.Input.Cursors.Hand;
            _save.Click += delegate { SaveScript(); };
            foot.Children.Add(_save);

            var tip = new TextBlock();
            tip.Text = "热键：F9 开始 / F10 停止 · 保存位置：scripts 文件夹";
            tip.FontSize = 10;
            tip.Margin = new Thickness(0, 10, 0, 0);
            tip.HorizontalAlignment = HorizontalAlignment.Center;
            tip.Foreground = new SolidColorBrush(CInk3);
            foot.Children.Add(tip);

            Grid.SetRow(foot, 3);
            root.Children.Add(foot);

            Content = root;
        }

        // ================= 录制 =================

        private int NowMs() { return (int)(DateTime.UtcNow - _startAt).TotalMilliseconds; }

        private void StartRecording()
        {
            _events.Clear();
            _recording = true;
            _startAt = DateTime.UtcNow;
            _lastMoveT = -1000; _lastX = -9999; _lastY = -9999;
            _stateDot.Background = new SolidColorBrush(CRed);
            _stateText.Text = "录制中";
            _stateText.Foreground = new SolidColorBrush(CRed);
            _toggle.Content = "F10 停止录制";
            _toggle.Background = new SolidColorBrush(CRed);
            _timerText.Text = "00:00";
            _countText.Text = "0 个事件";
            _logText.Text = "录制中…";
        }

        private void StopRecording()
        {
            if (!_recording) return;
            _recording = false;
            _stateDot.Background = new SolidColorBrush(CGreen);
            _stateText.Text = "已停止";
            _stateText.Foreground = new SolidColorBrush(CGreen);
            _toggle.Content = "F9 开始录制";
            _toggle.Background = new SolidColorBrush(CViolet);
            _countText.Text = _events.Count + " 个事件，可保存";
            RenderEvents();
        }

        private void RenderEvents()
        {
            var sb = new StringBuilder();
            int start = Math.Max(0, _events.Count - 6);
            for (int i = start; i < _events.Count; i++)
            {
                var e = _events[i];
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(Fmt(e));
            }
            _logText.Text = sb.Length > 0 ? sb.ToString() : "还没有记录";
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

        private void AddEvent(string kind, int x, int y, int data, string key)
        {
            if (!_recording) return;
            var e = new RecEvent();
            e.T = NowMs();
            e.Kind = kind; e.X = x; e.Y = y; e.Data = data; e.Key = key;
            _events.Add(e);
            if (_events.Count <= 30) RenderEvents();
            _countText.Text = _events.Count + " 个事件";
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
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void StartTick()
        {
            _tick = new DispatcherTimer();
            _tick.Interval = TimeSpan.FromMilliseconds(150);
            _tick.Tick += delegate
            {
                if (!_recording) return;
                var ts = DateTime.UtcNow - _startAt;
                _timerText.Text = ((int)ts.TotalMinutes).ToString("00") + ":" + ts.Seconds.ToString("00");
                _countText.Text = _events.Count + " 个事件";
            };
            _tick.Start();
        }

        // ================= 保存 =================

        private void SaveScript()
        {
            if (_events.Count == 0)
            {
                _hintText.Text = "还没有录制内容，先按 F9 开始录制";
                return;
            }
            try
            {
                int steps = Save();
                _hintText.Text = "已保存 " + steps + " 步：" + _lastFile;
                _hintText.Foreground = new SolidColorBrush(CGreen);
                RenderEvents();
            }
            catch (Exception ex)
            {
                _hintText.Text = "保存失败：" + ex.Message;
                _hintText.Foreground = new SolidColorBrush(CRed);
            }
        }

        private string _lastFile = "";

        private int Save()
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

            string dir = Path.Combine(Program.AppDir, "scripts");
            Directory.CreateDirectory(dir);
            string id = "user-" + DateTime.Now.ToString("yyyyMMddHHmmss");
            _lastFile = id + ".mmap";
            string json = "{\n"
                + "  \"format\": \"mmap\",\n"
                + "  \"version\": 1,\n"
                + "  \"id\": \"" + id + "\",\n"
                + "  \"name\": \"自定义脚本 · " + DateTime.Now.ToString("MM-dd HH:mm") + "\",\n"
                + "  \"type\": \"自定义\",\n"
                + "  \"author\": \"MMRecorder\",\n"
                + "  \"description\": \"由 MMRecorder 录制生成，共 " + steps.Count + " 步。\",\n"
                + "  \"estMinutes\": 5,\n"
                + "  \"loop\": { \"times\": 1, \"intervalSec\": 5, \"onError\": \"retry\", \"retry\": 1 },\n"
                + "  \"steps\": [\n    " + string.Join(",\n    ", steps.ToArray()) + "\n  ]\n"
                + "}\n";
            File.WriteAllText(Path.Combine(dir, _lastFile), json, new UTF8Encoding(false));
            return steps.Count;
        }

        private static void AddWait(List<string> steps, int ms)
        {
            if (ms < 30) return;
            if (ms > 3000) ms = 3000;
            steps.Add("{\"op\":\"wait\",\"ms\":" + ms + "}");
        }
    }
}
