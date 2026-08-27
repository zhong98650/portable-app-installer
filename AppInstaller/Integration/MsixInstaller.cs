using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

namespace AppInstaller.Integration
{
    public static class MsixInstaller
    {
        public static void Install(string packagePath, string externalLocation)
        {
            string common = " -ForceApplicationShutdown -ForceUpdateFromAnyVersion -ErrorAction Stop";
            PowerShellResult result = Run(
                "Add-AppxPackage -Path '" + Escape(packagePath) + "'" + common);
            if (result.ExitCode == 0) return;

            if (!string.IsNullOrWhiteSpace(externalLocation))
            {
                result = Run("Add-AppxPackage -Path '" + Escape(packagePath) +
                    "' -ExternalLocation '" + Escape(externalLocation) + "'" + common);
                if (result.ExitCode == 0) return;
            }

            throw new Exception("MSIX/AppX 安装失败：" + ShortError(result.Error));
        }

        public static void RegisterManifest(string manifestPath, string externalLocation)
        {
            PowerShellResult result;
            if (!string.IsNullOrWhiteSpace(externalLocation))
            {
                result = Run("Add-AppxPackage -Register '" + Escape(manifestPath) +
                    "' -ExternalLocation '" + Escape(externalLocation) + "' -ForceApplicationShutdown -ErrorAction Stop");
                if (result.ExitCode == 0) return;
            }

            result = Run("Add-AppxPackage -Register '" + Escape(manifestPath) +
                "' -ForceApplicationShutdown -ErrorAction Stop");
            if (result.ExitCode != 0)
                throw new Exception("AppxManifest 注册失败：" + ShortError(result.Error));
        }

        public static string GetPackageName(string packagePath)
        {
            try
            {
                using (var zip = ZipFile.OpenRead(packagePath))
                {
                    var entry = zip.Entries.FirstOrDefault(e =>
                        e.FullName.EndsWith("AppxManifest.xml", StringComparison.OrdinalIgnoreCase)) ??
                        zip.Entries.FirstOrDefault(e =>
                            e.FullName.EndsWith("AppxBundleManifest.xml", StringComparison.OrdinalIgnoreCase));
                    if (entry == null) return null;
                    using (var stream = entry.Open())
                    {
                        var doc = new XmlDocument();
                        doc.Load(stream);
                        var node = doc.SelectSingleNode("//*[local-name()='Identity']");
                        return node?.Attributes?["Name"]?.Value;
                    }
                }
            }
            catch { return null; }
        }

        private static PowerShellResult Run(string command)
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + encoded)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var process = Process.Start(psi))
            {
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                return new PowerShellResult(process.ExitCode, string.IsNullOrWhiteSpace(error) ? output : error);
            }
        }

        private static string ShortError(string error)
        {
            string value = string.IsNullOrWhiteSpace(error) ? "请检查包签名、依赖包和 Windows 开发者设置。" : error.Trim();
            return value.Length > 500 ? value.Substring(0, 500) : value;
        }

        private static string Escape(string value) => (value ?? string.Empty).Replace("'", "''");

        private sealed class PowerShellResult
        {
            public PowerShellResult(int exitCode, string error)
            {
                ExitCode = exitCode;
                Error = error;
            }
            public int ExitCode { get; }
            public string Error { get; }
        }
    }
}
