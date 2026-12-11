using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text.RegularExpressions;

namespace HermesLite
{
    /// <summary>
    /// 「持有的貨幣」面板读取：点金币数字弹出面板后，按标签找行，再读同一行右边的数字。
    /// 面板里的字比 HUD 大得多，识别率明显更高。
    /// </summary>
    public static class PanelReader
    {
        public class Result
        {
            public bool Ok = false;
            public long Gold = -1;
            public long Silver = -1, SilverCap = -1;
            public long Tribute = -1, TributeCap = -1;
            public string Debug = "";
            public string Detail = "";
        }

        private static string Digits(string s)
        {
            string d = "";
            for (int i = 0; i < s.Length; i++) if (s[i] >= '0' && s[i] <= '9') d += s[i];
            return d;
        }

        /// <summary>
        /// 从整屏 OCR 结果里读货币面板。
        /// 面板是双列布局（左列：金幣/魔族貢品…，右列：銀幣/商城點數…），
        /// 所以不能取「整行最右边的数字」，必须取「标签同一列、标签右侧」的数字。
        /// </summary>
        /// <summary>
        /// 读取「持有的貨幣」面板。
        /// 布局固定：第一行 左=金幣(整数) 右=銀幣(a/b)；第二行 左=魔族貢品(a/b)。
        /// 按「行聚合 + 左右列」取值，不依赖标签文字 OCR（标签偶尔会认错）。
        /// </summary>
        // ---------------- 图标模板（金币/银币/魔族贡品）----------------
        private static Bitmap _tplGold, _tplSilver, _tplTribute;

        private static Bitmap LoadTpl(string name)
        {
            try
            {
                string f = System.IO.Path.Combine(MainWindow.AppDir, "templates", "panel-" + name + ".png");
                if (!System.IO.File.Exists(f)) { Program.L("缺少图标模板 " + f); return null; }
                using (var fs = new System.IO.FileStream(f, System.IO.FileMode.Open, System.IO.FileAccess.Read))
                    return new Bitmap(fs);
            }
            catch { return null; }
        }

        private static Bitmap Tpl(string name)
        {
            if (name == "gold" && _tplGold == null) _tplGold = LoadTpl("gold");
            if (name == "silver" && _tplSilver == null) _tplSilver = LoadTpl("silver");
            if (name == "tribute" && _tplTribute == null) _tplTribute = LoadTpl("tribute");
            if (name == "gold") return _tplGold;
            if (name == "silver") return _tplSilver;
            return _tplTribute;
        }

        /// <summary>在 bmp 的上半部分找模板（4 倍缩小粗搜 + 原图精修）。</summary>
        public static System.Drawing.Point? FindIcon(Bitmap bmp, Bitmap tpl, out double score, int maxY)
        {
            score = 999;
            if (bmp == null || tpl == null) return null;
            if (maxY > bmp.Height) maxY = bmp.Height;

            int dw = Math.Max(8, bmp.Width / 4), dh = Math.Max(8, maxY / 4);
            using (var small = new Bitmap(dw, dh))
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                g.DrawImage(bmp, new Rectangle(0, 0, dw, dh), 0, 0, bmp.Width, maxY, GraphicsUnit.Pixel);

                int tw = Math.Max(2, tpl.Width / 4), th = Math.Max(2, tpl.Height / 4);
                using (var tsm = new Bitmap(tw, th))
                using (var tg = Graphics.FromImage(tsm))
                {
                    tg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                    tg.DrawImage(tpl, 0, 0, tw, th);

                    int bx = -1, by = -1;
                    double best = 1e9;
                    for (int y = 0; y + th < dh; y += 2)
                        for (int x = 0; x + tw < dw; x += 2)
                        {
                            double d = 0;
                            for (int ty = 0; ty < th; ty += 2)
                                for (int tx = 0; tx < tw; tx += 2)
                                {
                                    Color a = small.GetPixel(x + tx, y + ty);
                                    Color b2 = tsm.GetPixel(tx, ty);
                                    d += Math.Abs(a.R - b2.R) + Math.Abs(a.G - b2.G) + Math.Abs(a.B - b2.B);
                                }
                            if (d < best) { best = d; bx = x; by = y; }
                        }
                    if (bx < 0) return null;

                    int cx0 = bx * 4, cy0 = by * 4;
                    int fx = -1, fy = -1;
                    double fbest = 1e9;
                    for (int y = Math.Max(0, cy0 - 10); y < Math.Min(maxY - tpl.Height, cy0 + 10); y++)
                        for (int x = Math.Max(0, cx0 - 10); x < Math.Min(bmp.Width - tpl.Width, cx0 + 10); x++)
                        {
                            double d = 0;
                            for (int ty = 0; ty < tpl.Height; ty += 3)
                                for (int tx = 0; tx < tpl.Width; tx += 3)
                                {
                                    Color a = bmp.GetPixel(x + tx, y + ty);
                                    Color b2 = tpl.GetPixel(tx, ty);
                                    d += Math.Abs(a.R - b2.R) + Math.Abs(a.G - b2.G) + Math.Abs(a.B - b2.B);
                                }
                            if (d < fbest) { fbest = d; fx = x; fy = y; }
                        }
                    if (fx < 0) return null;
                    score = fbest;
                    return new System.Drawing.Point(fx + tpl.Width / 2, fy + tpl.Height / 2);
                }
            }
        }

