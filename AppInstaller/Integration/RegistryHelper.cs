using Microsoft.Win32;
using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace AppInstaller.Integration
{
    public static class RegistryHelper
    {
        public static void SetAutoStart(string name, string exePath)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                key.SetValue(name, "\"" + exePath + "\"");
        }

        public static void AddToUserPath(string directory)
        {
            string normalized = NormalizeDirectory(directory);
            using (var key = Registry.CurrentUser.CreateSubKey(@"Environment"))
            {
                string current = Convert.ToString(key.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames));
                var parts = current.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.Trim()).ToList();
                if (!parts.Any(p => NormalizeDirectory(Environment.ExpandEnvironmentVariables(p))
                    .Equals(normalized, StringComparison.OrdinalIgnoreCase)))
                {
                    parts.Add(directory.Trim().TrimEnd('\\'));
                    key.SetValue("Path", string.Join(";", parts), RegistryValueKind.ExpandString);
                }
            }
            BroadcastEnvironmentChanged();
        }

        public static void RemoveFromUserPath(string directory)
        {
            string normalized = NormalizeDirectory(directory);
            using (var key = Registry.CurrentUser.CreateSubKey(@"Environment"))
            {
                string current = Convert.ToString(key.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames));
                string updated = string.Join(";", current.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.Trim())
                    .Where(p => !NormalizeDirectory(Environment.ExpandEnvironmentVariables(p))
                        .Equals(normalized, StringComparison.OrdinalIgnoreCase)));
                key.SetValue("Path", updated, RegistryValueKind.ExpandString);
            }
            BroadcastEnvironmentChanged();
        }

        public static void RemoveAutoStart(string name)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
            {
                if (key != null && key.GetValue(name) != null)
                    key.DeleteValue(name, false);
            }
        }

        public static void SetFileAssociation(string ext, string progId, string exePath)
        {
            if (!ext.StartsWith(".")) ext = "." + ext;
            using (var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes"))
            {
                using (var extKey = classes.CreateSubKey(ext))
                    extKey.SetValue("", progId);
                using (var cmdKey = classes.CreateSubKey(progId + @"\shell\open\command"))
                    cmdKey.SetValue("", "\"" + exePath + "\" \"%1\"");
            }
        }

        public static void RemoveFileAssociation(string ext)
        {
            if (!ext.StartsWith(".")) ext = "." + ext;
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + ext, false); } catch { }
        }

        public static void SetUninstallEntry(string name, string displayName, string version, string publisher,
            string installDir, string exePath, string uninstallString, int sizeKB)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + name))
            {
                key.SetValue("DisplayName", displayName);
                if (!string.IsNullOrEmpty(version)) key.SetValue("DisplayVersion", version);
                if (!string.IsNullOrEmpty(publisher)) key.SetValue("Publisher", publisher);
                key.SetValue("InstallLocation", installDir);
                key.SetValue("DisplayIcon", exePath);
                key.SetValue("UninstallString", uninstallString);
                key.SetValue("QuietUninstallString", uninstallString);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", sizeKB, RegistryValueKind.DWord);
            }
        }

        public static void RemoveUninstallEntry(string name)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + name, false); } catch { }
        }

        private static string NormalizeDirectory(string directory)
        {
            try { return System.IO.Path.GetFullPath(directory).TrimEnd('\\', '/'); }
            catch { return (directory ?? string.Empty).Trim().TrimEnd('\\', '/'); }
        }

        private static void BroadcastEnvironmentChanged()
        {
            SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Environment",
                0x0002, 3000, out _);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam,
            string lParam, uint flags, uint timeout, out IntPtr result);
    }
}
