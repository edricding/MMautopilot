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
    /// <summary>一个待采集的坐标点。</summary>
    public class CalibTarget
    {
        public string Key = "";        // 脚本里的 desc
        public string Name = "";       // 界面上显示的名字
        public int X = -1, Y = -1;     // 采到的客户端坐标
        public bool Done { get { return X >= 0 && Y >= 0; } }
        public int StepIndex = -1;     // 写回脚本时的 steps 下标
    }

    /// <summary>
    /// 坐标采集器：置顶小窗 + 全局热键。
    /// F8 记录当前鼠标位置（转成游戏窗口客户区坐标），F9 下一个目标，Esc 结束。
    /// 采集完可一键写回 .mmap 脚本里的对应 tap 步骤。
    /// </summary>
    public class CalibratorWindow : Window
    {
        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_NOREPEAT = 0x4000;
        private const int VK_F8 = 0x77, VK_F9 = 0x78, VK_ESCAPE = 0x1B;

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowLong(IntPtr hWnd, int index, IntPtr value);
        [DllImport("user32.dll")] private static extern IntPtr GetWindowLong(IntPtr hWnd, int index);

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }

        private readonly IntPtr _game;
        private readonly string _scriptId;
        private readonly List<CalibTarget> _targets = new List<CalibTarget>();
        private int _current = 0;
        private DispatcherTimer _tick;

        private TextBlock _live;
        private StackPanel _list;

        public CalibratorWindow(IntPtr gameHwnd, string scriptId, string scriptName)
        {
            _game = gameHwnd;
            _scriptId = scriptId;

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = 340;
            Height = 460;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF5, 0xFC));
            Title = "坐标采集";

            BuildTargets();
            BuildUi(scriptName);

            Loaded += delegate
            {
                PositionLeftOfGame();
                HookHotkeys();
                StartTick();
            };
            Closed += delegate { UnhookHotkeys(); };
        }

        // ---------------- 目标定义 ----------------

        private void BuildTargets()
        {
            _targets.Clear();
            _targets.Add(new CalibTarget { Key = "生活技能", Name = "左侧「生活技能」按钮" });
            _targets.Add(new CalibTarget { Key = "伐木", Name = "「伐木」图标" });
            _targets.Add(new CalibTarget { Key = "树木列表", Name = "树木列表中心（滚轮位置）" });
            _targets.Add(new CalibTarget { Key = "树木行", Name = "列表第一行的图片中心" });
            _targets.Add(new CalibTarget { Key = "尋找附近位置", Name = "「尋找附近位置」文字中心" });
            _current = 0;
        }

        // ---------------- 界面 ----------------

        private void BuildUi(string scriptName)
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 顶栏
            var bar = new Border();
            bar.Background = new SolidColorBrush(Color.FromRgb(0x6D, 0x3B, 0xF5));
            bar.Padding = new Thickness(14, 10, 10, 10);
            var barGrid = new Grid();
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = new TextBlock();
            title.Text = "坐标采集 · " + scriptName;
            title.Foreground = Brushes.White;
            title.FontSize = 12;
            title.FontWeight = FontWeights.SemiBold;
            title.VerticalAlignment = VerticalAlignment.Center;
            barGrid.Children.Add(title);

            var close = new Button();
            close.Content = "×";
            close.Width = 24; close.Height = 24;
            close.Foreground = Brushes.White;
            close.Background = Brushes.Transparent;
            close.BorderThickness = new Thickness(0);
            close.FontSize = 14;
            close.Cursor = System.Windows.Input.Cursors.Hand;
            close.Click += delegate { Close(); };
            Grid.SetColumn(close, 1);
            barGrid.Children.Add(close);

            bar.Child = barGrid;
            Grid.SetRow(bar, 0);
            root.Children.Add(bar);

            // 实时坐标
            var liveWrap = new Border();
            liveWrap.Padding = new Thickness(14, 10, 14, 8);
            var liveStack = new StackPanel();
            var liveCap = new TextBlock();
            liveCap.Text = "鼠标位置（游戏窗口内坐标）";
            liveCap.FontSize = 10;
            liveCap.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x92, 0xB0));
            _live = new TextBlock();
            _live.Text = "— , —";
            _live.FontFamily = new FontFamily("Consolas");
            _live.FontSize = 18;
            _live.FontWeight = FontWeights.SemiBold;
            _live.Foreground = new SolidColorBrush(Color.FromRgb(0x1E, 0x17, 0x33));
            liveStack.Children.Add(liveCap);
            liveStack.Children.Add(_live);
            liveWrap.Child = liveStack;
            Grid.SetRow(liveWrap, 1);
            root.Children.Add(liveWrap);

            // 目标列表
            var scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.Margin = new Thickness(10, 0, 10, 0);
            _list = new StackPanel();
            scroll.Content = _list;
            Grid.SetRow(scroll, 2);
            root.Children.Add(scroll);

            // 底部提示 + 按钮
            var foot = new Border();
            foot.Padding = new Thickness(12, 8, 12, 12);
            var footStack = new StackPanel();

            var hint = new TextBlock();
            hint.Text = "F8 记录当前点 · F9 下一个 · Esc 结束";
            hint.FontSize = 10;
            hint.Foreground = new SolidColorBrush(Color.FromRgb(0x63, 0x5B, 0x7C));
            hint.Margin = new Thickness(2, 0, 0, 8);
            footStack.Children.Add(hint);

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            row.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);

            var save = new Button();
            save.Content = "保存到脚本";
            save.Height = 34;
            save.Margin = new Thickness(0, 0, 4, 0);
            save.Background = new SolidColorBrush(Color.FromRgb(0x6D, 0x3B, 0xF5));
            save.Foreground = Brushes.White;
            save.BorderThickness = new Thickness(0);
            save.FontSize = 12;
            save.Cursor = System.Windows.Input.Cursors.Hand;
            save.Click += delegate { SaveAndClose(); };
            Grid.SetColumn(save, 0);
            row.Children.Add(save);

            var cancel = new Button();
            cancel.Content = "放弃";
            cancel.Height = 34;
            cancel.Margin = new Thickness(4, 0, 0, 0);
            cancel.Background = new SolidColorBrush(Color.FromRgb(0xF1, 0xEB, 0xFF));
            cancel.Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x27, 0xD6));
            cancel.BorderThickness = new Thickness(0);
            cancel.FontSize = 12;
            cancel.Cursor = System.Windows.Input.Cursors.Hand;
            cancel.Click += delegate { Close(); };
            Grid.SetColumn(cancel, 1);
            row.Children.Add(cancel);

            footStack.Children.Add(row);
            foot.Child = footStack;
            Grid.SetRow(foot, 3);
            root.Children.Add(foot);

            Content = root;
            RenderList();
        }

        private void RenderList()
        {
            if (_list == null) return;
            _list.Children.Clear();
            for (int i = 0; i < _targets.Count; i++)
            {
                var t = _targets[i];
                var card = new Border();
                card.CornerRadius = new CornerRadius(9);
                card.Margin = new Thickness(0, 3, 0, 3);
                card.Padding = new Thickness(10, 8, 10, 8);
                bool cur = i == _current;
                card.Background = cur
                    ? new SolidColorBrush(Color.FromRgb(0xF1, 0xEB, 0xFF))
                    : Brushes.White;
                card.BorderThickness = new Thickness(1);
                card.BorderBrush = cur
                    ? new SolidColorBrush(Color.FromRgb(0xDF, 0xD4, 0xFA))
                    : new SolidColorBrush(Color.FromRgb(0xE9, 0xE4, 0xF6));

                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var st = new StackPanel();
                var name = new TextBlock();
                name.Text = t.Name;
                name.FontSize = 11;
                name.Foreground = new SolidColorBrush(Color.FromRgb(0x1E, 0x17, 0x33));
                name.TextWrapping = TextWrapping.Wrap;
                var val = new TextBlock();
                val.Text = t.Done ? ("(" + t.X + ", " + t.Y + ")") : "未采集";
                val.FontSize = 10;
                val.Margin = new Thickness(0, 2, 0, 0);
                val.FontFamily = new FontFamily("Consolas");
                val.Foreground = t.Done
                    ? new SolidColorBrush(Color.FromRgb(0x0E, 0x9B, 0x6C))
                    : new SolidColorBrush(Color.FromRgb(0x9A, 0x92, 0xB0));
                st.Children.Add(name);
                st.Children.Add(val);
                g.Children.Add(st);

                if (t.Done)
                {
                    var chk = new TextBlock();
                    chk.Text = "✓";
                    chk.FontSize = 14;
                    chk.Foreground = new SolidColorBrush(Color.FromRgb(0x0E, 0x9B, 0x6C));
                    chk.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(chk, 1);
                    g.Children.Add(chk);
                }

                card.Child = g;
                int idx = i;
                card.MouseLeftButtonUp += delegate { _current = idx; RenderList(); };
                _list.Children.Add(card);
            }
        }

        // ---------------- 位置 / 热键 / 刷新 ----------------

        private void PositionLeftOfGame()
        {
            try
            {
                RECT r;
                if (!GetClientRect(_game, out r)) return;
                POINT p = new POINT();
                ClientToScreen(_game, ref p);
                double wk = 1260.0 / Math.Max(1, SystemParameters.PrimaryScreenWidth);
                double left = p.X - (Width + 16);
                double top = p.Y + 40;
                if (left < 4) left = p.X + (r.R - r.L) + 16;
                if (left + Width > SystemParameters.VirtualScreenWidth) left = SystemParameters.VirtualScreenWidth - Width - 8;
                Left = left;
                Top = top;
            }
            catch { }
        }

        private void HookHotkeys()
        {
            try
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(h).AddHook(WndProc);
                RegisterHotKey(h, 1, MOD_NOREPEAT, VK_F8);
                RegisterHotKey(h, 2, MOD_NOREPEAT, VK_F9);
                RegisterHotKey(h, 3, MOD_NOREPEAT, VK_ESCAPE);
            }
            catch { }
        }

        private void UnhookHotkeys()
        {
            try
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                UnregisterHotKey(h, 1);
                UnregisterHotKey(h, 2);
                UnregisterHotKey(h, 3);
            }
            catch { }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == 1) CaptureCurrent();
                else if (id == 2) NextTarget();
                else if (id == 3) Close();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void StartTick()
        {
            _tick = new DispatcherTimer();
            _tick.Interval = TimeSpan.FromMilliseconds(90);
            _tick.Tick += delegate
            {
                try
                {
                    POINT p;
                    if (!GetCursorPos(out p)) return;
                    POINT c = p;
                    ScreenToClient(_game, ref c);
                    _live.Text = c.X + " , " + c.Y;
                }
                catch { }
            };
            _tick.Start();
        }

        private void NextTarget()
        {
            _current = (_current + 1) % Math.Max(1, _targets.Count);
            RenderList();
        }

        private void CaptureCurrent()
        {
            try
            {
                POINT p;
                if (!GetCursorPos(out p)) return;
                POINT c = p;
                ScreenToClient(_game, ref c);
                if (_current < 0 || _current >= _targets.Count) return;
                var t = _targets[_current];
                t.X = c.X;
                t.Y = c.Y;
                RenderList();
                _current = Math.Min(_current + 1, _targets.Count - 1);
                RenderList();
            }
            catch { }
        }

        private void SaveAndClose()
        {
            try
            {
                int n = Program.SaveCalibration(_scriptId, _targets);
                Program.L("calib: saved " + n + " points to " + _scriptId);
            }
            catch (Exception ex)
            {
                Program.L("calib save failed: " + ex.Message);
            }
            Close();
        }
    }
}
