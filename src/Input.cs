using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace HermesLite
{
    /// <summary>
    /// 输入层：
    ///  · PostMessage —— 窗口消息（不需要前台，但多数游戏不认）
    ///  · mouse_event —— 老式系统输入
    ///  · SendInput   —— 新式系统输入（微软推荐，部分游戏只过滤老的 mouse_event）
    /// </summary>
    public static class Input
    {
        private const uint WM_LBUTTONDOWN = 0x0201;
        private const uint WM_LBUTTONUP = 0x0202;
        private const uint WM_KEYDOWN = 0x0100;
        private const uint WM_KEYUP = 0x0101;
        private const int VK_ESCAPE = 0x1B;

        [DllImport("user32.dll")] private static extern IntPtr PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public MOUSEINPUT mi;
        }

        private const uint INPUT_MOUSE = 0;
        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_LEFTDOWN_ = MOUSEEVENTF_LEFTDOWN;
        private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;

        private static IntPtr XY(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }

        public static void Click(IntPtr hwnd, int x, int y)
        {
            PostMessage(hwnd, WM_LBUTTONDOWN, (IntPtr)1, XY(x, y));
            Thread.Sleep(30);
            PostMessage(hwnd, WM_LBUTTONUP, IntPtr.Zero, XY(x, y));
            Program.L("click client " + x + "," + y);
        }

        public static void Key(IntPtr hwnd, int vk)
        {
            PostMessage(hwnd, WM_KEYDOWN, (IntPtr)vk, IntPtr.Zero);
            Thread.Sleep(30);
            PostMessage(hwnd, WM_KEYUP, (IntPtr)vk, IntPtr.Zero);
        }

        public static void Esc(IntPtr hwnd) { Key(hwnd, VK_ESCAPE); }

        public static void RealKey(byte vk)
        {
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            Thread.Sleep(40);
            keybd_event(vk, 0, 2, UIntPtr.Zero);
        }

        public static void RealEsc() { RealKey((byte)VK_ESCAPE); }

        /// <summary>
        /// 真实键盘输入（带扫描码）：游戏用 Raw Input / DirectInput 时只认这种，
        /// PostMessage 和没有扫描码的 keybd_event 都可能被忽略。
        /// </summary>
        public static void RealKeyEx(int vk)
        {
            byte scan = (byte)MapVirtualKey((uint)vk, 0);
            keybd_event((byte)vk, scan, 0, UIntPtr.Zero);
            Thread.Sleep(60);
            keybd_event((byte)vk, scan, 2, UIntPtr.Zero);   // KEYEVENTF_KEYUP
            Thread.Sleep(30);
        }

        /// <summary>老式：mouse_event 点击（物理坐标）。</summary>
        public static void RealClick(IntPtr hwnd, int x, int y)
        {
            POINT p = new POINT();
            p.X = x; p.Y = y;
            ClientToScreen(hwnd, ref p);
            SetCursorPos(p.X, p.Y);
            Thread.Sleep(40);
            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
            Thread.Sleep(40);
            mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            Program.L("real click screen " + p.X + "," + p.Y);
        }

        /// <summary>新式：SendInput 点击（绝对坐标，走系统输入队列）。</summary>
        public static void SendInputClick(IntPtr hwnd, int x, int y)
        {
            POINT p = new POINT();
            p.X = x; p.Y = y;
            ClientToScreen(hwnd, ref p);

            int vLeft = GetSystemMetrics(76);   // SM_XVIRTUALSCREEN
            int vTop = GetSystemMetrics(77);    // SM_YVIRTUALSCREEN
            int vWidth = GetSystemMetrics(78);  // SM_CXVIRTUALSCREEN
            int vHeight = GetSystemMetrics(79); // SM_CYVIRTUALSCREEN

            int nx = (int)((long)(p.X - vLeft) * 65535 / Math.Max(1, vWidth - 1));
            int ny = (int)((long)(p.Y - vTop) * 65535 / Math.Max(1, vHeight - 1));

            INPUT[] inputs = new INPUT[3];

            inputs[0].type = INPUT_MOUSE;
            inputs[0].mi.dx = nx;
            inputs[0].mi.dy = ny;
            inputs[0].mi.dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;

            inputs[1].type = INPUT_MOUSE;
            inputs[1].mi.dx = nx;
            inputs[1].mi.dy = ny;
            inputs[1].mi.dwFlags = MOUSEEVENTF_LEFTDOWN | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;

            inputs[2].type = INPUT_MOUSE;
            inputs[2].mi.dx = nx;
            inputs[2].mi.dy = ny;
            inputs[2].mi.dwFlags = MOUSEEVENTF_LEFTUP | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;

            uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
            Program.L("sendinput click screen " + p.X + "," + p.Y + " sent=" + sent);
            Thread.Sleep(60);
        }

        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    }
}
