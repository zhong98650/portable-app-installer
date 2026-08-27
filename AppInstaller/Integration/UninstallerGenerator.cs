using System;
using System.IO;
using System.Text;

namespace AppInstaller.Integration
{
    public static class UninstallerGenerator
    {
        public static string Generate(string appName, string installDir, string[] msixPackageNames,
            bool removeFromPath, string pathEntry, string[] fileAssociations)
        {
            string parent = Directory.GetParent(installDir)?.FullName ?? installDir;
            string scriptPath = Path.Combine(parent, appName + "-uninstall.ps1");

            var sb = new StringBuilder();
            sb.AppendLine("# " + appName + " 卸载脚本（由 AppInstaller 生成）");
            sb.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
            sb.AppendLine("$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)");
            sb.AppendLine("if (-not $isAdmin) {");
            sb.AppendLine("  $a = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"' + $PSCommandPath + '\"'");
            sb.AppendLine("  Start-Process powershell.exe -Verb RunAs -ArgumentList $a");
            sb.AppendLine("  exit");
            sb.AppendLine("}");
            sb.AppendLine("Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith('" + Ps(installDir) + "\\', [StringComparison]::OrdinalIgnoreCase) } | Stop-Process -Force");
            sb.AppendLine("Remove-ItemProperty -Path 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Run' -Name '" + Ps(appName) + "'");
            sb.AppendLine("Get-ChildItem (Join-Path $env:APPDATA 'Microsoft\\Windows\\Start Menu\\Programs') -Filter '" + Ps(appName) + "*.lnk' | Remove-Item -Force");
            sb.AppendLine("Get-ChildItem ([Environment]::GetFolderPath('Desktop')) -Filter '" + Ps(appName) + "*.lnk' | Remove-Item -Force");

            if (removeFromPath)
            {
                sb.AppendLine("$targetPath = '" + Ps((pathEntry ?? installDir).TrimEnd('\\')) + "'");
                sb.AppendLine("$userPath = [Environment]::GetEnvironmentVariable('Path', 'User')");
                sb.AppendLine("$newPath = (($userPath -split ';') | Where-Object { $_.Trim().TrimEnd('\\') -and $_.Trim().TrimEnd('\\') -ine $targetPath }) -join ';'");
                sb.AppendLine("[Environment]::SetEnvironmentVariable('Path', $newPath, 'User')");
            }

            foreach (string association in fileAssociations ?? Array.Empty<string>())
            {
                string[] parts = association.Split('|');
                if (parts.Length != 2) continue;
                string ext = parts[0].Trim();
                string progId = parts[1].Trim();
                sb.AppendLine("Remove-Item -Path 'HKCU:\\Software\\Classes\\" + Ps(ext) + "' -Recurse -Force");
                sb.AppendLine("Remove-Item -Path 'HKCU:\\Software\\Classes\\" + Ps(progId) + "' -Recurse -Force");
            }

            foreach (string pkg in msixPackageNames ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(pkg)) continue;
                sb.AppendLine("Get-AppxPackage -Name '" + Ps(pkg) + "' | ForEach-Object { Remove-AppxPackage -Package $_.PackageFullName }");
            }

            sb.AppendLine("Remove-Item -Path 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + Ps(appName) + "' -Recurse -Force");
            sb.AppendLine("Start-Sleep -Milliseconds 700");
            sb.AppendLine("Remove-Item -LiteralPath '" + Ps(installDir) + "' -Recurse -Force");
            sb.AppendLine("Remove-Item -LiteralPath $PSCommandPath -Force");

            File.WriteAllText(scriptPath, sb.ToString(), new UTF8Encoding(true));
            return "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"";
        }

        private static string Ps(string value) => (value ?? string.Empty).Replace("'", "''");
    }
}
