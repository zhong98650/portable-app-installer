using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using AppInstaller.Integration;

namespace AppInstaller.Core
{
    public class InstallOptions
    {
        public string PackagePath { get; set; }
        public string InstallDir { get; set; }
        public bool AutoStart { get; set; }
        public bool AddToPath { get; set; }
        public bool InstallMsixComponents { get; set; } = true;
        public bool CreateShortcut { get; set; } = true;
        public bool CreateDesktopShortcut { get; set; } = true;
        public bool CreateUninstallEntry { get; set; } = true;
        public string[] FileAssociations { get; set; } = Array.Empty<string>();
    }

    public class InstallerOrchestrator
    {
        private readonly Action<string> _log;
        private readonly Action<int> _progress;

        public InstallerOrchestrator(Action<string> log, Action<int> progress)
        {
            _log = log ?? (_ => { });
            _progress = progress ?? (_ => { });
        }

        public void Install(InstallOptions options)
        {
            Validate(options);
            options.PackagePath = Path.GetFullPath(options.PackagePath);
            options.InstallDir = Path.GetFullPath(options.InstallDir);

            _log("正在识别安装包格式...");
            InstallerFormat format = FormatDetector.Detect(options.PackagePath);
            _log("识别结果：" + GetFormatName(format));

            if (format == InstallerFormat.Msix)
            {
                _log("正在交给 Windows 部署服务安装 MSIX/AppX...");
                MsixInstaller.Install(options.PackagePath, null);
                _progress(100);
                _log("MSIX/AppX 安装完成。");
                return;
            }

            if (format == InstallerFormat.Unknown)
                throw new InvalidOperationException("无法识别该文件。当前支持 EXE、MSI、MSIX/AppX、ZIP、7Z 和 RAR。");

            string tempDir = Path.Combine(Path.GetTempPath(), "AppInstaller_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var sevenZip = new SevenZipExtractor();
                bool extracted;

                if (format == InstallerFormat.Msi)
                {
                    _log("正在以 MSI 管理安装模式提取文件...");
                    extracted = TryExtractMsi(options.PackagePath, tempDir, out string msiError);
                    if (!extracted)
                    {
                        _log("MSI 无法管理解包，将使用 Windows Installer 安装。" +
                            (string.IsNullOrWhiteSpace(msiError) ? "" : " 原因：" + msiError));
                        RunNativeMsi(options);
                        _progress(100);
                        return;
                    }
                }
                else
                {
                    try
                    {
                        _log("正在解包安装文件...");
                        ExtractArchive(options.PackagePath, tempDir, format, sevenZip, p => _progress(Math.Min(55, p / 2)));
                        extracted = true;
                    }
                    catch (Exception ex) when (IsExecutablePackage(format, options.PackagePath))
                    {
                        _log("该 EXE 不支持直接解包：" + ex.Message);
                        HandleExecutableFallback(options, format);
                        _progress(100);
                        return;
                    }
                }

                if (!extracted) throw new InvalidOperationException("安装包未能解包。");
                _progress(56);

                string hint = Path.GetFileNameWithoutExtension(options.PackagePath);
                AppAnalysis analysis = AppAnalyzer.Analyze(tempDir, hint);
                bool needsDeepExtraction = analysis.MainExePath == null || format == InstallerFormat.Squirrel;
                bool expanded = ExpandNestedPayloads(tempDir, sevenZip, needsDeepExtraction);
                if (expanded)
                    analysis = AppAnalyzer.Analyze(tempDir, hint);

                if (analysis.MainExePath == null)
                {
                    if (format == InstallerFormat.Msi)
                    {
                        _log("MSI 管理映像中没有可独立运行的主程序，将执行标准 MSI 安装。");
                        RunNativeMsi(options);
                        _progress(100);
                        return;
                    }
                    if (IsExecutablePackage(format, options.PackagePath))
                    {
                        _log("解包内容中没有可用主程序，将回退到原安装程序。");
                        RunNativeExecutable(options, format);
                        _progress(100);
                        return;
                    }
                    throw new InvalidOperationException("解包成功，但未识别到可运行的主程序 EXE。");
                }

                _log("主程序匹配：" + analysis.AppName + "（" + analysis.RelativeMainExePath + "）");
                InstallExtractedApplication(options, analysis);
                _progress(100);
                _log("全部安装步骤已完成。");
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private void InstallExtractedApplication(InstallOptions options, AppAnalysis analysis)
        {
            _log("正在复制应用文件到：" + options.InstallDir);
            Directory.CreateDirectory(options.InstallDir);
            CopyDirectory(analysis.AppRootDir, options.InstallDir);
            string mainExe = Path.Combine(options.InstallDir, analysis.RelativeMainExePath);
            if (!File.Exists(mainExe))
                throw new FileNotFoundException("复制后未找到主程序。", mainExe);
            _progress(72);

            var packageNames = new List<string>();
            if (options.InstallMsixComponents)
            {
                foreach (string sourcePackage in SortPackages(analysis.PackageFiles))
                {
                    string targetPackage = CopyComponentToTarget(sourcePackage, analysis.AppRootDir,
                        options.InstallDir, "Packages");
                    _log("安装随包组件：" + Path.GetFileName(targetPackage));
                    MsixInstaller.Install(targetPackage, options.InstallDir);
                    string packageName = MsixInstaller.GetPackageName(targetPackage);
                    if (!string.IsNullOrWhiteSpace(packageName)) packageNames.Add(packageName);
                }

                foreach (string sourceManifest in analysis.ManifestFiles)
                {
                    string targetManifest = CopyManifestToTarget(sourceManifest, analysis.AppRootDir, options.InstallDir);
                    _log("注册 AppxManifest：" + Path.GetRelativePath(options.InstallDir, targetManifest));
                    MsixInstaller.RegisterManifest(targetManifest, options.InstallDir);
                }
            }
            _progress(84);

            ApplyIntegration(options, analysis.AppName, mainExe, packageNames.ToArray());
        }

        private void HandleExecutableFallback(InstallOptions options, InstallerFormat format)
        {
            if (!LooksLikeInstaller(options.PackagePath) &&
                format != InstallerFormat.Nsis && format != InstallerFormat.InnoSetup)
            {
                _log("按独立便携程序处理，直接复制 EXE。");
                Directory.CreateDirectory(options.InstallDir);
                string target = Path.Combine(options.InstallDir, Path.GetFileName(options.PackagePath));
                File.Copy(options.PackagePath, target, true);
                string appName = GetSafeAppName(target);
                ApplyIntegration(options, appName, target, Array.Empty<string>());
                return;
            }

            _log("启动原安装程序作为兼容回退。");
            RunNativeExecutable(options, format);
        }

        private void ApplyIntegration(InstallOptions options, string appName, string mainExe, string[] packageNames)
        {
            string workDir = Path.GetDirectoryName(mainExe);

            if (options.CreateShortcut)
            {
                _log("创建开始菜单快捷方式...");
                string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                ShortcutHelper.Create(Path.Combine(programs, appName + ".lnk"), mainExe, workDir, appName);
            }

            if (options.CreateDesktopShortcut)
            {
                _log("创建桌面快捷方式...");
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                ShortcutHelper.Create(Path.Combine(desktop, appName + ".lnk"), mainExe, workDir, appName);
            }

            if (options.AutoStart)
            {
                _log("写入当前用户开机自启动...");
                RegistryHelper.SetAutoStart(appName, mainExe);
            }

            if (options.AddToPath)
            {
                _log("添加主程序目录到当前用户 PATH...");
                RegistryHelper.AddToUserPath(workDir);
            }

            foreach (string association in options.FileAssociations ?? Array.Empty<string>())
            {
                string[] parts = association.Split('|');
                if (parts.Length != 2 || !IsValidExtension(parts[0])) continue;
                RegistryHelper.SetFileAssociation(parts[0].Trim(), parts[1].Trim(), mainExe);
                _log("文件关联：" + parts[0].Trim());
            }

            if (options.CreateUninstallEntry)
            {
                _log("创建“已安装的应用”卸载入口...");
                var version = FileVersionInfo.GetVersionInfo(mainExe);
                string uninstall = UninstallerGenerator.Generate(appName, options.InstallDir, packageNames,
                    options.AddToPath, workDir, options.FileAssociations);
                int sizeKb = (int)Math.Min(int.MaxValue, GetDirectorySize(options.InstallDir) / 1024);
                RegistryHelper.SetUninstallEntry(appName, appName, version.ProductVersion, version.CompanyName,
                    options.InstallDir, mainExe, uninstall, sizeKb);
            }
        }

        private bool ExpandNestedPayloads(string root, SevenZipExtractor sevenZip, bool includeZip)
        {
            var processed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool expandedAny = false;

            for (int level = 0; level < 3; level++)
            {
                string[] archives;
                try
                {
                    archives = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                        .Where(f => IsNestedPayload(f, includeZip))
                        .Where(f => !processed.Contains(f))
                        .Take(24)
                        .ToArray();
                }
                catch { break; }
                if (archives.Length == 0) break;

                bool expandedLevel = false;
                foreach (string archive in archives)
                {
                    processed.Add(archive);
                    string destination = Path.Combine(Path.GetDirectoryName(archive),
                        "_unpacked_" + SafePathPart(Path.GetFileNameWithoutExtension(archive)));
                    if (Directory.Exists(destination)) continue;
                    try
                    {
                        _log("展开嵌套载荷：" + Path.GetFileName(archive));
                        string ext = Path.GetExtension(archive).ToLowerInvariant();
                        if (ext == ".zip" || ext == ".nupkg")
                            ZipFile.ExtractToDirectory(archive, destination, true);
                        else
                        {
                            if (!sevenZip.Available) continue;
                            sevenZip.Extract(archive, destination);
                        }
                        expandedLevel = true;
                        expandedAny = true;
                    }
                    catch (Exception ex)
                    {
                        _log("忽略无法展开的嵌套载荷 " + Path.GetFileName(archive) + "：" + ex.Message);
                    }
                }
                if (!expandedLevel) break;
            }
            return expandedAny;
        }

        private static bool IsNestedPayload(string path, bool includeZip)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".7z" || ext == ".nupkg") return true;
            if (!includeZip || ext != ".zip") return false;
            string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            return name.Contains("app") || name.Contains("package") || name.Contains("portable") ||
                   name.Contains("full") || name.Contains("payload");
        }

