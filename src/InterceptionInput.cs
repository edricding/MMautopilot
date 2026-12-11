using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace HermesLite
{
    /// <summary>
    /// 驱动级鼠标注入（Interception）。这不是 SendInput，是在驱动层产生
    /// 和真实鼠标完全一样的输入报告，游戏无法区分。
    /// 需要先安装 Interception 驱动（install-interception.exe /install，管理员）。
    /// </summary>
    public static class InterceptionInput
    {
        private const string Dll = "interception.dll";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string path);

        /// <summary>interception.dll 不能放 exe 同目录（会让 WebView2 初始化崩溃），
        /// 所以放在 driver 子目录，用完整路径按需加载。</summary>
        private static bool _loaded;
        private static bool EnsureLoaded()
        {
            if (_loaded) return true;
            try
            {
                string p = System.IO.Path.Combine(MainWindow.AppDir, "driver", "interception.dll");
                if (!System.IO.File.Exists(p)) return false;
                IntPtr h = LoadLibrary(p);
                _loaded = h != IntPtr.Zero;
                if (!_loaded) Program.L("LoadLibrary(interception) 失败 " + Marshal.GetLastWin32Error());
                return _loaded;
            }
            catch { return false; }
        }

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr interception_create_context();

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern void interception_destroy_context(IntPtr context);

        // 注意：第二个参数是函数指针 InterceptionPredicate，不是 ushort。
        // 我们只发送事件、不接收，所以不调用它（接受时才会用到）。
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern void interception_set_filter(IntPtr context, IntPtr predicate, ushort filter);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int interception_send(IntPtr context, int device, IntPtr stroke, uint nstroke);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int interception_is_mouse(int device);

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseStroke
        {
            public ushort state;
            public ushort flags;
            public short rolling;
            public int x;
            public int y;
            public uint information;
        }

        private const ushort FILTER_MOUSE_ALL = 0xFFFF;
        private const int MOUSE_DEVICE = 11;          // INTERCEPTION_MOUSE(0) = 10 + 0 + 1
        private const ushort ST_LEFT_DOWN = 0x001;
        private const ushort ST_LEFT_UP = 0x002;
        private const ushort ST_MOVE = 0x000;
        private const ushort FLAG_ABSOLUTE = 0x001;

        private static IntPtr _ctx = IntPtr.Zero;
        private static bool _tried;

        public static bool Available
        {
            get
            {
                if (_tried) return _ctx != IntPtr.Zero;
                _tried = true;
                if (!EnsureLoaded()) return false;
                try
                {
                    _ctx = interception_create_context();
                    // 不调用 interception_set_filter：我们只负责发送，不需要接收过滤
                }
                catch (Exception ex) { Program.L("interception 不可用: " + ex.Message); _ctx = IntPtr.Zero; }
                return _ctx != IntPtr.Zero;
            }
        }

        private static int AbsX(int screenX, int vLeft, int vWidth)
        {
            long v = (long)(screenX - vLeft) * 65535 / Math.Max(1, vWidth - 1);
            return (int)Math.Max(0, Math.Min(65535, v));
        }

        private static void Send(ushort state, int ax, int ay)
        {
            MouseStroke s = new MouseStroke();
            s.state = state;
            s.flags = FLAG_ABSOLUTE;
            s.rolling = 0;
            s.x = ax;
            s.y = ay;
            s.information = 0;

            int size = Marshal.SizeOf(typeof(MouseStroke));
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(s, buf, false);
                interception_send(_ctx, MOUSE_DEVICE, buf, 1);
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        /// <summary>在窗口客户区坐标 (x,y) 做一次驱动级点击。</summary>
        public static bool Click(IntPtr hwnd, int clientX, int clientY)
        {
            if (!Available) return false;

            W32.POINT2 p;
            p.X = clientX; p.Y = clientY;
            if (!W32.ClientToScreen(hwnd, ref p)) return false;

            // Interception 的绝对坐标是按「主显示器」换算的（不是虚拟桌面），
            // 用错范围会导致点击位置横向偏移。
            int width = W32.GetSystemMetrics(0);    // SM_CXSCREEN
            int height = W32.GetSystemMetrics(1);   // SM_CYSCREEN
            int ax = AbsX(p.X, 0, width);
            int ay = AbsX(p.Y, 0, height);

            Send(0, ax, ay);            // 先移动到目标
            Thread.Sleep(40);
            Send(ST_LEFT_DOWN, ax, ay);
            Thread.Sleep(50);
            Send(ST_LEFT_UP, ax, ay);
            Program.L("interception click screen " + p.X + "," + p.Y);
            return true;
        }

        /// <summary>驱动级滑动：从 (x1,y1) 拖到 (x2,y2)，持续 ms 毫秒（中间插值移动）。</summary>
        public static bool Swipe(IntPtr hwnd, int x1, int y1, int x2, int y2, int ms)
        {
            if (!Available) return false;
            if (ms < 60) ms = 60;

            W32.POINT2 a, b;
            a.X = x1; a.Y = y1;
            b.X = x2; b.Y = y2;
            if (!W32.ClientToScreen(hwnd, ref a)) return false;
            if (!W32.ClientToScreen(hwnd, ref b)) return false;

            int width = W32.GetSystemMetrics(0);
            int height = W32.GetSystemMetrics(1);
            int ax1 = AbsX(a.X, 0, width), ay1 = AbsX(a.Y, 0, height);
            int ax2 = AbsX(b.X, 0, width), ay2 = AbsX(b.Y, 0, height);

            Send(0, ax1, ay1);
            Thread.Sleep(30);
            Send(ST_LEFT_DOWN, ax1, ay1);
            Thread.Sleep(25);

            int steps = Math.Max(4, ms / 25);
            for (int i = 1; i <= steps; i++)
            {
                double t = (double)i / steps;
                int mx = (int)(ax1 + (ax2 - ax1) * t);
                int my = (int)(ay1 + (ay2 - ay1) * t);
                Send(ST_MOVE, mx, my);
                Thread.Sleep(ms / steps);
            }

            Thread.Sleep(20);
            Send(ST_LEFT_UP, ax2, ay2);
            Program.L("interception swipe " + a.X + "," + a.Y + " -> " + b.X + "," + b.Y);
            return true;
        }

        public static void Dispose()
        {
            if (_ctx != IntPtr.Zero) { try { interception_destroy_context(_ctx); } catch { } _ctx = IntPtr.Zero; }
        }
    }
}
