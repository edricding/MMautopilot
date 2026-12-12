using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace HermesLite
{
    /// <summary>一个 .mmap 脚本文件的摘要信息（列表用）。</summary>
    public class ScriptInfo
    {
        public string Id = "";
        public string Name = "";
        public string Type = "";
        public string Author = "";
        public string File = "";
        public string Desc = "";
        public string Folder = "";      // 相对 scripts 的子目录（空 = 根）
        public int Minutes = 0;
        public int Steps = 0;
        public int PostDelay = 0;   // 脚本自带的每轮后间隔（秒）
        public long Size = 0;
        public bool Broken = false;
        public string Error = "";
    }

    /// <summary>
    /// 脚本库：所有 *.mmap 都放在 exe 同级的 scripts 文件夹里。
    /// 用户可以直接往里拖文件，程序按目录签名变化自动重新读取。
    /// </summary>
    public static class ScriptStore
    {
        /// <summary>
        /// 唯一脚本库目录。
        /// 开发运行时在 <仓库根>\scripts（随 git 版本管理）；
        /// 如果不存在（比如把 bin 单独拷出去用），退回 exe 同级的 scripts。
        /// </summary>
        public static string Dir
        {
            get
            {
                string d = Resolve();
                try { if (!Directory.Exists(d)) Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        private static string Resolve()
        {
            string appDir = MainWindow.AppDir;
            try
            {
                DirectoryInfo parent = Directory.GetParent(appDir.TrimEnd('\\', '/'));
                if (parent != null)
                {
                    string repoScripts = Path.Combine(parent.FullName, "scripts");
                    if (Directory.Exists(repoScripts)) return repoScripts;
                }
            }
            catch { }
            return Path.Combine(appDir, "scripts");
        }

        /// <summary>目录签名：文件数 + 每个文件的修改时间，用来判断要不要重读。</summary>
        public static long Signature()
        {
            try
            {
                if (!Directory.Exists(Dir)) return 0;
                long h = 17;
                string[] files = Directory.GetFiles(Dir, "*.mmap", SearchOption.AllDirectories);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    h = h * 31 + files[i].Length;
                    h = h * 31 + File.GetLastWriteTimeUtc(files[i]).Ticks;
                }
                return h * 31 + files.Length;
            }
            catch { return 0; }
        }

        public static List<ScriptInfo> Load()
        {
            List<ScriptInfo> list = new List<ScriptInfo>();
            try
            {
                if (!Directory.Exists(Dir)) return list;
                string[] files = Directory.GetFiles(Dir, "*.mmap", SearchOption.AllDirectories);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    ScriptInfo info = Parse(files[i]);
                    if (info != null) list.Add(info);
                }
                // 目录在前，其次按名字
                list.Sort(delegate(ScriptInfo a, ScriptInfo b)
                {
                    int c = string.Compare(a.Folder, b.Folder, StringComparison.OrdinalIgnoreCase);
                    if (c != 0) return c;
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });
            }
            catch { }
            return list;
        }

        private static ScriptInfo Parse(string path)
        {
            ScriptInfo si = new ScriptInfo();
            // 相对 scripts 目录的路径（含子文件夹），Id 用 / 分隔保证唯一
            string rel = path;
            try { rel = path.Substring(Dir.Length).TrimStart(Path.DirectorySeparatorChar, '/'); } catch { rel = Path.GetFileName(path); }
            si.File = rel;
            string relNoExt = rel.Substring(0, rel.Length - Path.GetExtension(rel).Length);
            si.Id = relNoExt.Replace('\\', '/');
            int slash = relNoExt.LastIndexOfAny(new char[] { '\\', '/' });
            si.Folder = slash > 0 ? relNoExt.Substring(0, slash).Replace('\\', '/') : "";
            si.Name = Path.GetFileNameWithoutExtension(path);
            try
            {
                FileInfo fi = new FileInfo(path);
                si.Size = fi.Length;
                string text = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 4 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(text);
                if (root == null) throw new Exception("空文件");

                si.Name = Str(root, "name", si.Name);
                si.Type = Str(root, "type", "其他");
                si.Author = Str(root, "author", "未署名");
                si.Desc = Str(root, "description", "");
                si.Minutes = Int(root, "estMinutes", 0);
                si.PostDelay = Int(root, "postDelaySec", 0);

                object stepsObj;
                if (root.TryGetValue("steps", out stepsObj))
                {
                    System.Collections.IList steps = stepsObj as System.Collections.IList;
                    if (steps != null) si.Steps = steps.Count;
                }

                string fmt = Str(root, "format", "");
                if (fmt != "mmap") si.Broken = true;
            }
            catch (Exception ex)
            {
                si.Broken = true;
                si.Error = ex.Message;
            }
            return si;
        }

        private static string Str(Dictionary<string, object> d, string key, string fallback)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                string s = v as string;
                if (s != null && s.Trim().Length > 0) return s.Trim();
            }
            return fallback;
        }

        private static int Int(Dictionary<string, object> d, string key, int fallback)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToInt32(v); } catch { }
            }
            return fallback;
        }

        /// <summary>把外部选中的脚本复制进 scripts 目录，重名自动加 (2)(3)。</summary>
        public static int Import(string[] paths, out int skipped)
        {
            skipped = 0;
            int n = 0;
            if (paths == null) return 0;
            for (int i = 0; i < paths.Length; i++)
            {
                try
                {
                    string src = paths[i];
                    if (!File.Exists(src)) { skipped++; continue; }
                    if (!string.Equals(Path.GetExtension(src), ".mmap", StringComparison.OrdinalIgnoreCase)) { skipped++; continue; }

                    string name = Path.GetFileName(src);
                    string dst = Path.Combine(Dir, name);
                    if (File.Exists(dst) && string.Equals(Path.GetFullPath(src), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase))
                    {
                        n++;                      // 本来就是库里的文件
                        continue;
                    }
                    int k = 2;
                    string baseName = Path.GetFileNameWithoutExtension(name);
                    while (File.Exists(dst))
                    {
                        dst = Path.Combine(Dir, baseName + " (" + k + ").mmap");
                        k++;
                    }
                    File.Copy(src, dst, false);
                    n++;
                }
                catch { skipped++; }
            }
            return n;
        }

        public static void OpenFolder()
        {
            try
            {
                string d = Dir;
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "\"" + d + "\"",
                    UseShellExecute = true
                });
            }
            catch { }
        }
    }
}
