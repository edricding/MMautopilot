using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;

namespace HermesLite
{
    public class HudItem
    {
        public string Kind = "unknown";   // gold / silver / tribute / unknown
        public int X, Y, W, H;
        public string Text = "";          // 图标右侧读到的原文，例如 "22 / 100"
        public long Value = -1;           // 分子
        public long Cap = -1;             // 分母（有 "/" 时）
    }

    public class HudInfo
    {
        public bool Ok = false;
        public string Name = "";
        public int Level = 0;
        public long Gold = -1;
        public long Silver = -1; public long SilverCap = -1;
        public long Tribute = -1; public long TributeCap = -1;
        public List<HudItem> Items = new List<HudItem>();
        public string Raw = "";
    }

    /// <summary>
    /// HUD 读取：先在货币行里找出每个「图标」，再把图标右边的数字读出来。
    /// 这样货币变多、变少、上限变化（/100 → /150）都不影响；
    /// 认不出图标的，也照样把数字读出来放进 Items，标记为 unknown。
    /// </summary>
    public static class HudReader
    {
        private static readonly double[] BandR = { 0.000, 0.120, 0.360, 0.185 };

        private class IconTemplate
        {
            public string Kind;
            public Bitmap Bmp;
        }

        private static List<IconTemplate> _templates;

        private static void EnsureTemplates()
        {
            if (_templates != null) return;
            _templates = new List<IconTemplate>();
            string[] kinds = { "gold", "silver", "tribute" };
            for (int i = 0; i < kinds.Length; i++)
            {
                try
                {
                    string p = System.IO.Path.Combine(MainWindow.AppDir, "templates", kinds[i] + ".png");
                    if (!System.IO.File.Exists(p)) continue;
                    IconTemplate t = new IconTemplate();
                    t.Kind = kinds[i];
                    using (Bitmap src = new Bitmap(p)) t.Bmp = new Bitmap(src);
                    _templates.Add(t);
                }
                catch { }
            }
        }

        private static readonly Dictionary<string, Bitmap> _scaled = new Dictionary<string, Bitmap>();

