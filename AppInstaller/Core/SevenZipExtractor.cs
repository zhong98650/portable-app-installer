using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace AppInstaller.Core
{
    public class SevenZipExtractor
    {
        private readonly string _exe;

        public SevenZipExtractor()
        {
            _exe = Locate();
        }

        public bool Available => !string.IsNullOrEmpty(_exe);

        public string ExePath => _exe;

        public static string Locate()
        {
            string embedded = ExtractEmbeddedTool();
            string[] candidates =
            {
                embedded,
                Path.Combine(AppContext.BaseDirectory, "7za.exe"),
                Path.Combine(AppContext.BaseDirectory, "7z.exe"),
                @"C:\Program Files\7-Zip\7z.exe",
                @"C:\Program Files (x86)\7-Zip\7z.exe",
                @"C:\Program Files\7-Zip\7za.exe",
                @"C:\Program Files (x86)\7-Zip\7za.exe",
            };
            foreach (var c in candidates)
                if (File.Exists(c)) return c;

            foreach (var name in new[] { "7za", "7z" })
            {
                try
                {
                    var psi = new ProcessStartInfo("where", name)
                    {
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    };
                    using (var p = Process.Start(psi))
                    {
                        string o = p.StandardOutput.ReadToEnd();
                        p.WaitForExit();
                        var line = o.Split('\n')[0].Trim();
                        if (!string.IsNullOrEmpty(line) && File.Exists(line)) return line;
                    }
                }
                catch { }
            }
            return null;
        }

        private static string ExtractEmbeddedTool()
        {
            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                string[] resources = assembly.GetManifestResourceNames();
                bool hasStandalone = Array.IndexOf(resources, "AppInstaller.Tools.7za.exe") >= 0;
                bool hasFull = Array.IndexOf(resources, "AppInstaller.Tools.7z.exe") >= 0 &&
                               Array.IndexOf(resources, "AppInstaller.Tools.7z.dll") >= 0;
                if (!hasStandalone && !hasFull) return null;

                string directory = Path.Combine(Path.GetTempPath(), "AppInstaller_Tools");
                Directory.CreateDirectory(directory);
                if (hasStandalone)
                {
                    string target = Path.Combine(directory, "7za.exe");
                    ExtractResource(assembly, "AppInstaller.Tools.7za.exe", target);
                    return target;
                }

                string exe = Path.Combine(directory, "7z.exe");
                ExtractResource(assembly, "AppInstaller.Tools.7z.exe", exe);
                ExtractResource(assembly, "AppInstaller.Tools.7z.dll", Path.Combine(directory, "7z.dll"));
                if (Array.IndexOf(resources, "AppInstaller.Tools.7zip-License.txt") >= 0)
                    ExtractResource(assembly, "AppInstaller.Tools.7zip-License.txt",
                        Path.Combine(directory, "7zip-License.txt"));
                return exe;
            }
            catch { return null; }
        }

        private static void ExtractResource(Assembly assembly, string resourceName, string target)
        {
            using (Stream resource = assembly.GetManifestResourceStream(resourceName))
            {
                if (resource == null) throw new FileNotFoundException("缺少内嵌资源。", resourceName);
                if (File.Exists(target) && new FileInfo(target).Length == resource.Length) return;
                using (var file = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.Read))
                    resource.CopyTo(file);
            }
        }

        public void Extract(string archive, string destDir, Action<int> progress = null)
        {
            if (_exe == null)
                throw new Exception("未找到 7-Zip。请安装 7-Zip，或将 7za.exe 放到本程序目录。");

            Directory.CreateDirectory(destDir);
            var psi = new ProcessStartInfo(_exe, $"x \"{archive}\" -o\"{destDir}\" -y -bsp1 -bso1 -bse1")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using (var p = new Process())
            {
                var errors = new StringBuilder();
                p.StartInfo = psi;
                p.OutputDataReceived += (s, e) =>
                {
                    if (progress != null && e.Data != null)
                    {
                        var m = Regex.Match(e.Data, @"(\d+)%");
                        if (m.Success) progress(int.Parse(m.Groups[1].Value));
                    }
                };
                p.ErrorDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrWhiteSpace(e.Data)) errors.AppendLine(e.Data);
                };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                if (p.ExitCode != 0)
                {
                    string detail = errors.ToString().Trim();
                    if (detail.Length > 240) detail = detail.Substring(0, 240);
                    throw new Exception("7-Zip 解压失败，退出码 " + p.ExitCode +
                        (detail.Length == 0 ? "" : "：" + detail));
                }
            }
        }
    }
}
