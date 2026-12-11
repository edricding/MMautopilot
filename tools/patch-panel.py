# -*- coding: utf-8 -*-
"""PanelReader：金幣用 OCR 裁剪放大；銀幣/魔族貢品改用 DigitReader 字模识别（失败再回退 OCR）"""
import io

repo = r'E:\Project\GIT\MMautopilot'
p = repo + r'\src\PanelReader.cs'
s = io.open(p, encoding='utf-8').read()

# 1) 金幣：裁剪 OCR 参数改为图标右侧 470~660、x4
s = s.replace('''        private static long ReadIntByIcon(Bitmap bmp, System.Drawing.Point icon, int limitX)
        {
            string text = OcrAreaText(bmp, ValueArea(bmp, icon, limitX));''',
'''        private static long ReadIntByIcon(Bitmap bmp, System.Drawing.Point icon, int limitX)
        {
            // 金幣数字较宽，用适中放大倍数最稳
            var band = new Rectangle(Math.Max(0, icon.X + 470), Math.Max(0, icon.Y - 46),
                                     Math.Max(60, Math.Min(limitX, icon.X + 660) - Math.Max(0, icon.X + 470)),
                                     52);
            string text = OcrAreaTextScale(bmp, band, 4);
            if (digitsOf(text).Length == 0) text = OcrAreaText(bmp, ValueArea(bmp, icon, limitX));''')

# 2) 分数：DigitReader 优先
old_frac = s[s.find('        private static bool ReadFracByIcon('):s.find('        /// <summary>图标右侧同一行的整数')]
new_frac = '''        private static bool ReadFracByIcon(Bitmap bmp, System.Drawing.Point icon, int limitX,
                                           out long value, out long cap)
        {
            value = -1; cap = -1;

            // 数值文字在图标中心略偏上
            int x1 = Math.Max(0, icon.X + 470);
            int x2 = Math.Min(bmp.Width, Math.Min(limitX, icon.X + 700));
            int y1 = Math.Max(0, icon.Y - 46);
            int y2 = Math.Min(bmp.Height, icon.Y + 10);
            if (x2 - x1 < 30) return false;
            var band = new Rectangle(x1, y1, x2 - x1, y2 - y1);

            // ① 字模识别（不开 OCR 子进程，最快最稳）
            long v, c;
            string dbg;
            if (DigitReader.ReadFraction(bmp, band, false, out v, out c, out dbg)) { value = v; cap = c; return true; }
            if (DigitReader.ReadFraction(bmp, band, true, out v, out c, out dbg)) { value = v; cap = c; return true; }

            // ② 回退：裁剪放大 OCR（多个倍数，取第一个能解析出 a/b 的）
            int[] scales = new int[] { 12, 10, 8 };
            for (int i = 0; i < scales.Length; i++)
            {
                string text = OcrAreaTextScale(bmp, band, scales[i]);
                if (ParseFraction(text, out v, out c)) { value = v; cap = c; return true; }
            }
            return false;
        }

        /// <summary>按指定倍数裁剪放大后 OCR，返回清洗过的文本。</summary>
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
                    else if (ch == '/' || ch == '|' || ch == '丨' || ch == '／') text += '/';
                }
            }
            return text;
        }

        /// <summary>从 "83/100" 或 "1/10" 解析出分子分母。</summary>
        private static bool ParseFraction(string text, out long value, out long cap)
        {
            value = -1; cap = -1;
            if (string.IsNullOrEmpty(text)) return false;
            int slash = text.IndexOf('/');
            string a = slash >= 0 ? text.Substring(0, slash) : "";
            string b = slash >= 0 ? text.Substring(slash + 1) : "";
            long va, vb;
            if (a.Length > 0 && b.Length > 0 &&
                long.TryParse(a, out va) && long.TryParse(b, out vb))
            {
                value = va; cap = vb; return true;
            }
            return false;
        }

'''
s = s.replace(old_frac, new_frac, 1)
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('panel reader uses DigitReader for fractions')
print('OcrAreaTextScale added:', 'OcrAreaTextScale' in s)
