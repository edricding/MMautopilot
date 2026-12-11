using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace HermesLite
{
    /// <summary>
    /// 数字字模识别：投影分割 + 逐字模板比对。
    /// 两套字模：digits/（HUD 大字号）、digits-small/（银币/贡品那种小字号）。
    /// 现在用来纠正 Windows OCR 的个别字形错误（比如把 1 认成 2）。
    /// </summary>
    public static class DigitReader
    {
        private const int GW = 16, GH = 24;
        private static Dictionary<char, List<float[]>> _big;
        private static Dictionary<char, List<float[]>> _small;

        private static Dictionary<char, List<float[]>> LoadSet(string folder)
        {
            Dictionary<char, List<float[]>> set = new Dictionary<char, List<float[]>>();
            try
            {
                string dir = Path.Combine(MainWindow.AppDir, "templates", folder);
                if (!Directory.Exists(dir)) return set;
                string[] files = Directory.GetFiles(dir, "*.png");
                for (int i = 0; i < files.Length; i++)
                {
                    char d = Path.GetFileNameWithoutExtension(files[i])[0];
                    if (d < '0' || d > '9') continue;
                    using (Bitmap b = new Bitmap(files[i]))
                    {
                        List<float[]> list;
                        if (!set.TryGetValue(d, out list)) { list = new List<float[]>(); set[d] = list; }
                        list.Add(ToVector(b));
                    }
                }
            }
            catch { }
            return set;
        }

        private static Dictionary<char, List<float[]>> Big { get { if (_big == null) _big = LoadSet("digits"); return _big; } }
        private static Dictionary<char, List<float[]>> Small { get { if (_small == null) _small = LoadSet("digits-small"); return _small; } }

        private static float[] ToVector(Bitmap b)
        {
            float[] v = new float[GW * GH];
            using (Bitmap small = new Bitmap(GW, GH, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(b, 0, 0, GW, GH);
                }
                for (int y = 0; y < GH; y++)
                    for (int x = 0; x < GW; x++)
                    {
                        Color c = small.GetPixel(x, y);
                        v[y * GW + x] = (c.R + c.G + c.B) / 3f;
                    }
            }
            return v;
        }

        /// <summary>投影分割：返回每个字形的横向范围（相对放大后的坐标）。</summary>
        private static List<int[]> SegmentColumns(Bitmap big)
        {
            List<int[]> segs = new List<int[]>();
            int w = big.Width, h = big.Height;
            if (w < 8 || h < 8) return segs;

            bool[,] mask = new bool[w, h];
            int[] proj = new int[w];
            int maxp = 0;
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    Color c = big.GetPixel(x, y);
                    int r = c.R, g = c.G, b = c.B;
                    int mn = Math.Min(r, Math.Min(g, b));
                    int mx = Math.Max(r, Math.Max(g, b));
                    int lum = (r * 299 + g * 587 + b * 114) / 1000;
                    if (lum >= 145 && (mx - mn) <= 42)
                    {
                        mask[x, y] = true;
                        proj[x]++;
                    }
                }
                if (proj[x] > maxp) maxp = proj[x];
            }
            if (maxp == 0) return segs;

            int low = Math.Max(1, (int)(maxp * 0.10));
            int start = -1;
            for (int x = 0; x < w; x++)
            {
                if (proj[x] > low)
                {
                    if (start < 0) start = x;
                }
                else if (start >= 0)
                {
                    if (x - start >= 3) segs.Add(new int[] { start, x });
                    start = -1;
                }
            }
            if (start >= 0 && w - start >= 3) segs.Add(new int[] { start, w });

            // 去掉过窄的（逗号、斜杠这类分隔符）
            if (segs.Count == 0) return segs;
            List<int> widths = new List<int>();
            for (int i = 0; i < segs.Count; i++) widths.Add(segs[i][1] - segs[i][0]);
            widths.Sort();
            int median = widths[widths.Count / 2];
            List<int[]> keep = new List<int[]>();
            for (int i = 0; i < segs.Count; i++)
                if (segs[i][1] - segs[i][0] >= median * 0.55) keep.Add(segs[i]);

            // 把 mask 的垂直范围和段一起带出去（用矩形表示）
            for (int i = 0; i < keep.Count; i++)
            {
                int x1 = keep[i][0], x2 = keep[i][1];
                int y1 = int.MaxValue, y2 = -1;
                for (int x = x1; x < x2; x++)
                    for (int y = 0; y < h; y++)
                        if (mask[x, y]) { if (y < y1) y1 = y; if (y > y2) y2 = y; }
                keep[i] = new int[] { x1, Math.Max(y1, 0), x2, y2 < 0 ? h : y2 + 1 };
            }
            return keep;
        }

        /// <summary>
        /// 把 OCR 认出来的一串数字用字模纠正。
        /// 只有当字形数量和 OCR 数字数量一致、且模板匹配「很有把握」时才改。
        /// </summary>
        /// <summary>
        /// 纯靠字形读 "分子/分母"（不依赖 OCR）：
        /// 投影分割后，宽度明显小于中位数的那一段就是斜杠，它左边是分子、右边是分母。
        /// 任何一个字形认不准就返回 false，交给 OCR 兜底。
        /// </summary>
        public static bool ReadFraction(Bitmap window, Rectangle region, bool small,
                                        out long value, out long cap, out string debug)
        {
            value = -1; cap = -1; debug = "";
            Dictionary<char, List<float[]>> set = small ? Small : Big;
            if (set.Count < 2) return false;

            Rectangle rc = region;
            rc.Intersect(new Rectangle(0, 0, window.Width, window.Height));
            if (rc.Width < 16 || rc.Height < 10) return false;

            int up = small ? 8 : 5;
            // 左边多切掉 4px，避开图标残留的边
            rc = new Rectangle(rc.X + 4, rc.Y, Math.Max(8, rc.Width - 4), rc.Height);

            using (Bitmap big = new Bitmap(rc.Width * up, rc.Height * up, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(big))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(window, new Rectangle(0, 0, big.Width, big.Height), rc, GraphicsUnit.Pixel);
                }

                bool[,] mask;
                List<int[]> segs = SegmentAll(big, 0.12, out mask);
                if (segs.Count < 3) { debug = "segs=" + segs.Count; return false; }

                List<int> widths = new List<int>();
                for (int i = 0; i < segs.Count; i++) widths.Add(segs[i][1] - segs[i][0]);
                List<int> sorted = new List<int>(widths);
                sorted.Sort();
                int median = sorted[sorted.Count / 2];

                // 斜杠 = 窄 && 倾斜。数字 1 也窄，但是竖直的。
                int sepIndex = -1;
                double bestSlope = 0;
                for (int i = 0; i < segs.Count; i++)
                {
                    if (widths[i] >= median * 0.72) continue;
                    double slope = Slope(mask, segs[i]);
                    if (Math.Abs(slope) > 0.20 && Math.Abs(slope) > bestSlope)
                    {
                        bestSlope = Math.Abs(slope);
                        sepIndex = i;
                    }
                }
                if (sepIndex <= 0 || sepIndex >= segs.Count - 1) { debug = "无斜杠(" + segs.Count + "段)"; return false; }

                string num = ClassifyAll(big, segs, 0, sepIndex, set, out debug);
                if (num == null) return false;
                string den = ClassifyAll(big, segs, sepIndex + 1, segs.Count, set, out debug);
                if (den == null) return false;

                long v, c;
                if (!long.TryParse(num, out v) || !long.TryParse(den, out c)) return false;
                value = v; cap = c;
                debug = num + "/" + den + " (" + segs.Count + " segs)";
                return true;
            }
        }

        /// <summary>逐行重心斜率：竖直的字接近 0，斜杠明显不为 0。</summary>
        private static double Slope(bool[,] mask, int[] seg)
        {
            int x1 = seg[0], x2 = seg[1], y1 = seg[1], y2 = seg[3];
            x1 = seg[0]; x2 = seg[2]; y1 = seg[1]; y2 = seg[3];
            double first = double.NaN, last = double.NaN;
            int rows = 0;
            for (int y = y1; y < y2; y++)
            {
                double sum = 0; int cnt = 0;
                for (int x = x1; x < x2; x++) if (mask[x, y]) { sum += x; cnt++; }
                if (cnt == 0) continue;
                double cx = sum / cnt;
                if (double.IsNaN(first)) first = cx;
                last = cx;
                rows++;
            }
            if (rows < 4 || double.IsNaN(first) || double.IsNaN(last)) return 0;
            return (last - first) / Math.Max(1, rows);
        }

        /// <summary>把一个段落区间里的所有字形逐字识别，拼成数字串；有认不准的就返回 null。</summary>
        private static string ClassifyAll(Bitmap big, List<int[]> segs, int from, int to,
                                          Dictionary<char, List<float[]>> set, out string debug)
        {
            debug = "";
            string result = "";
            for (int i = from; i < to; i++)
            {
                int[] s = segs[i];
                Rectangle gr = new Rectangle(s[0], s[1], Math.Max(1, s[2] - s[0]), Math.Max(1, s[3] - s[1]));
                if (gr.Right > big.Width || gr.Bottom > big.Height) return null;

                float[] vec;
                using (Bitmap glyph = big.Clone(gr, PixelFormat.Format32bppArgb))
                    vec = ToVector(glyph);

                char best = '?';
                double bestScore = double.MaxValue, second = double.MaxValue;
                foreach (KeyValuePair<char, List<float[]>> kv in set)
                {
                    for (int si = 0; si < kv.Value.Count; si++)
                    {
                        float[] tpl = kv.Value[si];
                        double sum = 0;
                        for (int k = 0; k < vec.Length; k++) sum += Math.Abs(vec[k] - tpl[k]);
                        double avg = sum / vec.Length;
                        if (avg < bestScore) { second = bestScore; bestScore = avg; best = kv.Key; }
                        else if (avg < second) second = avg;
                    }
                }
                debug += best + "(" + bestScore.ToString("0") + ") ";
                if (best == '?' || bestScore > 46 || (second - bestScore) < 10) return null;
                result += best;
            }
            return result;
        }

        /// <summary>投影分割，保留窄段（斜杠/逗号）。lowRatio 是判定缝隙的比例。</summary>
        private static List<int[]> SegmentAll(Bitmap big, double lowRatio)
        {
            bool[,] ignoreMask;
            return SegmentAll(big, lowRatio, out ignoreMask);
        }

        private static List<int[]> SegmentAll(Bitmap big, double lowRatio, out bool[,] outMask)
        {
            List<int[]> segs = new List<int[]>();
            int w = big.Width, h = big.Height;
            bool[,] mask = new bool[Math.Max(w, 8), Math.Max(h, 8)];
            outMask = mask;
            if (w < 8 || h < 8) return segs;

            int[] proj = new int[w];
            int maxp = 0;
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    Color c = big.GetPixel(x, y);
                    int r = c.R, g = c.G, b = c.B;
                    int mn = Math.Min(r, Math.Min(g, b));
                    int mx = Math.Max(r, Math.Max(g, b));
                    int lum = (r * 299 + g * 587 + b * 114) / 1000;
                    if (lum >= 130 && (mx - mn) <= 45) { mask[x, y] = true; proj[x]++; }
                }
                if (proj[x] > maxp) maxp = proj[x];
            }
            outMask = mask;
            if (maxp == 0) return segs;

            int low = Math.Max(1, (int)(maxp * lowRatio));
            int start = -1;
            for (int x = 0; x < w; x++)
            {
                if (proj[x] > low)
                {
                    if (start < 0) start = x;
                }
                else if (start >= 0)
                {
                    if (x - start >= 2) segs.Add(MakeBox(mask, start, x, h));
                    start = -1;
                }
            }
            if (start >= 0 && w - start >= 2) segs.Add(MakeBox(mask, start, w, h));
            segs.RemoveAll(delegate (int[] b) { return b[3] - b[1] < 4; });
            return segs;
        }

        private static int[] MakeBox(bool[,] mask, int x1, int x2, int h)
        {
            int y1 = int.MaxValue, y2 = -1;
            for (int x = x1; x < x2; x++)
                for (int y = 0; y < h; y++)
                    if (mask[x, y]) { if (y < y1) y1 = y; if (y > y2) y2 = y; }
            if (y1 == int.MaxValue) { y1 = 0; y2 = h - 1; }
            return new int[] { x1, y1, x2, y2 + 1 };
        }

        public static string Correct(Bitmap window, Rectangle region, string ocrDigits, bool small, out string debug)
        {
            debug = "";
            Dictionary<char, List<float[]>> set = small ? Small : Big;
            if (set.Count < 2 || string.IsNullOrEmpty(ocrDigits)) return ocrDigits;

            int up = small ? 6 : 4;
            Rectangle rc = region;
            rc.Intersect(new Rectangle(0, 0, window.Width, window.Height));
            if (rc.Width < 10 || rc.Height < 10) return ocrDigits;

            List<int[]> segs;
            using (Bitmap big = new Bitmap(rc.Width * up, rc.Height * up, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(big))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(window, new Rectangle(0, 0, big.Width, big.Height), rc, GraphicsUnit.Pixel);
                }
                segs = SegmentColumns(big);
                if (segs.Count != ocrDigits.Length)
                {
                    debug = "seg=" + segs.Count + " ocr=" + ocrDigits.Length;
                    return ocrDigits;
                }

                char[] outChars = ocrDigits.ToCharArray();
                for (int i = 0; i < segs.Count; i++)
                {
                    int[] s = segs[i];
                    Rectangle gr = new Rectangle(s[0], s[1], Math.Max(1, s[2] - s[0]), Math.Max(1, s[3] - s[1]));
                    float[] vec;
                    using (Bitmap glyph = big.Clone(gr, PixelFormat.Format32bppArgb))
                        vec = ToVector(glyph);

                    char best = '?';
                    double bestScore = double.MaxValue, secondScore = double.MaxValue;
                    foreach (KeyValuePair<char, List<float[]>> kv in set)
                    {
                        for (int si = 0; si < kv.Value.Count; si++)
                        {
                            float[] tpl = kv.Value[si];
                            double sum = 0;
                            for (int k = 0; k < vec.Length; k++) sum += Math.Abs(vec[k] - tpl[k]);
                            double avg = sum / vec.Length;
                            if (avg < bestScore) { secondScore = bestScore; bestScore = avg; best = kv.Key; }
                            else if (avg < secondScore) secondScore = avg;
                        }
                    }

                    // 只在「明显更像另一个数字」时纠正 OCR
                    double margin = secondScore - bestScore;
                    bool confident = bestScore < 42 && margin > 12 && best != '?';
                    debug += best + "(" + bestScore.ToString("0") + "/" + margin.ToString("0") + ") ";
                    if (confident) outChars[i] = best;
                }
                return new string(outChars);
            }
        }
    }
}