        /// <summary>
        /// 读「持有的貨幣」面板：先用图标（金币/银币/魔族贡品）定位，再读该图标同一行右侧的数字。
        /// 不依赖面板行列布局，也不依赖中文标签识别。
        /// </summary>
        public static Result Read(Bitmap bmp)
        {
            Result r = new Result();
            if (bmp == null) return r;

            int maxY = (int)(bmp.Height * 0.78);
            Rectangle area = new Rectangle(0, 0, bmp.Width, maxY);

            double sc;
            System.Drawing.Point? gp = FindIcon(bmp, Tpl("gold"), out sc, maxY);
            System.Drawing.Point? sp = FindIcon(bmp, Tpl("silver"), out sc, maxY);
            System.Drawing.Point? tp = FindIcon(bmp, Tpl("tribute"), out sc, maxY);
            r.Debug = "icons=" + (gp.HasValue ? "G" : "-") + (sp.HasValue ? "S" : "-") + (tp.HasValue ? "T" : "-");

            // 第 1 次：整屏 OCR（原始分辨率，之前这种最稳）
            List<OcrWord> words = Ocr.ReadWords(bmp, area, 1, false);
            PickValues(r, words, gp, sp, tp, bmp.Width);

            // 缺值兜底：只对该图标右侧的小区域放大补读（每缺一个才多一次 OCR）
            if (r.Gold < 0 && gp.HasValue)
            {
                int limit = sp.HasValue ? sp.Value.X - 20 : bmp.Width;
                long g = ReadIntByIcon(bmp, gp.Value, limit);
                if (g >= 0) r.Gold = g;
            }
            long v, c;
            if (r.Silver < 0 && sp.HasValue && ReadFracByIcon(bmp, sp.Value, bmp.Width, out v, out c))
            { r.Silver = v; r.SilverCap = c; }
            if (r.Tribute < 0 && tp.HasValue && ReadFracByIcon(bmp, tp.Value, bmp.Width, out v, out c))
            { r.Tribute = v; r.TributeCap = c; }

            r.Ok = (r.Gold >= 0 && r.Silver >= 0 && r.Tribute >= 0);
            r.Debug += " g=" + r.Gold + " s=" + r.Silver + "/" + r.SilverCap +
                       " t=" + r.Tribute + "/" + r.TributeCap;
            return r;
        }

        private static void PickValues(Result r, List<OcrWord> words,
                                       System.Drawing.Point? gp, System.Drawing.Point? sp,
                                       System.Drawing.Point? tp, int width)
        {
            if (words == null || words.Count == 0) return;
            long v, c;
            if (r.Gold < 0 && gp.HasValue)
            {
                int limit = sp.HasValue ? sp.Value.X - 20 : width;
                long g = ReadIntRightOf(words, gp.Value, limit);
                if (g >= 0) r.Gold = g;
            }
            if (r.Silver < 0 && sp.HasValue && ReadFracRightOf(words, sp.Value, out v, out c))
            { if (v >= 0 && v <= 100) { r.Silver = v; r.SilverCap = 100; } }
            if (r.Tribute < 0 && tp.HasValue && ReadFracRightOf(words, tp.Value, out v, out c))
            { if (v >= 0 && v <= 10) { r.Tribute = v; r.TributeCap = 10; } }
        }

