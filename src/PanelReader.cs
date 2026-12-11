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
        /// <summary>调试：把裁剪区域存盘（排查用）</summary>
        private static void DebugDump(Bitmap src, Rectangle rc, string tag)
        {
            try
            {
                string dir = System.IO.Path.Combine(MainWindow.AppDir, "panel-debug");
                System.IO.Directory.CreateDirectory(dir);
                rc.Intersect(new Rectangle(0, 0, src.Width, src.Height));
                if (rc.Width <= 0 || rc.Height <= 0) return;
                using (Bitmap c = src.Clone(rc, src.PixelFormat))
                    c.Save(System.IO.Path.Combine(dir, tag + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            catch { }
        }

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
            { r.Silver = v; r.SilverCap = c; }
            if (r.Tribute < 0 && tp.HasValue && ReadFracRightOf(words, tp.Value, out v, out c))
            { r.Tribute = v; r.TributeCap = c; }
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

        private static long ReadIntByIcon(Bitmap bmp, System.Drawing.Point icon, int limitX)
        {
            int x1 = Math.Max(0, icon.X + 470);
            int x2 = Math.Min(bmp.Width, Math.Min(limitX, icon.X + 680));
            int y1 = Math.Max(0, icon.Y - 46);
            int y2 = Math.Min(bmp.Height, icon.Y + 10);
            if (x2 - x1 < 30) return -1;
            Rectangle band = new Rectangle(x1, y1, x2 - x1, y2 - y1);
            DebugDump(bmp, band, "int_" + icon.X + "_" + icon.Y);

            int[] scales = new int[] { 4, 6, 3 };
            for (int i = 0; i < scales.Length; i++)
            {
                string text = OcrAreaTextScale(bmp, band, scales[i]);
                string d = digitsOf(text);
                if (d.Length > 0 && d.Length <= 12)
                {
                    long v;
                    if (long.TryParse(d, out v)) return v;
                }
            }
            return -1;
        }

        private static bool ReadFracByIcon(Bitmap bmp, System.Drawing.Point icon, int limitX,
                                           out long value, out long cap)
        {
            value = -1; cap = -1;

            // 数值文字在图标中心略偏上
            int x1 = Math.Max(0, icon.X + 528);
            int x2 = Math.Min(bmp.Width, Math.Min(limitX, icon.X + 628));
            int y1 = Math.Max(0, icon.Y - 44);
            int y2 = Math.Min(bmp.Height, icon.Y + 6);
            if (x2 - x1 < 30) return false;
            Rectangle band = new Rectangle(x1, y1, x2 - x1, y2 - y1);
            DebugDump(bmp, band, "frac_" + icon.X + "_" + icon.Y);

            long v, c;
            string dbg;

            // ① 字模识别（投影分割 + 模板匹配，不开 OCR 子进程）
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
                if (Math.Abs(w.Y - icon.Y) > 58) continue;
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