        /// <summary>按窗口缩放比放大/缩小模板（基准是 1200 高的截图）。</summary>
        private static Bitmap ScaleTemplate(IconTemplate t, double scale)
        {
            if (Math.Abs(scale - 1.0) < 0.03) return t.Bmp;
            string key = t.Kind + "@" + scale.ToString("0.00");
            Bitmap cached;
            if (_scaled.TryGetValue(key, out cached)) return cached;
            int nw = Math.Max(8, (int)Math.Round(t.Bmp.Width * scale));
            int nh = Math.Max(8, (int)Math.Round(t.Bmp.Height * scale));
            Bitmap b = new Bitmap(nw, nh);
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(b))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(t.Bmp, 0, 0, nw, nh);
            }
            _scaled[key] = b;
            return b;
        }

        private static Rectangle RatioRect(Bitmap bmp, double x1, double y1, double x2, double y2)
        {
            return new Rectangle(
                (int)(bmp.Width * x1), (int)(bmp.Height * y1),
                Math.Max(8, (int)(bmp.Width * (x2 - x1))),
                Math.Max(8, (int)(bmp.Height * (y2 - y1))));
        }

        private static Rectangle Rect(Bitmap bmp, double[] r)
        {
            return new Rectangle(
                (int)(bmp.Width * r[0]), (int)(bmp.Height * r[1]),
                Math.Max(8, (int)(bmp.Width * (r[2] - r[0]))),
                Math.Max(8, (int)(bmp.Height * (r[3] - r[1]))));
        }

        /// <summary>在 band 里找某个图标，返回最优位置 + 平均像素差。</summary>
        private static Point FindIcon(Bitmap bmp, Bitmap tpl, Rectangle band, out double score)
        {
            score = double.MaxValue;
            Point best = new Point(-1, -1);
            if (bmp == null || tpl == null) return best;

            band.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height));
            if (band.Width <= tpl.Width || band.Height <= tpl.Height) return best;

            int tw = tpl.Width, th = tpl.Height;
            int x2 = band.Right - tw, y2 = band.Bottom - th;

            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData td = tpl.LockBits(new Rectangle(0, 0, tw, th), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int bs = bd.Stride, ts = td.Stride;
                byte[] bb = new byte[bs * bmp.Height];
                byte[] tt = new byte[ts * th];
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, bb, 0, bb.Length);
                System.Runtime.InteropServices.Marshal.Copy(td.Scan0, tt, 0, tt.Length);

                // 只用模板中心 70%，避开图标外围背景
                int mx = tw / 6, my = th / 6, mw = tw - mx * 2, mh = th - my * 2;

                for (int y = band.Top; y <= y2; y++)
                {
                    for (int x = band.Left; x <= x2; x++)
                    {
                        long sum = 0;
                        for (int ty = my; ty < my + mh; ty++)
                        {
                            int bo = (y + ty) * bs + (x + mx) * 4;
                            int to = ty * ts + mx * 4;
                            for (int tx = 0; tx < mw; tx++)
                            {
                                sum += Math.Abs(bb[bo] - tt[to]) + Math.Abs(bb[bo + 1] - tt[to + 1]) + Math.Abs(bb[bo + 2] - tt[to + 2]);
                                bo += 4; to += 4;
                            }
                        }
                        double avg = (double)sum / (mw * mh * 3);
                        if (avg < score) { score = avg; best = new Point(x, y); }
                    }
                }
            }
            finally { bmp.UnlockBits(bd); tpl.UnlockBits(td); }
            return best;
        }

        /// <summary>把矩形收边到真正有亮色文字的那几列（去掉图标残边、空白）。</summary>
        private static Rectangle TrimToText(Bitmap bmp, Rectangle r)
        {
            r.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height));
            if (r.Width < 4 || r.Height < 4) return r;

            int first = -1, last = -1;
            for (int x = r.Left; x < r.Right; x++)
            {
                int bright = 0;
                for (int y = r.Top; y < r.Bottom; y++)
                {
                    Color c = bmp.GetPixel(x, y);
                    int mn = Math.Min(c.R, Math.Min(c.G, c.B));
                    int mx = Math.Max(c.R, Math.Max(c.G, c.B));
                    int lum = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
                    if (lum >= 135 && (mx - mn) <= 62) bright++;
                }
                if (bright >= 1)
                {
                    if (first < 0) first = x;
                    last = x;
                }
            }
            if (first < 0 || last <= first) return r;
            int pad = 2;
            int x1 = Math.Max(r.Left, first - pad);
            int x2 = Math.Min(r.Right, last + pad + 1);
            return new Rectangle(x1, r.Top, Math.Max(6, x2 - x1), r.Height);
        }

        private static string Join(List<OcrWord> ws)
        {
            List<OcrWord> sorted = new List<OcrWord>(ws);
            sorted.Sort(delegate (OcrWord a, OcrWord b) { return a.X.CompareTo(b.X); });
            string s = "";
            for (int i = 0; i < sorted.Count; i++) s += sorted[i].Text + " ";
            return s.Trim();
        }

        /// <summary>
        /// 读「数字 / 上限」：原图一次、二值化一次，两次结果合并。
        /// 原图容易读到分母，二值化容易读到那个细长的「1」。：）
        /// </summary>
        private static void ReadValue(Bitmap bmp, Rectangle r, out long value, out long cap, out string raw, out string bin)
        {
            ReadValue(bmp, r, false, out value, out cap, out raw, out bin);
        }

        private static void ReadValue(Bitmap bmp, Rectangle r, bool smallFont, out long value, out long cap, out string raw, out string bin)
        {
            value = -1; cap = -1; raw = ""; bin = "";
            if (r.Width < 10 || r.Height < 10) return;
            r = TrimToText(bmp, r);


            raw = Join(Ocr.ReadWords(bmp, r, 4, false));
            bin = Join(Ocr.ReadWords(bmp, r, 4, true, 235));

            long v1, c1, v2, c2;
            ParseFrac(raw, out v1, out c1);
            ParseFrac(bin, out v2, out c2);

            value = v1 >= 0 ? v1 : v2;
            cap = c1 >= 0 ? c1 : c2;

            // 分母（/100 这种浅灰色小字）比分子更难认：单独再读一次，
            // 放大 8 倍 + 更松的二值化阈值，取最后一段连续数字当分母。
            if (cap < 0)
            {
                int cut = (int)(r.Width * 0.35);
                Rectangle rr = new Rectangle(r.X + cut, r.Y, Math.Max(14, r.Width - cut), r.Height);
                string extra = Join(Ocr.ReadWords(bmp, rr, 8, true, 200)).Replace(" ", "");
                MatchCollection mc = Regex.Matches(extra, @"\d{1,4}");
                if (mc.Count >= 2)
                {
                    long ec;
                    if (long.TryParse(mc[mc.Count - 1].Value, out ec) && ec > 0) cap = ec;
                }
                bin = bin + " |cap:" + extra;
            }

            // 只读到分母、分子那一位没认出来时（比如贡品的 "1" 很细），
            // 单独把左半部分放大再读一次，把它当分子。
            if (cap < 0 && value > 0)
            {
                int cutL = (int)(r.Width * 0.45);
                Rectangle lr = new Rectangle(r.X, r.Y, Math.Max(14, cutL), r.Height);
                string left = Join(Ocr.ReadWords(bmp, lr, 8, true, 200));
                string ld = Digits(left);
                if (ld.Length >= 1 && ld.Length <= 2)
                {
                    long lv;
                    if (long.TryParse(ld, out lv) && lv > 0 && lv < value)
                    {
                        cap = value;      // 原来的数字其实是分母
                        value = lv;
                    }
                }
                bin = bin + " |num:" + left;
            }

            // 最后兜底：纯字形读法（投影分割 + 倾斜度找斜杠）
            if (cap < 0)
            {
                long fv, fc;
                string fdbg;
                if (DigitReader.ReadFraction(bmp, r, smallFont, out fv, out fc, out fdbg) && fv >= 0 && fc > 0)
                {
                    value = fv;
                    cap = fc;
                    bin = bin + " |shape:" + fdbg;
                }
                else bin = bin + " |shape-fail:" + fdbg;
            }

            // 用字模纠正 OCR 的个别错字（1 被认成 2 这种）
            string src = c1 >= 0 ? raw : (c2 >= 0 ? bin : (v1 >= 0 ? raw : bin));
            string digits = Digits(src);
            if (digits.Length == 0) return;

            string dbg;
            string fixedDigits = DigitReader.Correct(bmp, r, digits, smallFont, out dbg);
            if (fixedDigits == digits) return;

            // 原来有 "/" 的话，按斜杠前数字个数切开
            int slashDigits = digits.Length;
            int slash = src.IndexOfAny(new char[] { '/', '|', '丨', '｜', '／', '⁄' });
            if (slash >= 0) slashDigits = Digits(src.Substring(0, slash)).Length;

            string num = fixedDigits.Substring(0, Math.Min(slashDigits, fixedDigits.Length));
            long nv;
            if (long.TryParse(num, out nv) && nv >= 0) value = nv;
            if (slashDigits < fixedDigits.Length)
            {
                long nc;
                if (long.TryParse(fixedDigits.Substring(slashDigits), out nc)) cap = nc;
            }
            raw = raw + " =>" + fixedDigits;
        }
        /// <summary>把 "22 / 100" 解析成 (22, 100)；只有数字时 cap = -1。</summary>
        private static void ParseFrac(string s, out long value, out long cap)
        {
            value = -1; cap = -1;
            if (string.IsNullOrEmpty(s)) return;
            string t = s.Replace(" ", "");
            Match m = Regex.Match(t, @"(\d{1,7})\s*[:/|丨｜／⁄]\s*(\d{1,7})");
            if (m.Success)
            {
                long.TryParse(m.Groups[1].Value, out value);
                long.TryParse(m.Groups[2].Value, out cap);
                return;
            }
            string d = Digits(t);
            if (d.Length > 0 && d.Length <= 12) long.TryParse(d, out value);
        }

        private static string Digits(string s)
        {
            string d = "";
            for (int i = 0; i < s.Length; i++) if (s[i] >= '0' && s[i] <= '9') d += s[i];
            return d;
        }

        /// <summary>三个样本投票：三项都一致才采信，否则 -1（宁缺勿错）。</summary>
        public static HudInfo Vote(HudInfo a, HudInfo b, HudInfo c)
        {
            HudInfo r = new HudInfo();
            if (a == null || b == null || c == null) return r;

            r.Gold = (a.Gold == b.Gold && b.Gold == c.Gold) ? a.Gold : -1;
            r.Silver = (a.Silver == b.Silver && b.Silver == c.Silver) ? a.Silver : -1;
            r.SilverCap = (a.SilverCap == b.SilverCap && b.SilverCap == c.SilverCap) ? a.SilverCap : -1;
            r.Tribute = (a.Tribute == b.Tribute && b.Tribute == c.Tribute) ? a.Tribute : -1;
            r.TributeCap = (a.TributeCap == b.TributeCap && b.TributeCap == c.TributeCap) ? a.TributeCap : -1;
            r.Level = (a.Level == b.Level && b.Level == c.Level) ? a.Level : 0;

            if (!string.IsNullOrEmpty(a.Name) && a.Name == b.Name) r.Name = a.Name;
            else if (!string.IsNullOrEmpty(b.Name) && b.Name == c.Name) r.Name = b.Name;

            r.Items = a.Items;
            r.Raw = "vote g=" + r.Gold + " s=" + r.Silver + "/" + r.SilverCap + " t=" + r.Tribute;
            r.Ok = r.Gold >= 0 || r.Silver >= 0 || r.Tribute >= 0;
            return r;
        }

        /// <summary>
        /// 只判断「是否在主界面」并定位金币图标：纯模板匹配，毫秒级，不启动 OCR。
        /// 返回金币图标中心（截图坐标）；找不到返回空。
        /// </summary>
        public static System.Drawing.Point? FindGoldIcon(Bitmap bmp, out double score)
        {
            score = 999;
            if (bmp == null) return null;
            EnsureTemplates();

            IconTemplate gold = null;
            for (int i = 0; i < _templates.Count; i++)
                if (_templates[i].Kind == "gold") { gold = _templates[i]; break; }
            if (gold == null) return null;

            double scale = bmp.Height / 1200.0;
            if (scale <= 0 || scale > 4) scale = 1;
            Bitmap tpl = ScaleTemplate(gold, scale);

            Rectangle band = Rect(bmp, BandR);
            Point p = FindIcon(bmp, tpl, band, out score);
            if (p.X < 0 || score > 90) return null;
            return new System.Drawing.Point(p.X + tpl.Width / 2, p.Y + tpl.Height / 2);
        }

        /// <summary>只读角色名和等级（1 次 OCR，用于校验收尾，比完整 Read 快很多）。</summary>
        public static void ReadNameLevel(Bitmap bmp, ref string name, ref int level)
        {
            if (bmp == null) return;
            try
            {
                Rectangle block = new Rectangle(0, 0,
                    (int)(bmp.Width * 0.352), (int)(bmp.Height * 0.208));
                List<OcrWord> words = Ocr.ReadWords(bmp, block, 2, false);
                double bw = Math.Max(1, block.Width), bh = Math.Max(1, block.Height);
                string nm = "";
                for (int i = 0; i < words.Count; i++)
                {
                    OcrWord w = words[i];
                    if (w.Text.Length == 0) continue;
                    double nx = w.X / bw, ny = w.Y / bh;
                    bool isNum = false;
                    for (int k = 0; k < w.Text.Length; k++) if (w.Text[k] >= '0' && w.Text[k] <= '9') isNum = true;
                    if (!isNum && System.Text.RegularExpressions.Regex.IsMatch(w.Text, @"[\u4e00-\u9fa5]")
                        && nx >= 0.10 && nx <= 0.34 && ny >= 0.14 && ny <= 0.36)
                    {
                        nm += w.Text;
                        continue;
                    }
                    if (isNum && nx >= 0.09 && nx <= 0.16 && ny >= 0.36 && ny <= 0.50)
                    {
                        string d = "";
                        for (int k = 0; k < w.Text.Length; k++) if (w.Text[k] >= '0' && w.Text[k] <= '9') d += w.Text[k];
                        long lv;
                        if (d.Length > 0 && long.TryParse(d, out lv) && lv > 0 && lv <= 300) level = (int)lv;
                    }
                }
                if (nm.Length > 0) name = nm;
            }
            catch { }
        }

        public static HudInfo Read(Bitmap bmp)
        {
            HudInfo info = new HudInfo();
            if (bmp == null) return info;
            EnsureTemplates();

            Rectangle band = Rect(bmp, BandR);
            List<HudItem> found = new List<HudItem>();

            // 1) 行内找图标：按「金币 → 银币 → 贡品」的顺序从左往右找，
            //    每个图标必须在前一个的右侧，避免同一个位置被不同模板重复命中。
            double scale = bmp.Height / 1200.0;      // 基准截图是 1600x1200
            if (scale <= 0 || scale > 4) scale = 1;

            // 期望位置（按 1600x1200 实机量出来的比例），只在这个小窗口里找 → 位置稳定
            double[] expectX = { 0.0173, 0.0866, 0.1423, 0.1800 };
            double[] expectY = { 0.1275, 0.1275, 0.1260, 0.1260 };

            int searchFrom = band.Left;
            for (int i = 0; i < _templates.Count; i++)
            {
                Bitmap tpl = ScaleTemplate(_templates[i], scale);
                Rectangle sub;
                if (i < expectX.Length)
                {
                    int cx = (int)(bmp.Width * expectX[i]);
                    int cy = (int)(bmp.Height * expectY[i]);
                    int padX = (int)(bmp.Width * 0.014);
                    int padY = (int)(bmp.Height * 0.020);
                    sub = new Rectangle(cx - padX, cy - padY, padX * 2 + tpl.Width, padY * 2 + tpl.Height);
                }
                else
                {
                    sub = new Rectangle(searchFrom, band.Top,
                        Math.Max(40, band.Right - searchFrom), band.Height);
                }
                double score;
                Point p = FindIcon(bmp, tpl, sub, out score);
                if (p.X < 0 || score > 55) continue;

                HudItem it = new HudItem();
                it.Kind = _templates[i].Kind;
                it.X = p.X; it.Y = p.Y;
                it.W = tpl.Width;
                it.H = tpl.Height;
                found.Add(it);
                searchFrom = p.X + it.W + (int)(18 * scale);
            }

            found.Sort(delegate (HudItem a, HudItem b) { return a.X.CompareTo(b.X); });
            info.Raw = "icons=" + found.Count;

            // 2) 每个图标右边的数字
            for (int i = 0; i < found.Count; i++)
            {
                HudItem it = found[i];
                // 数字紧贴图标右缘，往回让 3px 避免吃掉首位
                // 数字区用「实测比例」定位，比用图标命中位置稳定（图标命中会抖 1~5px）
                Rectangle nr;
                if (it.Kind == "gold")
                    nr = RatioRect(bmp, 0.0340, 0.1235, 0.0860, 0.1625);
                else if (it.Kind == "silver")
                    nr = RatioRect(bmp, 0.1055, 0.1235, 0.1420, 0.1625);
                else
                    nr = RatioRect(bmp, 0.1610, 0.1225, 0.1865, 0.1610);
                // 金币可能很长（1,782,594），给它更宽的可用空间；边界仍以「下一个图标」为准

                long v, c;
                string r1, r2;
                ReadValue(bmp, nr, it.Kind != "gold", out v, out c, out r1, out r2);
                it.Value = v;
                it.Cap = c;
                it.Text = r1 + " | " + r2;

                if (it.Kind == "gold") info.Gold = it.Value;
                else if (it.Kind == "silver") { info.Silver = it.Value; info.SilverCap = it.Cap; }
                else if (it.Kind == "tribute") { info.Tribute = it.Value; info.TributeCap = it.Cap; }

                info.Items.Add(it);
                info.Raw += " [" + it.Kind + "@" + it.X + " w" + it.W + " => \"" + it.Text + "\"]";
            }

            // 3) 名字 + 等级（整块 OCR，跟货币区域无关）
            Rectangle block = new Rectangle(0, 0,
                (int)(bmp.Width * 0.352), (int)(bmp.Height * 0.208));
            List<OcrWord> words = Ocr.ReadWords(bmp, block, 3, false);
            double bw = Math.Max(1, block.Width), bh = Math.Max(1, block.Height);
            string name = "";
            for (int i = 0; i < words.Count; i++)
            {
                OcrWord w = words[i];
                if (w.Text.Length == 0) continue;
                double nx = w.X / bw, ny = w.Y / bh;
                bool isNum = Digits(w.Text).Length > 0;
                if (!isNum && Regex.IsMatch(w.Text, @"[\u4e00-\u9fa5]") && nx >= 0.10 && nx <= 0.34 && ny >= 0.14 && ny <= 0.36)
                {
                    name += w.Text;
                    continue;
                }
                if (isNum && nx >= 0.09 && nx <= 0.16 && ny >= 0.36 && ny <= 0.50)
                {
                    long lv = ParseLong(Digits(w.Text));
                    if (lv > 0 && lv <= 300) info.Level = (int)lv;
                }
            }
            info.Name = name.Trim();

            // ---- 数字消毒：明显不合理的读数直接丢掉，宁可显示「—」也不显示错的 ----
            if (info.SilverCap > 0 && info.Silver >= 0 && info.SilverCap < info.Silver)
                info.SilverCap = -1;                       // 分母不可能比分子小
            if (info.SilverCap > 0 && info.SilverCap % 5 != 0)
                info.SilverCap = -1;                       // 上限都是 5 的倍数
            if (info.Silver > 0 && info.SilverCap > 0 && info.Silver > info.SilverCap)
                info.Silver = -1;

            // 贡品：只读到分母（10/100 这种）或分母缺失时，分子不可信
            if (info.Tribute > 0 && (info.TributeCap < 0) &&
                (info.Tribute == 10 || info.Tribute == 100 || info.Tribute == 1000))
                info.Tribute = -1;

            bool hasKnown = info.Gold >= 0 || info.Silver >= 0 || info.Tribute >= 0;
            // 必须读到至少一个货币才算「在游戏主界面」；只读到文字说明画面不对
            info.Ok = hasKnown;
            return info;
        }

        private static long ParseLong(string d)
        {
            long v;
            if (d.Length > 0 && d.Length <= 12 && long.TryParse(d, out v)) return v;
            return -1;
        }
    }
}