        private static void ExtractArchive(string source, string destination, InstallerFormat format,
            SevenZipExtractor sevenZip, Action<int> progress)
        {
            if (format == InstallerFormat.Zip)
            {
                ZipFile.ExtractToDirectory(source, destination, true);
                progress?.Invoke(100);
                return;
            }

            if (!sevenZip.Available)
                throw new InvalidOperationException("未找到 7-Zip。请安装 7-Zip，或将 7za.exe/7z.exe 放到本程序同目录。");
            sevenZip.Extract(source, destination, progress);
        }

        private static bool TryExtractMsi(string packagePath, string destination, out string error)
        {
            var start = new ProcessStartInfo("msiexec.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            start.ArgumentList.Add("/a");
            start.ArgumentList.Add(packagePath);
            start.ArgumentList.Add("/qn");
            start.ArgumentList.Add("/norestart");
            start.ArgumentList.Add("TARGETDIR=" + destination);
            using (var process = Process.Start(start))
            {
                string output = process.StandardOutput.ReadToEnd();
                string stderr = process.StandardError.ReadToEnd();
                process.WaitForExit();
                error = string.IsNullOrWhiteSpace(stderr) ? output.Trim() : stderr.Trim();
                return process.ExitCode == 0;
            }
        }

        private static void RunNativeMsi(InstallOptions options)
        {
            var start = new ProcessStartInfo("msiexec.exe") { UseShellExecute = true };
            start.ArgumentList.Add("/i");
            start.ArgumentList.Add(options.PackagePath);
            start.ArgumentList.Add("/passive");
            start.ArgumentList.Add("/norestart");
            start.ArgumentList.Add("TARGETDIR=" + options.InstallDir);
            start.ArgumentList.Add("INSTALLDIR=" + options.InstallDir);
            RunAndCheck(start, "Windows Installer");
        }

        private static void RunNativeExecutable(InstallOptions options, InstallerFormat format)
        {
            var start = new ProcessStartInfo(options.PackagePath) { UseShellExecute = true };
            switch (format)
            {
                case InstallerFormat.Nsis:
                    start.ArgumentList.Add("/S");
                    start.ArgumentList.Add("/D=" + options.InstallDir);
                    break;
                case InstallerFormat.InnoSetup:
                    start.ArgumentList.Add("/VERYSILENT");
                    start.ArgumentList.Add("/SUPPRESSMSGBOXES");
                    start.ArgumentList.Add("/NORESTART");
                    start.ArgumentList.Add("/SP-");
                    start.ArgumentList.Add("/DIR=" + options.InstallDir);
                    break;
                case InstallerFormat.Squirrel:
                    start.ArgumentList.Add("--silent");
                    break;
                default:
                    // 未知安装器保留交互界面，避免猜错静默参数。
                    break;
            }
            RunAndCheck(start, "原 EXE 安装程序");
        }

        private static void RunAndCheck(ProcessStartInfo start, string description)
        {
            using (var process = Process.Start(start))
            {
                process.WaitForExit();
                if (process.ExitCode != 0 && process.ExitCode != 3010)
                    throw new InvalidOperationException(description + "返回错误码 " + process.ExitCode + "。");
            }
        }

        private static string CopyComponentToTarget(string source, string appRoot, string installDir, string folder)
        {
            if (IsInside(appRoot, source))
            {
                string existing = Path.Combine(installDir, Path.GetRelativePath(appRoot, source));
                if (File.Exists(existing)) return existing;
            }

            string targetDir = Path.Combine(installDir, folder);
            Directory.CreateDirectory(targetDir);
            string target = GetUniquePath(targetDir, Path.GetFileName(source));
            File.Copy(source, target, true);
            return target;
        }

        private static string CopyManifestToTarget(string source, string appRoot, string installDir)
        {
            if (IsInside(appRoot, source))
            {
                string existing = Path.Combine(installDir, Path.GetRelativePath(appRoot, source));
                if (File.Exists(existing)) return existing;
            }

            string sourceDir = Path.GetDirectoryName(source);
            string targetDir = Path.Combine(installDir, "AppxComponents", SafePathPart(Path.GetFileName(sourceDir)));
            CopyDirectory(sourceDir, targetDir);
            return Path.Combine(targetDir, Path.GetFileName(source));
        }

        private static IEnumerable<string> SortPackages(IEnumerable<string> packages)
        {
            return (packages ?? Enumerable.Empty<string>())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => IsDependencyPackage(p) ? 0 : 1)
                .ThenBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
        }

