using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Web.Script.Serialization;

namespace HermesLite
{
    /// <summary>录制到的一条输入事件。</summary>
    public class RecEvent
    {
        public int T;          // 相对开始录制的毫秒
        public string Kind;    // move / down / up / wheel / keydown / keyup
        public int X, Y;       // 游戏客户区坐标（move/down/up/wheel）
        public int Data;       // wheel delta / 按键 vk
        public string Key;     // 按键字符
    }

    /// <summary>
    /// 鼠标键盘录制器：F9 开始、F10 停止、F11 保存成 .mmap。
    /// 用 WH_MOUSE_LL / WH_KEYBOARD_LL 全局钩子，游戏窗口内的输入都能录到。
    /// </summary>
    public class RecorderWindow : Window
    {
        private const int WH_MOUSE_LL = 14, WH_KEYBOARD_LL = 13;
        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_NOREPEAT = 0x4000;
        private const int VK_F9 = 0x78, VK_F10 = 0x79, VK_F11 = 0x7A;

        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hMod, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] private static extern short GetKeyState(int vk);

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr extra; }

        private readonly IntPtr _game;
        private readonly string _scriptId;
        private HookProc _mouseProc, _keyProc;
        private IntPtr _mouseHook, _keyHook;
        private bool _recording;
        private DateTime _startAt;
        private readonly List<RecEvent> _events = new List<RecEvent>();
        private int _lastMoveT = -1000, _lastX = -9999, _lastY = -9999;

        private TextBlock _status, _counter, _elapsedTb;
        private Button _btnStart, _btnStop, _btnSave;
        private DispatcherTimer _tick;

        public RecorderWindow(IntPtr gameHwnd, string scriptId, string scriptName)
        {
            _game = gameHwnd;
            _scriptId = scriptId;

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = 330;
            Height = 300;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF5, 0xFC));
            Title = "自定义脚本录制";

            BuildUi(scriptName);

            Loaded += delegate
            {
                PositionLeftOfGame();
                HookHotkeys();
                _mouseProc = MouseHook;
                _keyProc = KeyHook;
                IntPtr mod = GetModuleHandle(null);
                _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, mod, 0);
                _keyHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, mod, 0);
                StartTick();
            };
            Closed += delegate
            {
                try { if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook); } catch { }
                try { if (_keyHook != IntPtr.Zero) UnhookWindowsHookEx(_keyHook); } catch { }
                UnhookHotkeys();
            };
        }

        // ---------------- UI ----------------

        private void BuildUi(string scriptName)
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var bar = new Border();
            bar.Background = new SolidColorBrush(Color.FromRgb(0x6D, 0x3B, 0xF5));
            bar.Padding = new Thickness(14, 10, 10, 10);
            var bg = new Grid();
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new TextBlock();
            t.Text = "自定义脚本 · " + scriptName;
            t.Foreground = Brushes.White;
            t.FontSize = 12;
            t.FontWeight = FontWeights.SemiBold;
            t.VerticalAlignment = VerticalAlignment.Center;
            bg.Children.Add(t);
            var x = new Button();
            x.Content = "×"; x.Width = 24; x.Height = 24;
            x.Foreground = Brushes.White; x.Background = Brushes.Transparent;
            x.BorderThickness = new Thickness(0); x.FontSize = 14;
            x.Cursor = System.Windows.Input.Cursors.Hand;
            x.Click += delegate { Close(); };
            Grid.SetColumn(x, 1);
            bg.Children.Add(x);
            bar.Child = bg;
            Grid.SetRow(bar, 0);
            root.Children.Add(bar);

            // 状态区
            var info = new Border();
            info.Padding = new Thickness(14, 12, 14, 10);
            var st = new StackPanel();
            _status = new TextBlock();
            _status.Text = "待开始 · 按 F9 开始录制";
            _status.FontSize = 12;
            _status.FontWeight = FontWeights.SemiBold;
            _status.Foreground = new SolidColorBrush(Color.FromRgb(0x1E, 0x17, 0x33));
            _counter = new TextBlock();
            _counter.Text = "0 个事件";
            _counter.FontSize = 10;
            _counter.Margin = new Thickness(0, 4, 0, 0);
            _counter.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x92, 0xB0));
            _elapsedTb = new TextBlock();
            _elapsedTb.Text = "00:00";
            _elapsedTb.FontSize = 24;
            _elapsedTb.Margin = new Thickness(0, 8, 0, 0);
            _elapsedTb.FontFamily = new FontFamily("Consolas");
            _elapsedTb.FontWeight = FontWeights.SemiBold;
            _elapsedTb.Foreground = new SolidColorBrush(Color.FromRgb(0x6D, 0x3B, 0xF5));
            st.Children.Add(_status);
            st.Children.Add(_counter);
            st.Children.Add(_elapsedTb);
            info.Child = st;
            Grid.SetRow(info, 1);
            root.Children.Add(info);

            // 提示
            var tip = new TextBlock();
            tip.Text = "录制期间的游戏鼠标移动、点击、滚轮、按键都会记录，\n并换算成游戏窗口内坐标。按 F10 停止，F11 保存。";
            tip.FontSize = 10;
            tip.LineHeight = 18;
            tip.Margin = new Thickness(14, 0, 14, 0);
            tip.TextWrapping = TextWrapping.Wrap;
            tip.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x92, 0xB0));
            Grid.SetRow(tip, 2);
            root.Children.Add(tip);

            // 按钮
            var foot = new Border();
            foot.Padding = new Thickness(12, 8, 12, 12);
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            row.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
            row.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);

            _btnStart = MakeBtn("开始", new SolidColorBrush(Color.FromRgb(0x0E, 0x9B, 0x6C)), Brushes.White);
            _btnStart.Click += delegate { StartRecording(); };
            Grid.SetColumn(_btnStart, 0);
            row.Children.Add(_btnStart);

            _btnStop = MakeBtn("停止", new SolidColorBrush(Color.FromRgb(0xD5, 0x38, 0x4A)), Brushes.White);
            _btnStop.IsEnabled = false;
            _btnStop.Click += delegate { StopRecording(); };
            Grid.SetColumn(_btnStop, 1);
            row.Children.Add(_btnStop);

            _btnSave = MakeBtn("保存脚本", new SolidColorBrush(Color.FromRgb(0xF1, 0xEB, 0xFF)), new SolidColorBrush(Color.FromRgb(0x55, 0x27, 0xD6)));
            _btnSave.IsEnabled = false;
            _btnSave.Click += delegate { SaveScript(); };
            Grid.SetColumn(_btnSave, 2);
            row.Children.Add(_btnSave);

            foot.Child = row;
            Grid.SetRow(foot, 3);
            root.Children.Add(foot);

            Content = root;
        }

        private Button MakeBtn(string text, Brush bg, Brush fg)
        {
            var b = new Button();
            b.Content = text;
            b.Height = 34;
            b.Margin = new Thickness(3, 0, 3, 0);
            b.Background = bg;
            b.Foreground = fg;
            b.BorderThickness = new Thickness(0);
            b.FontSize = 12;
            b.Cursor = System.Windows.Input.Cursors.Hand;
            return b;
        }

        private void PositionLeftOfGame()
        {
            try
            {
                RECT r;
                if (!GetClientRect(_game, out r)) return;
                POINT p = new POINT();
                ClientToScreenSafe(ref p);
                double left = p.X - (Width + 16);
                if (left < 4) left = p.X + (r.R - r.L) + 16;
                Left = left;
                Top = p.Y + 60;
            }
            catch { }
        }

        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
        private void ClientToScreenSafe(ref POINT p) { try { ClientToScreen(_game, ref p); } catch { } }

        // ---------------- 录制控制 ----------------

        private void StartRecording()
        {
            _events.Clear();
            _recording = true;
            _startAt = DateTime.UtcNow;
            _status.Text = "● 录制中 · F10 停止";
            _status.Foreground = new SolidColorBrush(Color.FromRgb(0xD5, 0x38, 0x4A));
            _btnStart.IsEnabled = false; _btnStop.IsEnabled = true; _btnSave.IsEnabled = false;
        }

        private void StopRecording()
        {
            if (!_recording) return;
            _recording = false;
            _status.Text = "已停止 · F11 保存脚本";
            _status.Foreground = new SolidColorBrush(Color.FromRgb(0x0E, 0x9B, 0x6C));
            _btnStart.IsEnabled = true; _btnStop.IsEnabled = false;
            _btnSave.IsEnabled = _events.Count > 0;
            _counter.Text = _events.Count + " 个事件";
        }

        private int NowMs()
        {
            return (int)(DateTime.UtcNow - _startAt).TotalMilliseconds;
        }

        private void AddEvent(string kind, int x, int y, int data, string key)
        {
            if (!_recording) return;
            var e = new RecEvent();
            e.T = NowMs();
            e.Kind = kind;
            e.X = x; e.Y = y;
            e.Data = data;
            e.Key = key;
            _events.Add(e);
        }

        private void ToClient(ref POINT p)
        {
            try { ScreenToClient(_game, ref p); } catch { }
        }

        // ---------------- 钩子 ----------------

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
                    if (msg == 0x0200)          // WM_MOUSEMOVE
                    {
                        int t = NowMs();
                        if (t - _lastMoveT >= 40 && (Math.Abs(p.X - _lastX) > 6 || Math.Abs(p.Y - _lastY) > 6))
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
                    // 录制热键本身不录进去
                    if (vk == VK_F9 || vk == VK_F10 || vk == VK_F11) return CallNextHookEx(_keyHook, code, wParam, lParam);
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

        // ---------------- 热键 ----------------

        private void HookHotkeys()
        {
            try
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(h).AddHook(WndProc);
                RegisterHotKey(h, 11, MOD_NOREPEAT, VK_F9);
                RegisterHotKey(h, 12, MOD_NOREPEAT, VK_F10);
                RegisterHotKey(h, 13, MOD_NOREPEAT, VK_F11);
            }
            catch { }
        }

        private void UnhookHotkeys()
        {
            try
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                UnregisterHotKey(h, 11);
                UnregisterHotKey(h, 12);
                UnregisterHotKey(h, 13);
            }
            catch { }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == 11) StartRecording();
                else if (id == 12) StopRecording();
                else if (id == 13) SaveScript();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void StartTick()
        {
            _tick = new DispatcherTimer();
            _tick.Interval = TimeSpan.FromMilliseconds(200);
            _tick.Tick += delegate
            {
                if (!_recording) return;
                var ts = DateTime.UtcNow - _startAt;
                _elapsedTb.Text = ((int)ts.TotalMinutes).ToString("00") + ":" + ts.Seconds.ToString("00");
                _counter.Text = _events.Count + " 个事件";
            };
            _tick.Start();
        }

        // ---------------- 生成脚本 ----------------

        /// <summary>把录制事件编译成 .mmap 的 steps 并写入 scripts 目录。</summary>
        private void SaveScript()
        {
            if (_events.Count == 0) { _status.Text = "没有可保存的内容"; return; }
            try
            {
                int saved = Program.SaveRecording(_events, _scriptId);
                _status.Text = "已保存 " + saved + " 步到脚本库";
                _status.Foreground = new SolidColorBrush(Color.FromRgb(0x0E, 0x9B, 0x6C));
                _btnSave.IsEnabled = false;
            }
            catch (Exception ex)
            {
                _status.Text = "保存失败：" + ex.Message;
                _status.Foreground = new SolidColorBrush(Color.FromRgb(0xD5, 0x38, 0x4A));
            }
        }
    }
}
