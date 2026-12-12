using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace HermesLite
{
    /// <summary>
    /// 极简 HTTP 服务端（TcpListener 手写，不需要管理员权限 / URLACL）。
    /// 专为 M5Stack Cardputer 这类只能发简单 HTTP 的设备设计：
    ///
    ///   GET  /status                    纯文本一行状态（最小报文）
    ///   GET  /api/status                JSON 状态
    ///   GET  /api/cmd?c=start&amp;task=dungeon-farm&amp;k=TOKEN
    ///   GET  /api/cmd?c=stop|pause|resume|scan|bind|detect&amp;k=TOKEN
    ///   GET  /                         接口说明
    /// </summary>
    public class ApiServer : IDisposable
    {
        private TcpListener _listener;
        private Thread _thread;
        private volatile bool _running;

        public string Token { get; private set; }
        public int Port { get; private set; }
        public bool IsRunning { get { return _running; } }

        public Func<string> StatusProvider;
        public Func<string> PlainProvider;
        public Func<string, string, string> CommandHandler;
        public Func<byte[]> PreviewProvider;   // /api/preview：绑定窗口截图（PNG）
        public Func<Dictionary<string, string>, string> RcHandler;   // /api/rc/*：精简远程控制
        public Action<string> Logged;

        public string SeedToken;

        public bool Start(int preferredPort, out int actualPort)
        {
            actualPort = 0;
            Token = string.IsNullOrEmpty(SeedToken) ? ("hms-" + Guid.NewGuid().ToString("N").Substring(0, 6)) : SeedToken;

            for (int p = preferredPort; p < preferredPort + 8; p++)
            {
                try
                {
                    TcpListener l = new TcpListener(IPAddress.Any, p);
                    l.Start();
                    _listener = l;
                    Port = p;
                    actualPort = p;
                    _running = true;
                    _thread = new Thread(Loop);
                    _thread.IsBackground = true;
                    _thread.Name = "hermes-api";
                    _thread.Start();
                    Emit("api.listen  " + LocalIp() + ":" + p);
                    return true;
                }
                catch { }
            }
            Emit("api.fail  端口被占用");
            return false;
        }

        private void Loop()
        {
            while (_running)
            {
                TcpClient client = null;
                try { client = _listener.AcceptTcpClient(); }
                catch { if (!_running) break; continue; }

                TcpClient captured = client;
                ThreadPool.QueueUserWorkItem(delegate(object o) { Handle((TcpClient)o); }, captured);
            }
        }

        private void Handle(TcpClient client)
        {
            string ctype = "application/json; charset=utf-8";
            string body = "";
            string status = "200 OK";

            try
            {
                using (client)
                {
                    client.ReceiveTimeout = 4000;
                    client.SendTimeout = 4000;
                    NetworkStream ns = client.GetStream();

                    StringBuilder head = new StringBuilder();
                    byte[] buf = new byte[2048];
                    while (head.Length < 8192)
                    {
                        int n = ns.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        head.Append(Encoding.ASCII.GetString(buf, 0, n));
                        if (head.ToString().IndexOf("\r\n\r\n") >= 0) break;
                    }

                    string raw = head.ToString();
                    if (raw.Length == 0) return;

                    string firstLine = raw.Split('\n')[0].Trim();
                    string[] parts = firstLine.Split(' ');
                    string target = parts.Length > 1 ? parts[1] : "/";

                    string query = "";
                    int qi = target.IndexOf('?');
                    if (qi >= 0)
                    {
                        query = target.Substring(qi + 1);
                        target = target.Substring(0, qi);
                    }
                    Dictionary<string, string> qs = ParseQuery(query);

                    if (target == "/" || target == "/help")
                    {
                        ctype = "text/plain; charset=utf-8";
                        body = HelpText();
                    }
                    else if (target.StartsWith("/ui/"))
                    {
                        string rel = target.Substring(4);
                        if (rel.IndexOf("..") >= 0) { status = "400 Bad Request"; body = "bad path"; ctype = "text/plain"; }
                        else
                        {
                            string file = System.IO.Path.Combine(MainWindow.AppDir, "ui", rel.Replace('/', '\\'));
                            if (!System.IO.File.Exists(file)) { status = "404 Not Found"; body = "not found"; ctype = "text/plain"; }
                            else
                            {
                                byte[] bytes = System.IO.File.ReadAllBytes(file);
                                string ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
                                string mime = "application/octet-stream";
                                if (ext == ".html") mime = "text/html; charset=utf-8";
                                else if (ext == ".css") mime = "text/css; charset=utf-8";
                                else if (ext == ".js") mime = "application/javascript; charset=utf-8";
                                else if (ext == ".png") mime = "image/png";
                                else if (ext == ".ico") mime = "image/x-icon";
                                else if (ext == ".svg") mime = "image/svg+xml";

                                StringBuilder sh = new StringBuilder();
                                sh.Append("HTTP/1.1 200 OK\r\n");
                                sh.Append("Content-Type: ").Append(mime).Append("\r\n");
                                sh.Append("Content-Length: ").Append(bytes.Length).Append("\r\n");
                                sh.Append("Cache-Control: no-store\r\n");
                                sh.Append("Connection: close\r\n\r\n");
                                byte[] hb = Encoding.ASCII.GetBytes(sh.ToString());
                                ns.Write(hb, 0, hb.Length);
                                ns.Write(bytes, 0, bytes.Length);
                                ns.Flush();
                                return;
                            }
                        }
                    }
                    else if (target == "/status")
                    {
                        ctype = "text/plain; charset=utf-8";
                        body = PlainProvider != null ? PlainProvider() : "err=no-provider";
                    }
                    else if (target == "/api/preview")
                    {
                        byte[] png = (PreviewProvider != null) ? PreviewProvider() : null;
                        if (png == null || png.Length == 0)
                        {
                            status = "404 Not Found";
                            ctype = "application/json; charset=utf-8";
                            body = "{\"ok\":false,\"err\":\"no preview\"}";
                        }
                        else
                        {
                            ctype = "image/png";
                            byte[] payloadPng = png;
                            StringBuilder sbPng = new StringBuilder();
                            sbPng.Append("HTTP/1.1 200 OK\r\n");
                            sbPng.Append("Content-Type: image/png\r\n");
                            sbPng.Append("Content-Length: ").Append(payloadPng.Length).Append("\r\n");
                            sbPng.Append("Cache-Control: no-store\r\n");
                            sbPng.Append("Connection: close\r\n\r\n");
                            byte[] headPng = Encoding.ASCII.GetBytes(sbPng.ToString());
                            ns.Write(headPng, 0, headPng.Length);
                            ns.Write(payloadPng, 0, payloadPng.Length);
                            ns.Flush();
                            return;
                        }
                    }
                    else if (target == "/api/status")
                    {
                        body = StatusProvider != null ? StatusProvider() : "{\"ok\":false}";
                    }
                    else if (target.StartsWith("/api/rc/"))
                    {
                        string token = Get(qs, "k");
                        if (!string.IsNullOrEmpty(Token) && token != Token)
                        {
                            status = "401 Unauthorized";
                            body = "{\"ok\":false,\"err\":\"bad token\"}";
                        }
                        else if (RcHandler == null)
                        {
                            body = "{\"ok\":false,\"err\":\"no handler\"}";
                        }
                        else
                        {
                            Dictionary<string, string> rc = new Dictionary<string, string>(qs);
                            rc["mode"] = target.Substring(8);       // state / wait / state.txt / notify
                            if (rc["mode"].EndsWith(".txt")) ctype = "text/plain; charset=utf-8";
                            body = RcHandler(rc);
                        }
                    }
                    else if (target == "/api/cmd")
                    {
                        string token = Get(qs, "k");
                        if (!string.IsNullOrEmpty(Token) && token != Token)
                        {
                            status = "401 Unauthorized";
                            body = "{\"ok\":false,\"err\":\"bad token\"}";
                        }
                        else
                        {
                            string c = Get(qs, "c");
                            string task = Get(qs, "task");
                            if (string.IsNullOrEmpty(c))
                            {
                                body = "{\"ok\":false,\"err\":\"missing c\"}";
                            }
                            else if (CommandHandler == null)
                            {
                                body = "{\"ok\":false,\"err\":\"no handler\"}";
                            }
                            else
                            {
                                body = CommandHandler(c, task);
                            }
                        }
                    }
                    else
                    {
                        status = "404 Not Found";
                        body = "{\"ok\":false,\"err\":\"not found\"}";
                    }

                    byte[] payload = Encoding.UTF8.GetBytes(body);
                    StringBuilder sb = new StringBuilder();
                    sb.Append("HTTP/1.1 ").Append(status).Append("\r\n");
                    sb.Append("Content-Type: ").Append(ctype).Append("\r\n");
                    sb.Append("Content-Length: ").Append(payload.Length).Append("\r\n");
                    sb.Append("Access-Control-Allow-Origin: *\r\n");
                    sb.Append("Cache-Control: no-store\r\n");
                    sb.Append("Connection: close\r\n\r\n");

                    byte[] headerBytes = Encoding.ASCII.GetBytes(sb.ToString());
                    ns.Write(headerBytes, 0, headerBytes.Length);
                    ns.Write(payload, 0, payload.Length);
                    ns.Flush();
                }
            }
            catch { }
        }

        private string HelpText()
        {
            return "HERMES AUTOPILOT LOCAL API\n"
                 + "GET /status                       - plain text status\n"
                 + "GET /api/status                   - json status\n"
                  + "GET /api/rc/state?k=T             - compact json status (cardputer)\n"
                  + "GET /api/rc/state.txt?k=T         - one-line plain status\n"
                  + "GET /api/rc/wait?k=T&since=N&timeout=25 - long-poll new logs\n"
                  + "GET /api/rc/notify?k=T&url=URL    - set done-webhook (empty=off)\n"
                 + "GET /api/cmd?c=start&task=ID&k=T  - start task\n"
                 + "GET /api/cmd?c=stop&k=T           - stop task\n"
                 + "GET /api/cmd?c=pause&k=T          - pause\n"
                 + "GET /api/cmd?c=resume&k=T         - resume\n"
                 + "GET /api/cmd?c=scan&k=T           - rescan windows\n"
                 + "GET /api/cmd?c=bind&k=T           - auto bind game window\n"
                 + "GET /api/cmd?c=detect&k=T         - run login detection\n";
        }

        private static string Get(Dictionary<string, string> qs, string key)
        {
            string v;
            return qs.TryGetValue(key, out v) ? v : "";
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(query)) return d;
            string[] pairs = query.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                string p = pairs[i];
                if (p.Length == 0) continue;
                int eq = p.IndexOf('=');
                if (eq < 0) d[UrlDecode(p)] = "";
                else d[UrlDecode(p.Substring(0, eq))] = UrlDecode(p.Substring(eq + 1));
            }
            return d;
        }

        private static string UrlDecode(string s)
        {
            try { return Uri.UnescapeDataString(s.Replace("+", " ")); }
            catch { return s; }
        }

        /// <summary>局域网 IP（给 Cardputer 填地址用）。</summary>
        public static string LocalIp()
        {
            try
            {
                string fallback = "127.0.0.1";
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface ni = nics[i];
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties props = ni.GetIPProperties();
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("169.254.")) continue;
                        if (ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172."))
                            return ip;
                        fallback = ip;
                    }
                }
                return fallback;
            }
            catch { return "127.0.0.1"; }
        }

        private void Emit(string m) { if (Logged != null) Logged(m); }

        public void Dispose()
        {
            _running = false;
            try { if (_listener != null) _listener.Stop(); } catch { }
        }
    }
}