        /// <summary>图标右侧同一行的整数（限定 x 上界）。</summary>
        private static long ReadIntRightOf(List<OcrWord> words, System.Drawing.Point icon, int limitX)
        {
            List<OcrWord> picked = RightOf(words, icon, limitX);
            string text = "";
            for (int i = 0; i < picked.Count && i < 6; i++) text += picked[i].Text;
            string d = digitsOf(text);
            if (d.Length == 0 || d.Length > 12) return -1;
            long v;
            return long.TryParse(d, out v) ? v : -1;
        }

        // ---------------- 按图标裁剪的数值读取（小字号更准） ----------------

        /// <summary>裁出图标右侧的值区域：宽 620、高 110，围绕图标中心。</summary>
        private static Rectangle ValueArea(Bitmap bmp, System.Drawing.Point icon, int limitX)
        {
            int x1 = Math.Max(icon.X + 20, icon.X);
            int x2 = Math.Min(limitX, bmp.Width);
            int y1 = Math.Max(0, icon.Y - 58);
            int y2 = Math.Min(bmp.Height, icon.Y + 58);
            if (x2 - x1 < 40) x2 = Math.Min(bmp.Width, x1 + 620);
            return new Rectangle(x1, y1, Math.Max(40, x2 - x1), Math.Max(30, y2 - y1));
        }

        /// <summary>把一块区域放大后 OCR（先二值化，失败再试原图），返回拼好的文本。</summary>
        private static string OcrAreaText(Bitmap bmp, Rectangle area)
        {
            string text = "";
            List<OcrWord> ws = Ocr.ReadWords(bmp, area, 3, true, 200);
            if (ws.Count == 0) ws = Ocr.ReadWords(bmp, area, 3, false);
            if (ws.Count == 0) ws = Ocr.ReadWords(bmp, area, 2, true, 230);
            for (int i = 0; i < ws.Count; i++)
            {
                string t = ws[i].Text ?? "";
                string c = "";
                for (int k = 0; k < t.Length; k++)
                {
                    char ch = t[k];
                    if (ch >= '0' && ch <= '9') c += ch;
                    else if (ch == '/' || ch == '|' || ch == '丨' || ch == '／') c += '/';
                }
                text += c;
            }
            return text;
        }

        // ---------------- 面板字模识别（白粗体数字，确定性） ----------------
        private static Dictionary<char, List<float[]>> _panelDigits;

        private static Dictionary<char, List<float[]>> PanelDigits
        {
            get
            {
                if (_panelDigits != null) return _panelDigits;
                var d = new Dictionary<char, List<float[]>>();
                try
                {
                    string dir = System.IO.Path.Combine(MainWindow.AppDir, "templates", "panel-digits");
                    if (!System.IO.Directory.Exists(dir)) return d;
                    string[] files = System.IO.Directory.GetFiles(dir, "*.png");
                    for (int i = 0; i < files.Length; i++)
                    {
                        string name = System.IO.Path.GetFileNameWithoutExtension(files[i]);
                        if (name.Length == 0) continue;
                        char ch = name[0];
                        if (ch < '0' || ch > '9') continue;
                        using (var b = new System.Drawing.Bitmap(files[i]))
                        {
                            float[] v = ToVec16x22(b);
                            if (v == null) continue;
                            if (!d.ContainsKey(ch)) d[ch] = new List<float[]>();
                            d[ch].Add(v);
                        }
                    }
                }
                catch { }
                _panelDigits = d;
                return d;
            }
        }

