using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace HermesLite
{
    public class OcrWord
    {
        public int X, Y, W, H;
        public string Text = "";
    }

    /// <summary>
    /// 文字识别：调用 Windows 内置 OCR（Windows.Media.Ocr）。
    /// 走一个 STA 的 PowerShell 子进程，避免在 .NET Framework 里做 WinRT interop。
    /// 只读取截图，不联网、不改游戏。
    /// </summary>
    public static class Ocr
    {
        public static List<OcrWord> ReadWords(Bitmap src, Rectangle region, int upscale, bool binarize)
        {
            return ReadWords(src, region, upscale, binarize, 235);
        }

        public static List<OcrWord> ReadWords(Bitmap src, Rectangle region, int upscale, bool binarize, int threshold)
        {
            List<OcrWord> words = new List<OcrWord>();
            if (src == null) return words;

            Rectangle rc = region;
            rc.Intersect(new Rectangle(0, 0, src.Width, src.Height));
            if (rc.Width < 8 || rc.Height < 8) return words;

            string dir = Path.Combine(MainWindow.AppDir, "ocr-tmp");
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
            string tmp = Path.Combine(dir, "ocr-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png");
            string outFile = tmp + ".txt";

            try
            {
                using (Bitmap big = new Bitmap(rc.Width * upscale, rc.Height * upscale, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(big))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        g.DrawImage(src, new Rectangle(0, 0, big.Width, big.Height), rc, GraphicsUnit.Pixel);
                    }
                    if (binarize) Binarize(big, threshold);
                    using (MemoryStream ms = new MemoryStream())
                    {
                        big.Save(ms, ImageFormat.Png);
                        File.WriteAllBytes(tmp, ms.ToArray());
                    }
                }

                string script = Path.Combine(MainWindow.AppDir, "ocr.ps1");
                if (!File.Exists(script)) return words;

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell\\v1.0\\powershell.exe");
                psi.Arguments = "-NoProfile -STA -ExecutionPolicy Bypass -File \"" + script + "\" -Path \"" + tmp + "\" -Out \"" + outFile + "\"";
                psi.UseShellExecute = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(20000);
                }

                if (File.Exists(outFile))
                {
                    string[] raw = File.ReadAllLines(outFile, Encoding.UTF8);
                    for (int i = 0; i < raw.Length; i++)
                    {
                        string t = raw[i].Trim();
                        if (t.Length == 0 || t.StartsWith("OCR_")) continue;
                        int bar = t.IndexOf('|');
                        if (bar <= 0) continue;
                        string[] nums = t.Substring(0, bar).Split(',');
                        if (nums.Length != 4) continue;
                        OcrWord w = new OcrWord();
                        if (!int.TryParse(nums[0], out w.X)) continue;
                        if (!int.TryParse(nums[1], out w.Y)) continue;
                        if (!int.TryParse(nums[2], out w.W)) continue;
                        if (!int.TryParse(nums[3], out w.H)) continue;
                        w.Text = t.Substring(bar + 1);
                        if (upscale > 1)   // OCR 拿到的是放大后的坐标，还原回原图
                        {
                            w.X /= upscale; w.Y /= upscale;
                            w.W /= upscale; w.H /= upscale;
                        }
                        words.Add(w);
                    }
                    try { File.Delete(outFile); } catch { }
                }
            }
            catch (Exception ex) { Program.L("ocr fail: " + ex.Message); }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
            return words;
        }

        /// <summary>把画面变成黑字白底，数字/文字对比更强，OCR 更准。</summary>
        private static void Binarize(Bitmap bmp, int threshold)
        {
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int bytes = Math.Abs(data.Stride) * bmp.Height;
                byte[] buf = new byte[bytes];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, buf, 0, bytes);
                for (int i = 0; i + 3 < buf.Length; i += 4)
                {
                    int b = buf[i], g = buf[i + 1], r = buf[i + 2];
                    int lum = (r * 299 + g * 587 + b * 114) / 1000;
                    byte v = lum > threshold ? (byte)0 : (byte)255;   // 亮字 → 黑
                    buf[i] = v; buf[i + 1] = v; buf[i + 2] = v; buf[i + 3] = 255;
                }
                System.Runtime.InteropServices.Marshal.Copy(buf, 0, data.Scan0, bytes);
            }
            finally { bmp.UnlockBits(data); }
        }
    }
}
