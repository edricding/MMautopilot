using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HermesLite
{
    /// <summary>
    /// 网络抓包 + TCP 重组 + 消息帧拆分（参考 Score2 的采集管线）。
    /// 依赖 lib\WinDivert.dll / WinDivert64.sys（需要管理员权限）。
    ///
    /// 帧格式（实测）: [消息类型 u32][长度 u32][数据体 len][MD5 4字节][1字节]
    /// </summary>
    public static class PacketSniffer
    {
        private const string Dll = "WinDivert.dll";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr h, string name);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi, SetLastError = true)]
        private delegate IntPtr OpenFn(string filter, int layer, short priority, ulong flags);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl, SetLastError = true)]
        private delegate bool RecvFn(IntPtr handle, IntPtr packet, uint packetLen, out uint recvLen, IntPtr addr);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl, SetLastError = true)]
        private delegate bool CloseFn(IntPtr handle);

        private static OpenFn _open;
        private static RecvFn _recv;
        private static CloseFn _close;
        private static bool _loaded;

        public static bool Available
        {
            get
            {
                if (_loaded) return true;
                try
                {
                    string dll = Path.Combine(MainWindow.AppDir, "driver", "WinDivert.dll");
                    if (!File.Exists(dll)) dll = Path.Combine(MainWindow.AppDir, "lib", "WinDivert.dll");
                    if (!File.Exists(dll)) return false;
                    IntPtr h = LoadLibrary(dll);
                    if (h == IntPtr.Zero) return false;
                    IntPtr a = GetProcAddress(h, "WinDivertOpen");
                    IntPtr b = GetProcAddress(h, "WinDivertRecv");
                    IntPtr c = GetProcAddress(h, "WinDivertClose");
                    if (a == IntPtr.Zero || b == IntPtr.Zero || c == IntPtr.Zero) return false;
                    _open = (OpenFn)Marshal.GetDelegateForFunctionPointer(a, typeof(OpenFn));
                    _recv = (RecvFn)Marshal.GetDelegateForFunctionPointer(b, typeof(RecvFn));
                    _close = (CloseFn)Marshal.GetDelegateForFunctionPointer(c, typeof(CloseFn));
                    _loaded = true;
                    return true;
                }
                catch { return false; }
            }
        }

        // ---------------- 运行时状态 ----------------
        private static IntPtr _handle = IntPtr.Zero;
        private static Thread _thread;
        private static volatile bool _running;
        private static StreamWriter _dump;
        private static readonly object _dumpLock = new object();

        /// <summary>每条重组后的消息回调（type, body）</summary>
        public static event Action<int, byte[]> Message;

        public static bool Running { get { return _running; } }
        public static string Filter = "tcp";
        public static long PacketsSeen;
        public static long FramesSeen;

        /// <summary>开始抓包；dumpPath 非空时把消息落盘便于离线分析。</summary>
        public static bool Start(string dumpPath)
        {
            if (_running) return true;
            if (!Available) { Program.L("抓包不可用：缺少 WinDivert.dll 或未以管理员身份运行"); return false; }

            // WINDIVERT_LAYER_NETWORK = 0, WINDIVERT_FLAG_SNIFF = 1（只读，不拦截）
            _handle = _open(Filter, 0, 0, 1);
            if (_handle == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                Program.L("WinDivertOpen 失败，错误码 " + err + "（1005=权限不足，需管理员）");
                return false;
            }

            try
            {
                if (!string.IsNullOrEmpty(dumpPath))
                {
                    _dump = new StreamWriter(dumpPath, false, Encoding.UTF8);
                    _dump.AutoFlush = true;
                }
            }
            catch { _dump = null; }

            _running = true;
            PacketsSeen = 0;
            FramesSeen = 0;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Start();
            Program.L("抓包已启动（WinDivert sniff）：" + Filter);
            return true;
        }

        public static void Stop()
        {
            _running = false;
            try { if (_thread != null) _thread.Join(1500); } catch { }
            if (_handle != IntPtr.Zero) { try { _close(_handle); } catch { } _handle = IntPtr.Zero; }
            lock (_dumpLock)
            {
                if (_dump != null) { try { _dump.Dispose(); } catch { } _dump = null; }
            }
            Program.L("抓包已停止：包=" + PacketsSeen + " 消息=" + FramesSeen);
        }

        // ---------------- 主循环 ----------------
        private static void Loop()
        {
            IntPtr pkt = Marshal.AllocHGlobal(65535);
            IntPtr addr = Marshal.AllocHGlobal(128);
            var streams = new Dictionary<string, Stream>();

            try
            {
                while (_running)
                {
                    uint recvLen = 0;
                    if (!_recv(_handle, pkt, 65535, out recvLen, addr))
                    {
                        Thread.Sleep(3);
                        continue;
                    }
                    if (recvLen < 40) continue;

                    byte[] buf = new byte[recvLen];
                    Marshal.Copy(pkt, buf, 0, (int)recvLen);
                    PacketsSeen++;

                    if ((buf[0] >> 4) != 4) continue;                 // 仅 IPv4
                    int ihl = (buf[0] & 0x0F) * 4;
                    if (buf.Length < ihl + 20) continue;
                    if (buf[9] != 6) continue;                        // 仅 TCP

                    int totalLen = (buf[2] << 8) | buf[3];
                    if (totalLen > buf.Length) totalLen = buf.Length;

                    string src = buf[12] + "." + buf[13] + "." + buf[14] + "." + buf[15];
                    string dst = buf[16] + "." + buf[17] + "." + buf[18] + "." + buf[19];
                    int sport = (buf[ihl] << 8) | buf[ihl + 1];
                    int dport = (buf[ihl + 2] << 8) | buf[ihl + 3];
                    uint seq = (uint)((buf[ihl + 4] << 24) | (buf[ihl + 5] << 16) | (buf[ihl + 6] << 8) | buf[ihl + 7]);
                    int doff = (buf[ihl + 12] >> 4) * 4;
                    int payloadStart = ihl + doff;
                    int payloadLen = totalLen - payloadStart;
                    if (payloadLen <= 0) continue;

                    bool syn = (buf[ihl + 13] & 0x02) != 0;
                    string key = src + ":" + sport + ">" + dst + ":" + dport;

                    Stream st;
                    if (!streams.TryGetValue(key, out st))
                    {
                        if (syn) continue;                 // 只是握手，忽略
                        st = new Stream();
                        streams[key] = st;
                        if (streams.Count > 64) streams.Clear();
                    }

                    st.Feed(seq, buf, payloadStart, payloadLen);
                    st.Drain();

                    for (int i = 0; i < st.Frames.Count; i++)
                    {
                        Frame f = st.Frames[i];
                        FramesSeen++;
                        DumpFrame(key, f);
                        var h = Message;
                        if (h != null) { try { h(f.Type, f.Body); } catch { } }
                    }
                    st.Frames.Clear();
                }
            }
            catch (Exception ex) { Program.L("抓包线程异常：" + ex.Message); }
            finally
            {
                Marshal.FreeHGlobal(pkt);
                Marshal.FreeHGlobal(addr);
            }
        }

        private static void DumpFrame(string flow, Frame f)
        {
            lock (_dumpLock)
            {
                if (_dump == null) return;
                try
                {
                    _dump.Write(DateTime.Now.ToString("HH:mm:ss.fff"));
                    _dump.Write("|");
                    _dump.Write(flow);
                    _dump.Write("|type=");
                    _dump.Write(f.Type);
                    _dump.Write("|len=");
                    _dump.Write(f.Body.Length);
                    _dump.Write("|");
                    _dump.Write(ToHex(f.Body));
                    _dump.WriteLine();
                }
                catch { }
            }
        }

        private static string ToHex(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 2);
            for (int i = 0; i < b.Length; i++) sb.Append(b[i].ToString("X2"));
            return sb.ToString();
        }

        // ---------------- TCP 流重组 ----------------
        private class Stream
        {
            public uint NextSeq;
            public bool Started;
            public readonly SortedDictionary<uint, byte[]> Buffer = new SortedDictionary<uint, byte[]>();
            public readonly List<Frame> Frames = new List<Frame>();
            private byte[] _pending = new byte[0];

            public void Feed(uint seq, byte[] src, int off, int len)
            {
                if (!Started) { NextSeq = seq; Started = true; }
                if (seq == NextSeq)
                {
                    byte[] d = new byte[len];
                    Array.Copy(src, off, d, 0, len);
                    Buffer[seq] = d;
                    return;                 // 由 Drain 统一推进 NextSeq
                }
                // 乱序/重复：先缓存，等补齐
                if ((int)(seq - NextSeq) > 0 && (int)(seq - NextSeq) < 200000)
                {
                    byte[] d = new byte[len];
                    Array.Copy(src, off, d, 0, len);
                    Buffer[seq] = d;
                }
            }

            public void Drain()
            {
                // 取所有已到序的数据
                byte[] chunk = _pending;
                while (Buffer.Count > 0)
                {
                    uint first = 0;
                    foreach (var k in Buffer.Keys) { first = k; break; }
                    if (first != NextSeq) break;
                    byte[] d = Buffer[first];
                    Buffer.Remove(first);
                    NextSeq = first + (uint)d.Length;
                    chunk = Concat(chunk, d);
                }
                _pending = chunk;
                SplitFrames();
            }

            private static byte[] Concat(byte[] a, byte[] b)
            {
                if (a.Length == 0) return b;
                byte[] r = new byte[a.Length + b.Length];
                Array.Copy(a, 0, r, 0, a.Length);
                Array.Copy(b, 0, r, a.Length, b.Length);
                return r;
            }

            /// <summary>按 [type u32][len u32][body len][tail] 拆帧</summary>
            private void SplitFrames()
            {
                int pos = 0;
                byte[] b = _pending;
                while (b.Length - pos >= 8)
                {
                    int type = BitConverter.ToInt32(b, pos);
                    int len = BitConverter.ToInt32(b, pos + 4);
                    // 合理性检查：类型在合理范围、长度不超过 256KB
                    if (type <= 0 || type > 0x7FFFFFFF || len < 0 || len > 262144) break;
                    int total = 8 + len + 5;
                    if (b.Length - pos < total) break;

                    byte[] body = new byte[len];
                    if (len > 0) Array.Copy(b, pos + 8, body, 0, len);
                    Frames.Add(new Frame(type, body));
                    pos += total;
                }
                if (pos > 0)
                {
                    byte[] rest = new byte[b.Length - pos];
                    Array.Copy(b, pos, rest, 0, rest.Length);
                    _pending = rest;
                }
            }
        }

        public class Frame
        {
            public int Type;
            public byte[] Body;
            public Frame(int t, byte[] b) { Type = t; Body = b; }
        }
    }
}
