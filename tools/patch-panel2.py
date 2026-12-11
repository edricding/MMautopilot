# -*- coding: utf-8 -*-
"""干净地替换 PanelReader 的 ReadFracByIcon：优先 DigitReader 字模识别，失败回退裁剪 OCR"""
import io
import re

repo = r'E:\Project\GIT\MMautopilot'
p = repo + r'\src\PanelReader.cs'
s = io.open(p, encoding='utf-8').read()

start = s.find('        private static bool ReadFracByIcon(')
end = s.find('        private static List<OcrWord> RightOf(List<OcrWord> words, System.Drawing.Point icon)')
assert start > 0 and end > start, (start, end)

new_block = '''        private static bool ReadFracByIcon(Bitmap bmp, System.Drawing.Point icon, int limitX,
                                           out long value, out long cap)
        {
            value = -1; cap = -1;

            // 数值文字在图标中心略偏上
            int x1 = Math.Max(0, icon.X + 470);
            int x2 = Math.Min(bmp.Width, Math.Min(limitX, icon.X + 700));
            int y1 = Math.Max(0, icon.Y - 46);
            int y2 = Math.Min(bmp.Height, icon.Y + 10);
            if (x2 - x1 < 30) return false;
            Rectangle band = new Rectangle(x1, y1, x2 - x1, y2 - y1);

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

'''
s = s[:start] + new_block + s[end:]

# 金幣改用适中倍数裁剪 OCR
old_int = s[s.find('        private static long ReadIntByIcon('):s.find('        private static bool ReadFracByIcon(')]
new_int = '''        private static long ReadIntByIcon(Bitmap bmp, System.Drawing.Point icon, int limitX)
        {
            int x1 = Math.Max(0, icon.X + 470);
            int x2 = Math.Min(bmp.Width, Math.Min(limitX, icon.X + 680));
            int y1 = Math.Max(0, icon.Y - 46);
            int y2 = Math.Min(bmp.Height, icon.Y + 10);
            if (x2 - x1 < 30) return -1;
            Rectangle band = new Rectangle(x1, y1, x2 - x1, y2 - y1);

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

'''
s = s.replace(old_int, new_int, 1)

io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('patched cleanly')
