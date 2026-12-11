using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Ellipse = System.Windows.Shapes.Ellipse;
using System.Windows.Threading;
using SD = System.Drawing;
using SDI = System.Drawing.Imaging;

namespace HermesLite
{
    // =====================================================================
    //  Win32 互操作
    // =====================================================================
    internal static class W32
    {
        public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll", SetLastError = true)] public static extern int SetWindowLong(IntPtr h, int idx, int val);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
        [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] public static extern IntPtr GetWindowDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT2 p);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
        [StructLayout(LayoutKind.Sequential)] public struct POINT2 { public int X, Y; }
        [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool repaint);
        [DllImport("user32.dll")] public static extern bool AdjustWindowRectEx(ref RECT r, int style, bool menu, int exStyle);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool altTab);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] public static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool Process32First(IntPtr snap, ref PROCESSENTRY32 pe);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool Process32Next(IntPtr snap, ref PROCESSENTRY32 pe);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }

        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_APPWINDOW = 0x00040000;
        public const int DWMWA_CLOAKED = 14;
        public const int DWMWA_CORNER = 33;
        public const uint PW_RENDERFULLCONTENT = 2;
        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE2 = -20;
        public const int WS_POPUP = unchecked((int)0x80000000);
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_THICKFRAME = 0x00040000;
        public const int WS_SYSMENU = 0x00080000;
        public const int WS_MINIMIZEBOX = 0x00020000;
        public const int WS_MAXIMIZEBOX = 0x00010000;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        public const uint SWP_NOMOVE = 0x0002, SWP_NOSIZE = 0x0001;
        public const int SW_RESTORE = 9;
    }

    // =====================================================================
    //  窗口条目（供列表绑定）
    // =====================================================================
    public class WindowInfo
    {
        public IntPtr Handle { get; set; }
        public string Title { get; set; }
        public string ProcessName { get; set; }
        public string ClassName { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int Rank { get; set; }

        public string Badge { get; set; }
        public Brush BadgeFg { get; set; }
        public Brush BadgeBg { get; set; }
        public Brush TileBrush { get; set; }
        public string Glyph { get; set; }

        public string SizeText { get { return Width + " × " + Height; } }
        public string HandleText { get { return "0x" + Handle.ToInt64().ToString("X8"); } }
    }

    // =====================================================================
    //  窗口扫描
    // =====================================================================
    internal static class Scanner
    {
        private static readonly string[] GameKeys = new string[]
        {
            "mabinogi", "玛奇", "瑪奇", "마비노기", "ldplayer", "雷电", "雷電",
            "mumu", "nox", "夜神", "bluestacks", "memu", "逍遥", "腾讯手游",
            "google play games", "模拟器", "emulator"
        };

        private static readonly string[] SkipClasses = new string[]
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Button", "SysShadow",
            "Windows.UI.Core.CoreWindow", "ApplicationFrameWindow", "TaskListThumbnailWnd"
        };

        private static SolidColorBrush Br(string v) { return (SolidColorBrush)new BrushConverter().ConvertFromString(v); }

        private static bool IsGame(string title, string proc)
        {
            string s = (title + " " + proc).ToLowerInvariant();
            for (int i = 0; i < GameKeys.Length; i++) if (s.IndexOf(GameKeys[i]) >= 0) return true;
            return false;
        }

        /// <summary>Toolhelp32 取进程名，比 Process.GetProcessById 更稳，不需要提权。</summary>
        private static Dictionary<uint, string> SnapshotProcesses()
        {
            Dictionary<uint, string> map = new Dictionary<uint, string>();
            try
            {
                Process[] all = Process.GetProcesses();
                for (int i = 0; i < all.Length; i++)
                {
                    try { map[(uint)all[i].Id] = all[i].ProcessName; }
                    catch { }
                }
            }
            catch { }

            IntPtr snap = W32.CreateToolhelp32Snapshot(0x00000002, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return map;
            try
            {
                W32.PROCESSENTRY32 pe = new W32.PROCESSENTRY32();
                pe.dwSize = (uint)Marshal.SizeOf(typeof(W32.PROCESSENTRY32));
                if (W32.Process32First(snap, ref pe))
                {
                    do
                    {
                        string name = pe.szExeFile;
                        if (!string.IsNullOrEmpty(name))
                        {
                            int dot = name.LastIndexOf('.');
                            if (dot > 0) name = name.Substring(0, dot);
                            map[pe.th32ProcessID] = name;
                        }
                        pe.dwSize = (uint)Marshal.SizeOf(typeof(W32.PROCESSENTRY32));
                    } while (W32.Process32Next(snap, ref pe));
                }
            }
            finally { W32.CloseHandle(snap); }
            return map;
        }

        public static List<WindowInfo> Scan(int ownPid)
        {
            List<WindowInfo> list = new List<WindowInfo>();
            Dictionary<uint, string> procMap = SnapshotProcesses();

            W32.EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                try
                {
                    if (!W32.IsWindowVisible(h)) return true;
                    int len = W32.GetWindowTextLength(h);
                    if (len <= 0) return true;

                    StringBuilder sb = new StringBuilder(len + 4);
                    W32.GetWindowText(h, sb, sb.Capacity);
                    string title = sb.ToString().Trim();
                    if (title.Length == 0) return true;

                    int ex = W32.GetWindowLong(h, W32.GWL_EXSTYLE);
                    if ((ex & W32.WS_EX_TOOLWINDOW) != 0 && (ex & W32.WS_EX_APPWINDOW) == 0) return true;

                    int cloaked = 0;
                    try { if (W32.DwmGetWindowAttribute(h, W32.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) return true; }
                    catch { }

                    StringBuilder cn = new StringBuilder(256);
                    W32.GetClassName(h, cn, cn.Capacity);
                    string cls = cn.ToString();
                    for (int i = 0; i < SkipClasses.Length; i++) if (cls == SkipClasses[i]) return true;

                    W32.RECT r;
                    if (!W32.GetWindowRect(h, out r)) return true;
                    int w = r.Right - r.Left, hh = r.Bottom - r.Top;
                    if (w < 420 || hh < 320) return true;

                    uint pid = 0;
                    W32.GetWindowThreadProcessId(h, out pid);
                    if ((int)pid == ownPid) return true;

                    string proc;
                    if (!procMap.TryGetValue(pid, out proc) || string.IsNullOrEmpty(proc)) proc = "pid:" + pid;

                    bool game = IsGame(title, proc);
                    WindowInfo wi = new WindowInfo();
                    wi.Handle = h;
                    wi.Title = title;
                    wi.ProcessName = proc;
                    wi.ClassName = cls;
                    wi.Width = w;
                    wi.Height = hh;
                    wi.Rank = game ? 0 : 1;
                    wi.Badge = game ? "游戏" : "窗口";
                    wi.BadgeFg = game ? Br("#5B21B6") : Br("#7B7394");
                    wi.BadgeBg = game ? Br("#EFE7FF") : Br("#F3F0F8");
                    wi.TileBrush = game
                        ? new LinearGradientBrush(Color.FromRgb(0x8B, 0x5C, 0xF6), Color.FromRgb(0x6D, 0x28, 0xD9), 45)
                        : new LinearGradientBrush(Color.FromRgb(0xC9, 0xC0, 0xE0), Color.FromRgb(0xA8, 0x9D, 0xC4), 45);
                    string baseText = string.IsNullOrEmpty(title) ? proc : title;
                    wi.Glyph = baseText.Length > 0 ? baseText.Substring(0, 1).ToUpperInvariant() : "?";
                    list.Add(wi);
                }
                catch { }
                return true;
            }, IntPtr.Zero);

            list.Sort(delegate(WindowInfo a, WindowInfo b)
            {
                if (a.Rank != b.Rank) return a.Rank.CompareTo(b.Rank);
                return b.Width.CompareTo(a.Width);
            });
            return list;
        }
    }

    // =====================================================================
    //  截图与画面特征
    // =====================================================================
    internal static class Cap
    {
        public static SD.Bitmap Capture(IntPtr hwnd, int maxW)
        {
            try
            {
                W32.RECT r;
                if (!W32.GetWindowRect(hwnd, out r)) return null;
                int w = r.Right - r.Left, h = r.Bottom - r.Top;
                if (w < 16 || h < 16) return null;

                SD.Bitmap bmp = new SD.Bitmap(w, h, SDI.PixelFormat.Format32bppArgb);
                bool ok = false;
                try
                {
                    using (SD.Graphics g = SD.Graphics.FromImage(bmp))
                    {
                        IntPtr hdc = g.GetHdc();
                        try { ok = W32.PrintWindow(hwnd, hdc, W32.PW_RENDERFULLCONTENT); }
                        finally { g.ReleaseHdc(hdc); }
                    }
                }
                catch { ok = false; }

                if (!ok || IsBlank(bmp))
                {
                    try
                    {
                        using (SD.Graphics g = SD.Graphics.FromImage(bmp))
                            g.CopyFromScreen(r.Left, r.Top, 0, 0, new SD.Size(w, h));
                    }
                    catch { }
                }

                if (maxW > 0 && w > maxW)
                {
                    int nw = maxW;
                    int nh = (int)Math.Max(1, (long)h * maxW / w);
                    SD.Bitmap small = new SD.Bitmap(bmp, new SD.Size(nw, nh));
                    bmp.Dispose();
                    bmp = small;
                }
                return bmp;
            }
            catch { return null; }
        }

        private static bool IsBlank(SD.Bitmap bmp)
        {
            try
            {
                int stepX = Math.Max(1, bmp.Width / 16);
                int stepY = Math.Max(1, bmp.Height / 16);
                int first = bmp.GetPixel(0, 0).ToArgb();
                for (int y = 0; y < bmp.Height; y += stepY)
                    for (int x = 0; x < bmp.Width; x += stepX)
                        if (bmp.GetPixel(x, y).ToArgb() != first) return false;
                return true;
            }
            catch { return false; }
        }

        public static BitmapSource ToSource(SD.Bitmap bmp)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, SDI.ImageFormat.Bmp);
                ms.Position = 0;
                BitmapImage bi = new BitmapImage();
                bi.BeginInit();
                bi.StreamSource = ms;
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
        }
    }

    public class ScreenSig
    {
        public double[] Grid = new double[64 * 3];   // 8x8 网格 RGB 均值
        public double[] Hist = new double[16 * 3];   // 16 bin 直方图
    }

    internal static class Vision
    {
        public static ScreenSig Compute(SD.Bitmap src)
        {
            ScreenSig s = new ScreenSig();
            if (src == null) return s;

            using (SD.Bitmap tiny = new SD.Bitmap(64, 64, SDI.PixelFormat.Format32bppArgb))
            {
                using (SD.Graphics g = SD.Graphics.FromImage(tiny))
                {
                    g.InterpolationMode = SD.Drawing2D.InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = SD.Drawing2D.PixelOffsetMode.HighQuality;
                    g.DrawImage(src, new SD.Rectangle(0, 0, 64, 64));
                }

                double[] sum = new double[64 * 3];
                for (int y = 0; y < 64; y++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        SD.Color c = tiny.GetPixel(x, y);
                        int cell = (y / 8) * 8 + (x / 8);
                        sum[cell * 3 + 0] += c.R;
                        sum[cell * 3 + 1] += c.G;
                        sum[cell * 3 + 2] += c.B;
                        s.Hist[c.R / 16 * 3 + 0] += 1;
                        s.Hist[c.G / 16 * 3 + 1] += 1;
                        s.Hist[c.B / 16 * 3 + 2] += 1;
                    }
                }
                for (int i = 0; i < 64 * 3; i++) s.Grid[i] = sum[i] / 64.0 / 255.0;
                double total = 64.0 * 64.0;
                for (int i = 0; i < 48; i++) s.Hist[i] = s.Hist[i] / total;
            }
            return s;
        }

        /// <summary>
        /// 在 area 区域里找模板 tpl（4 倍缩小粗搜 + 原图精修）。
        /// tolerance 是平均色差的容忍值（8~40，越小越严格）。
        /// </summary>
        public static bool FindTemplate(SD.Bitmap bmp, SD.Bitmap tpl, SD.Rectangle area, double tolerance)
        {
            if (bmp == null || tpl == null) return false;

            int ax = Math.Max(0, area.X);
            int ay = Math.Max(0, area.Y);
            int aw = Math.Min(bmp.Width - ax, area.Width);
            int ah = Math.Min(bmp.Height - ay, area.Height);
            if (aw < tpl.Width || ah < tpl.Height) return false;

            int dw = Math.Max(8, aw / 4), dh = Math.Max(8, ah / 4);
            using (SD.Bitmap small = new SD.Bitmap(dw, dh))
            using (SD.Graphics g = SD.Graphics.FromImage(small))
            {
                g.InterpolationMode = SD.Drawing2D.InterpolationMode.Bilinear;
                g.DrawImage(bmp, new SD.Rectangle(0, 0, dw, dh), ax, ay, aw, ah, SD.GraphicsUnit.Pixel);

                int tw = Math.Max(2, tpl.Width / 4), th = Math.Max(2, tpl.Height / 4);
                using (SD.Bitmap tsm = new SD.Bitmap(tw, th))
                using (SD.Graphics tg = SD.Graphics.FromImage(tsm))
                {
                    tg.InterpolationMode = SD.Drawing2D.InterpolationMode.Bilinear;
                    tg.DrawImage(tpl, 0, 0, tw, th);

                    int bx = -1, by = -1;
                    double best = 1e9;
                    for (int y = 0; y + th < dh; y += 2)
                    {
                        for (int x = 0; x + tw < dw; x += 2)
                        {
                            double d = 0;
                            int n = 0;
                            for (int ty = 0; ty < th; ty += 2)
                            {
                                for (int tx = 0; tx < tw; tx += 2)
                                {
                                    SD.Color a = small.GetPixel(x + tx, y + ty);
                                    SD.Color b = tsm.GetPixel(tx, ty);
                                    d += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
                                    n += 3;
                                }
                            }
                            if (n > 0) d /= n;
                            if (d < best) { best = d; bx = x; by = y; }
                        }
                    }
                    if (bx < 0) return false;

                    // 原图精修 ±10px
                    int cx0 = ax + bx * 4, cy0 = ay + by * 4;
                    for (int y = Math.Max(ay, cy0 - 10); y < Math.Min(ay + ah - tpl.Height, cy0 + 10); y++)
                    {
                        for (int x = Math.Max(ax, cx0 - 10); x < Math.Min(ax + aw - tpl.Width, cx0 + 10); x++)
                        {
                            double d = 0;
                            int n = 0;
                            for (int ty = 0; ty < tpl.Height; ty += 3)
                            {
                                for (int tx = 0; tx < tpl.Width; tx += 3)
                                {
                                    SD.Color a = bmp.GetPixel(x + tx, y + ty);
                                    SD.Color b = tpl.GetPixel(tx, ty);
                                    d += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
                                    n += 3;
                                }
                            }
                            if (n > 0 && d / n <= tolerance) return true;
                        }
                    }
                    return false;
                }
            }
        }

        public static double Compare(ScreenSig a, ScreenSig b, out double gridSim, out double histSim)
        {
            gridSim = 0; histSim = 0;
            if (a == null || b == null) return 0;

            double acc = 0;
            for (int i = 0; i < a.Grid.Length; i++) acc += Math.Abs(a.Grid[i] - b.Grid[i]);
            gridSim = 1.0 - acc / a.Grid.Length;
            if (gridSim < 0) gridSim = 0;

            double inter = 0, total = 0;
            for (int c = 0; c < 3; c++)
            {
                for (int bin = 0; bin < 16; bin++)
                {
                    double x = a.Hist[bin * 3 + c], y = b.Hist[bin * 3 + c];
                    inter += Math.Min(x, y);
                    total += Math.Max(x, y);
                }
            }
            histSim = total > 0 ? inter / total : 0;

            double v = 0.66 * gridSim + 0.34 * histSim;
            if (v < 0) v = 0; if (v > 1) v = 1;
            return v;
        }
    }

    // =====================================================================
    //  窗口定位高亮
    // =====================================================================
    public class HighlightWindow : Window
    {
        private DispatcherTimer _timer;

        public HighlightWindow(int left, int top, int width, int height)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            IsHitTestVisible = false;
            Left = left - 4;
            Top = top - 4;
            Width = Math.Max(20, width + 8);
            Height = Math.Max(20, height + 8);

            Grid root = new Grid();

            Border frame = new Border();
            frame.CornerRadius = new CornerRadius(10);
            frame.BorderThickness = new Thickness(2.5);
            SolidColorBrush br = new SolidColorBrush(Color.FromRgb(0x7C, 0x4D, 0xFF));
            frame.BorderBrush = br;
            frame.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Color.FromRgb(0x7C, 0x4D, 0xFF),
                BlurRadius = 28,
                ShadowDepth = 0,
                Opacity = 0.85
            };
            root.Children.Add(frame);

            Border chip = new Border();
            chip.Background = br;
            chip.CornerRadius = new CornerRadius(8);
            chip.Padding = new Thickness(10, 5, 10, 5);
            chip.HorizontalAlignment = HorizontalAlignment.Left;
            chip.VerticalAlignment = VerticalAlignment.Top;
            chip.Margin = new Thickness(10, 10, 0, 0);
            TextBlock tb = new TextBlock();
            tb.Text = "GAME WINDOW · 已定位";
            tb.Foreground = Brushes.White;
            tb.FontSize = 11;
            tb.FontFamily = new FontFamily("Cascadia Mono, Consolas");
            chip.Child = tb;
            root.Children.Add(chip);

            Content = root;

            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                int ex = W32.GetWindowLong(h, W32.GWL_EXSTYLE);
                W32.SetWindowLong(h, W32.GWL_EXSTYLE, ex | 0x00000020 | 0x08000000);
                W32.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010);
            };

            Loaded += delegate
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
                _timer = new DispatcherTimer();
                _timer.Interval = TimeSpan.FromMilliseconds(1500);
                _timer.Tick += delegate
                {
                    _timer.Stop();
                    DoubleAnimation fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(320));
                    fade.Completed += delegate { Close(); };
                    BeginAnimation(OpacityProperty, fade);
                };
                _timer.Start();
            };
        }

        private static SolidColorBrush Br(Color c) { return new SolidColorBrush(c); }
    
}
}