        private static float[] ToVec16x22(Bitmap b)
        {
            try
            {
                float[] v = new float[16 * 22];
                using (var t = new Bitmap(16, 22, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(t))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        g.DrawImage(b, new Rectangle(0, 0, 16, 22));
                    }
                    for (int y = 0; y < 22; y++)
                        for (int x = 0; x < 16; x++)
                            v[y * 16 + x] = t.GetPixel(x, y).R / 255f;
                }
                return v;
            }
            catch { return null; }
        }

        /// <summary>把区域里「白色粗体数字」按字形切分并识别，返回数字串（失败返回空串）。</summary>
        private static string ReadWhiteDigits(Bitmap bmp, Rectangle area) { return ReadWhiteDigits(bmp, area, 0); }

        private static string ReadWhiteDigits(Bitmap bmp, Rectangle area, int iconHintY)
        {
            var dict = PanelDigits;
            if (dict.Count == 0) return "";

            area.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height));
            if (area.Width < 4 || area.Height < 8) return "";

            // 白体掩码
            int w = area.Width, h = area.Height;
            bool[,] mask = new bool[w, h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color c = bmp.GetPixel(area.X + x, area.Y + y);
                    int lum = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
                    mask[x, y] = lum >= 150;
                }
            }

            // 列投影分段
            List<int[]> segs = new List<int[]>();
            int i = 0;
            while (i < w)
            {
                if (ColumnSum(mask, i, h) > 0)
                {
                    int x1 = i;
                    while (i < w && ColumnSum(mask, i, h) > 0) i++;
                    segs.Add(new int[] { x1, i - 1 });
                }
                else i++;
            }

            double scale = bmp.Height / 1239.0;
            int minH = (int)(10 * scale), maxW = (int)(14 * scale);
            if (minH < 6) minH = 6;
            if (maxW < 8) maxW = 8;

            string result = "";
            for (int k = 0; k < segs.Count; k++)
            {
                int x1 = segs[k][0], x2 = segs[k][1];
                int y1 = -1, y2 = -1;
                for (int y = 0; y < h; y++)
                {
                    bool any = false;
                    for (int x = x1; x <= x2; x++) if (mask[x, y]) { any = true; break; }
                    if (any) { if (y1 < 0) y1 = y; y2 = y; }
                }
                if (y1 < 0) continue;
                int gw = x2 - x1 + 1, gh = y2 - y1 + 1;
                if (gh < minH || gw > maxW) continue;      // 逗号/斜杠/杂质

                // 纵向过滤：数值行在图标中心的 -46..+2 区间，倒计时/描述行一律不要
                double cy = area.Y + (y1 + y2) / 2.0;
                if (iconHintY > 0 && Math.Abs(cy - iconHintY) > 30) continue;

                using (var gb = new Bitmap(gw, gh, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    for (int y = 0; y < gh; y++)
                        for (int x = 0; x < gw; x++)
                            gb.SetPixel(x, y, mask[x1 + x, y1 + y] ? Color.White : Color.Black);

                    float[] v = ToVec16x22(gb);
                    if (v == null) continue;
                    char best = '?';
                    double bestD = 1e9;
                    foreach (var kv in dict)
                    {
                        for (int s = 0; s < kv.Value.Count; s++)
                        {
                            double dsum = 0;
                            float[] tv = kv.Value[s];
                            for (int q = 0; q < v.Length; q++) dsum += Math.Abs(v[q] - tv[q]);
                            if (dsum < bestD) { bestD = dsum; best = kv.Key; }
                        }
                    }
                    if (best != '?') result += best;
                }
            }
            return result;
        }

        private static int ColumnSum(bool[,] mask, int x, int h)
        {
            int s = 0;
            for (int y = 0; y < h; y++) if (mask[x, y]) s++;
            return s;
        }

        private static long ReadIntByIcon(Bitmap bmp, System.Drawing.Point icon, int limitX)
        {
            int x1 = Math.Max(0, icon.X + 470);
            int x2 = Math.Min(bmp.Width, Math.Min(limitX, icon.X + 680));
            int y1 = Math.Max(0, icon.Y - 46);
            int y2 = Math.Min(bmp.Height, icon.Y + 10);
            if (x2 - x1 < 30) return -1;
            Rectangle band = new Rectangle(x1, y1, x2 - x1, y2 - y1);

            // 字模读数（确定性，先算出来备用）
            long tplVal = -1;
            {
                int tx1 = Math.Max(0, icon.X + 440);
                int tx2 = Math.Min(bmp.Width, Math.Min(limitX, icon.X + 700));
                int ty1 = Math.Max(0, icon.Y - 42);
                int ty2 = Math.Min(bmp.Height, icon.Y + 2);
                if (tx2 - tx1 >= 20)
                {
                    string wd = ReadWhiteDigits(bmp, new Rectangle(tx1, ty1, tx2 - tx1, ty2 - ty1), icon.Y);
                    if (wd.Length > 0 && wd.Length <= 12) long.TryParse(wd, out tplVal);
                }
            }

            int[] scales = new int[] { 4, 3, 6 };
            for (int i = 0; i < scales.Length; i++)
            {
                string text = OcrAreaTextScale(bmp, band, scales[i]);
                string d = digitsOf(text);
                if (d.Length == 0 || d.Length > 12) continue;
                long v;
                if (!long.TryParse(d, out v)) continue;

                if (tplVal >= 0)
                {
                    // 两路一致才采信（避免多读/漏读一位）
                    if (v == tplVal) return v;
                    continue;
                }
                return v;      // 没有字模结果时退回 OCR
            }
            if (tplVal >= 0) return tplVal;
            return -1;

            return -1;
        }

        private static bool ReadFracByIcon(Bitmap bmp, System.Drawing.Point icon, int limitX,
                                           out long value, out long cap)
        {
            value = -1; cap = -1;

            // 数值文字在图标中心略偏上
            int x1 = Math.Max(0, icon.X + 528);
            int x2 = Math.Min(bmp.Width, Math.Min(limitX, icon.X + 628));
            int y1 = Math.Max(0, icon.Y - 42);
            int y2 = Math.Min(bmp.Height, icon.Y + 2);    // 下边界收紧：倒计时那行不能进来
            if (x2 - x1 < 30) return false;
            Rectangle band = new Rectangle(x1, y1, x2 - x1, y2 - y1);

            long v, c;
            string dbg;

            // ① 分子：白体字模识别（多裁几种区域，只采用通过合理性校验的结果）
            Rectangle[] bands = new Rectangle[]
            {
                band,
                new Rectangle(Math.Min(Math.Max(0, bmp.Width - 40), icon.X + 505), icon.Y - 42, 120, 44),
                new Rectangle(Math.Min(Math.Max(0, bmp.Width - 40), icon.X + 545), icon.Y - 42, 80, 44),
            };
            for (int bi = 0; bi < bands.Length; bi++)
            {
                Rectangle bb = bands[bi];
                bb.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height));
                if (bb.Width < 20 || bb.Height < 12) continue;
                string num = ReadWhiteDigits(bmp, bb, icon.Y);
                if (num.Length == 0 || num.Length > 3) continue;
                long nv;
                if (!long.TryParse(num, out nv)) continue;

                // 分母按图标所在列判定：右列=銀幣(100)，左列=魔族貢品(10)
                long cv = (icon.X > bmp.Width * 0.45) ? 100 : 10;

                // 合理性：分子不能超过分母（銀幣 ≤100、魔族貢品 ≤10）
                if (nv < 0 || nv > cv) continue;
                value = nv; cap = cv;
                return true;
            }

            // ② 回退：旧字模集
            if (DigitReader.ReadFraction(bmp, band, false, out v, out c, out dbg)) { value = v; cap = c; return true; }
            if (DigitReader.ReadFraction(bmp, band, true, out v, out c, out dbg)) { value = v; cap = c; return true; }

            // ② 回退：裁剪放大 OCR，尝试多个倍数
            int[] scales = new int[] { 12, 10, 8, 6 };
            for (int i = 0; i < scales.Length; i++)
            {
                string text = OcrAreaTextScale(bmp, band, scales[i]);
                if (ParseFractionText(text, out v, out c)) { value = v; cap = c; return true; }
            }
            return false;
        }

        /// <summary>OCR 读分母（灰体小字），只返回分母数值。</summary>
        private static long ReadDenominatorByOcr(Bitmap bmp, Rectangle band)
        {
            int[] scales = new int[] { 12, 10, 8 };
            for (int i = 0; i < scales.Length; i++)
            {
                List<OcrWord> ws = Ocr.ReadWords(bmp, band, scales[i], false);
                for (int k = 0; k < ws.Count; k++)
                {
                    string t = ws[k].Text ?? "";
                    for (int q = 0; q < t.Length; q++)
                    {
                        if (t[q] != '/') continue;
                        string b = digitsOf(t.Substring(q + 1));
                        long cv;
                        if (b.Length > 0 && long.TryParse(b, out cv)) return cv;
                    }
                    // 词本身可能只有分母
                    if (t.Length > 0 && t[0] >= '0' && t[0] <= '9' && ws.Count > 1 && k > 0)
                    {
                        string b2 = digitsOf(t);
                        long cv2;
                        if (b2.Length > 0 && long.TryParse(b2, out cv2)) return cv2;
                    }
                }
            }
            return -1;
        }

        /// <summary>按指定倍数裁剪放大后 OCR，返回只含数字与斜杠的文本。</summary>
        private static string OcrAreaTextScale(Bitmap bmp, Rectangle area, int scale)
        {
            string text = "";
            List<OcrWord> ws = Ocr.ReadWords(bmp, area, scale, false);
            if (ws.Count == 0) ws = Ocr.ReadWords(bmp, area, scale, true, 200);
            for (int i = 0; i < ws.Count; i++)
            {
                string t = ws[i].Text ?? "";
                for (int k = 0; k < t.Length; k++)
                {
                    char ch = t[k];
                    if (ch >= '0' && ch <= '9') text += ch;
                    else if (ch == '/' || ch == '|' || ch == '丨') text += '/';
                }
            }
            return text;
        }

        /// <summary>从 "83/100" / "1/10" 这类文本解析分子分母。</summary>
        private static bool ParseFractionText(string text, out long value, out long cap)
        {
            value = -1; cap = -1;
            if (string.IsNullOrEmpty(text)) return false;
            int slash = text.IndexOf('/');
            if (slash <= 0) return false;
            string a = text.Substring(0, slash);
            string b = text.Substring(slash + 1);
            long va, vb;
            if (a.Length == 0 || b.Length == 0) return false;
            if (!long.TryParse(a, out va) || !long.TryParse(b, out vb)) return false;
            if (va < 0 || vb <= 0) return false;
            value = va; cap = vb;
            return true;
        }

        private static List<OcrWord> RightOf(List<OcrWord> words, System.Drawing.Point icon)
        {
            return RightOf(words, icon, int.MaxValue);
        }

        private static List<OcrWord> RightOf(List<OcrWord> words, System.Drawing.Point icon, int limitX)
        {
            List<OcrWord> picked = new List<OcrWord>();
            for (int i = 0; i < words.Count; i++)
            {
                OcrWord w = words[i];
                if (w.X <= icon.X) continue;
                if (w.X >= limitX) continue;
                if (Math.Abs(w.Y - icon.Y) > 30) continue;
                string t = w.Text ?? "";
                if (t.Length == 0) continue;
                bool ok = false;
                for (int k = 0; k < t.Length; k++)
                    if ((t[k] >= '0' && t[k] <= '9') || t[k] == '/' || t[k] == '|' || t[k] == '丨') ok = true;
                if (ok) picked.Add(w);
            }
            picked.Sort(delegate (OcrWord a, OcrWord b) { return a.X.CompareTo(b.X); });
            return picked;
        }

        private static long ReadNumberRightOf(List<OcrWord> words, System.Drawing.Point icon, int limitX)
        {
            List<OcrWord> picked = RightOf(words, icon, limitX);
            string text = "";
            for (int i = 0; i < picked.Count && i < 6; i++) text += picked[i].Text;
            string d = digitsOf(text);
            if (d.Length == 0 || d.Length > 12) return -1;
            long v;
            return long.TryParse(d, out v) ? v : -1;
        }

        private static bool ReadFracRightOf(List<OcrWord> words, System.Drawing.Point icon,
                                            out long value, out long cap)
        {
            value = -1; cap = -1;
            List<OcrWord> picked = RightOf(words, icon);

            // 拼成一段文本，保留斜杠
            string text = "";
            for (int i = 0; i < picked.Count && i < 8; i++)
            {
                string t = picked[i].Text ?? "";
                string c = "";
                for (int k = 0; k < t.Length; k++)
                {
                    char ch = t[k];
                    if (ch >= '0' && ch <= '9') c += ch;
                    else if (ch == '/' || ch == '|' || ch == '丨') c += '/';
                }
                text += c;
            }

            var m = System.Text.RegularExpressions.Regex.Match(text, @"(\d{1,9})/(\d{1,9})");
            if (m.Success)
            {
                long a, b;
                if (long.TryParse(m.Groups[1].Value, out a) && long.TryParse(m.Groups[2].Value, out b))
                { value = a; cap = b; return true; }
            }

            // 退回：前两段数字
            List<string> groups = new List<string>();
            string cur = "";
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] >= '0' && text[i] <= '9') cur += text[i];
                else if (cur.Length > 0) { groups.Add(cur); cur = ""; }
            }
            if (cur.Length > 0) groups.Add(cur);
            if (groups.Count >= 2)
            {
                long a, b;
                if (long.TryParse(groups[0], out a) && long.TryParse(groups[1], out b))
                { value = a; cap = b; return true; }
            }
            return false;
        }

        private static string digitsOf(string t)
        {
            if (t == null) return "";
            string d = "";
            for (int i = 0; i < t.Length; i++) if (t[i] >= '0' && t[i] <= '9') d += t[i];
            return d;
        }


        private static bool hasDigit(string t)
        {
            for (int i = 0; i < t.Length; i++) if (t[i] >= '0' && t[i] <= '9') return true;
            return false;
        }

        /// <summary>清洗文本：去掉逗号/空格等，只留数字与斜杠。</summary>
        private static string clean(string t)
        {
            if (t == null) return "";
            string o = "";
            for (int i = 0; i < t.Length; i++)
            {
                char ch = t[i];
                if (ch >= '0' && ch <= '9') o += ch;
                else if (ch == '/' || ch == '|' || ch == '丨' || ch == '／') o += '/';
            }
            return o;
        }

        private static long parseInt(string text)
        {
            string d = clean(text).Replace("/", "");
            if (d.Length == 0 || d.Length > 12) return -1;
            long v;
            return long.TryParse(d, out v) ? v : -1;
        }

        private static bool parseFrac(string text, out long value, out long cap)
        {
            value = -1; cap = -1;
            string c = clean(text);
            int slash = c.IndexOf('/');
            if (slash <= 0) return false;
            string a = c.Substring(0, slash), b = c.Substring(slash + 1);
            if (a.Length == 0) return false;
            long va, vb = -1;
            if (!long.TryParse(a, out va)) return false;
            vb = -1;
            if (b.Length > 0) long.TryParse(b, out vb);
            value = va; cap = vb;
            return true;
        }

        /// <summary>标签所在列（标签左侧 30% 到下一个标签之前）里，标签右侧的整数。</summary>
        /// <summary>同上，但解析成 分子/分母。</summary>
        /// <summary>行里最右边那段数字（标签在左、数值在右）。</summary>
        private static long RightMostNumber(List<OcrWord> row, long fallback)
        {
            for (int i = row.Count - 1; i >= 0; i--)
            {
                string d = Digits(row[i].Text);
                if (d.Length >= 1 && d.Length <= 12)
                {
                    long v;
                    if (long.TryParse(d, out v)) return v;
                }
            }
            return fallback;
        }

        /// <summary>行里最右边的 "a / b"，或单独一个数字。</summary>
        private static void RightMostFraction(List<OcrWord> row, out long value, out long cap)
        {
            value = -1; cap = -1;

            // 先把右侧的文本按 x 排好
            string tail = "";
            for (int i = row.Count - 1; i >= 0 && i >= row.Count - 6; i--) tail = row[i].Text + " " + tail;

            Match m = Regex.Match(tail.Replace(" ", ""), @"(\d{1,7})[/|丨](\d{1,7})");
            if (m.Success)
            {
                long.TryParse(m.Groups[1].Value, out value);
                long.TryParse(m.Groups[2].Value, out cap);
                if (value > 0) return;
            }

            // 斜杠可能被识别成别的符号：取最后两段数字
            List<long> nums = new List<long>();
            for (int i = 0; i < row.Count; i++)
            {
                string d = Digits(row[i].Text);
                if (d.Length >= 1 && d.Length <= 7)
                {
                    long v;
                    if (long.TryParse(d, out v)) nums.Add(v);
                }
            }
            if (nums.Count >= 2) { value = nums[nums.Count - 2]; cap = nums[nums.Count - 1]; }
            else if (nums.Count == 1) value = nums[0];
        }
    }
}