        private static bool IsDependencyPackage(string path)
        {
            string name = Path.GetFileName(path);
            return name.Contains("VCLibs", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("NET.Native", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("framework", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("runtime", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetSafeAppName(string exePath)
        {
            string name = null;
            try { name = FileVersionInfo.GetVersionInfo(exePath).ProductName; } catch { }
            if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(exePath);
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim();
        }

        private static bool IsExecutablePackage(InstallerFormat format, string path)
        {
            return format == InstallerFormat.Executable || format == InstallerFormat.Nsis ||
                   format == InstallerFormat.InnoSetup || format == InstallerFormat.Squirrel ||
                   (format == InstallerFormat.SevenZip &&
                    Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase));
        }

        private static bool LooksLikeInstaller(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            return name.Contains("setup", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("install", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("update", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsValidExtension(string extension)
        {
            string value = (extension ?? string.Empty).Trim();
            if (!value.StartsWith(".") || value.Length < 2 || value.Length > 20) return false;
            return value.Skip(1).All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-');
        }

        private static void Validate(InstallOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrWhiteSpace(options.PackagePath) || !File.Exists(options.PackagePath))
                throw new FileNotFoundException("请选择有效的安装包文件。", options.PackagePath);
            if (string.IsNullOrWhiteSpace(options.InstallDir))
                throw new ArgumentException("安装目录不能为空。");

            string destination = Path.GetFullPath(options.InstallDir).TrimEnd(Path.DirectorySeparatorChar);
            string root = Path.GetPathRoot(destination)?.TrimEnd(Path.DirectorySeparatorChar);
            string[] protectedFolders =
            {
                root,
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.SystemDirectory,
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };
            if (protectedFolders.Where(p => !string.IsNullOrWhiteSpace(p))
                .Any(p => destination.Equals(p.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("安装目录必须是一个独立的应用子目录，不能选择磁盘根目录或系统目录本身。");
        }

        private static string GetFormatName(InstallerFormat format)
        {
            switch (format)
            {
                case InstallerFormat.Nsis: return "NSIS 安装器";
                case InstallerFormat.InnoSetup: return "Inno Setup 安装器";
                case InstallerFormat.Squirrel: return "Squirrel/Electron 安装器";
                case InstallerFormat.Msi: return "Windows Installer (MSI)";
                case InstallerFormat.Msix: return "MSIX/AppX";
                case InstallerFormat.SevenZip: return "7z 或 7z 自解压文件";
                case InstallerFormat.Zip: return "ZIP 压缩包";
                case InstallerFormat.Rar: return "RAR 压缩包";
                case InstallerFormat.Executable: return "普通 Windows EXE";
                default: return "未知";
            }
        }

        private static void CopyDirectory(string source, string destination)
        {
            var sourceInfo = new DirectoryInfo(source);
            if (!sourceInfo.Exists) return;
            Directory.CreateDirectory(destination);
            foreach (DirectoryInfo directory in sourceInfo.GetDirectories())
                CopyDirectory(directory.FullName, Path.Combine(destination, directory.Name));
            foreach (FileInfo file in sourceInfo.GetFiles())
                file.CopyTo(Path.Combine(destination, file.Name), true);
        }

        private static long GetDirectorySize(string directory)
        {
            try
            {
                return Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
                    .Sum(path => { try { return new FileInfo(path).Length; } catch { return 0L; } });
            }
            catch { return 0; }
        }

        private static bool IsInside(string root, string path)
        {
            string normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string normalizedPath = Path.GetFullPath(path);
            return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
        }

        private static string GetUniquePath(string directory, string fileName)
        {
            string target = Path.Combine(directory, fileName);
            if (!File.Exists(target)) return target;
            string stem = Path.GetFileNameWithoutExtension(fileName);
            string ext = Path.GetExtension(fileName);
            for (int i = 2; i < 100; i++)
            {
                target = Path.Combine(directory, stem + "_" + i + ext);
                if (!File.Exists(target)) return target;
            }
            return Path.Combine(directory, Guid.NewGuid().ToString("N") + ext);
        }

        private static string SafePathPart(string value)
        {
            string result = string.IsNullOrWhiteSpace(value) ? "component" : value;
            foreach (char c in Path.GetInvalidFileNameChars()) result = result.Replace(c, '_');
            return result;
        }
    }
}
