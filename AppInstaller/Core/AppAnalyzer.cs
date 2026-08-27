using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace AppInstaller.Core
{
    public class AppAnalysis
    {
        public string MainExePath { get; set; }
        public string AppName { get; set; }
        public string AppRootDir { get; set; }
        public string RelativeMainExePath { get; set; }
        public List<string> PackageFiles { get; } = new List<string>();
        public List<string> ManifestFiles { get; } = new List<string>();
    }

    public static class AppAnalyzer
    {
        private static readonly string[] ExcludedNamePrefixes =
        {
            "unins", "uninstall", "setup", "install", "update", "updater",
            "redist", "vc_redist", "elevate", "crashpad", "notification_helper",
            "squirrel", "stub", "bootstrapper"
        };

        private static readonly string[] ExcludedPathParts =
        {
            "$PLUGINSDIR", "__MACOSX", ".rsrc", "redist", "prerequisite",
            "installer", "uninstaller"
        };

        private static readonly string[] PackagePatterns =
        {
            "*.msix", "*.appx", "*.msixbundle", "*.appxbundle"
        };

        public static AppAnalysis Analyze(string dir, string packageNameHint = null)
        {
            var result = new AppAnalysis();
            if (!Directory.Exists(dir)) return result;

            foreach (string pattern in PackagePatterns)
            {
                try
                {
                    result.PackageFiles.AddRange(
                        Directory.GetFiles(dir, pattern, SearchOption.AllDirectories));
                }
                catch { }
            }

            try
            {
                result.ManifestFiles.AddRange(
                    Directory.GetFiles(dir, "AppxManifest.xml", SearchOption.AllDirectories));
            }
            catch { }

            string normalizedHint = NormalizeName(packageNameHint);
            Candidate best = FindCandidates(dir, normalizedHint)
                .OrderByDescending(c => c.Score)
                .ThenBy(c => c.Depth)
                .FirstOrDefault();

            if (best == null || best.Score < -20) return result;

            result.MainExePath = best.Path;
            result.AppRootDir = ChooseAppRoot(dir, best.Path);
            result.RelativeMainExePath = Path.GetRelativePath(result.AppRootDir, best.Path);
            result.AppName = GetAppName(best.Path, normalizedHint);
            return result;
        }

        private static IEnumerable<Candidate> FindCandidates(string root, string hint)
        {
            string[] files;
            try { files = Directory.GetFiles(root, "*.exe", SearchOption.AllDirectories); }
            catch { yield break; }

            foreach (string path in files)
            {
                var info = new FileInfo(path);
                string baseName = Path.GetFileNameWithoutExtension(path);
                string relative = Path.GetRelativePath(root, path);
                int depth = relative.Count(c => c == Path.DirectorySeparatorChar);
                int score = Math.Min(36, (int)(Math.Log10(Math.Max(1, info.Length)) * 5));

                if (depth == 0) score += 18;
                score -= depth * 3;
                if (ExcludedNamePrefixes.Any(p => baseName.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                    score -= 110;
                if (ExcludedPathParts.Any(p => HasPathPart(relative, p)))
                    score -= 90;
                if (relative.IndexOf("app-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    HasPathPart(relative, "current"))
                    score += 12;
                if (NameMatches(baseName, hint)) score += 55;

                try
                {
                    var version = FileVersionInfo.GetVersionInfo(path);
                    if (!string.IsNullOrWhiteSpace(version.ProductName)) score += 12;
                    if (NameMatches(version.ProductName, hint)) score += 45;
                    if (!string.IsNullOrWhiteSpace(version.OriginalFilename) &&
                        version.OriginalFilename.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase))
                        score += 4;
                }
                catch { }

                yield return new Candidate(path, score, depth);
            }
        }

        private static string ChooseAppRoot(string extractedRoot, string mainExe)
        {
            string current = Path.GetDirectoryName(mainExe);
            string name = Path.GetFileName(current);

            // bin/x64 等目录往往只是可执行文件目录，父目录才是完整应用根目录。
            if (name.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("x64", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("x86", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("win32", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("win64", StringComparison.OrdinalIgnoreCase))
            {
                string parent = Directory.GetParent(current)?.FullName;
                if (!string.IsNullOrEmpty(parent) && IsInside(extractedRoot, parent))
                    current = parent;
            }

            return current;
        }

        private static string GetAppName(string exePath, string fallback)
        {
            string name = null;
            try
            {
                var version = FileVersionInfo.GetVersionInfo(exePath);
                name = version.ProductName;
            }
            catch { }

            if (string.IsNullOrWhiteSpace(name))
                name = Path.GetFileNameWithoutExtension(exePath);
            if (string.IsNullOrWhiteSpace(name))
                name = fallback;

            foreach (char invalid in Path.GetInvalidFileNameChars())
                name = name.Replace(invalid, '_');
            name = name.Trim().Trim('.');
            return name.Length > 80 ? name.Substring(0, 80).Trim() : name;
        }

        public static string NormalizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            string name = Path.GetFileNameWithoutExtension(value);
            string[] suffixes = { "setup", "installer", "install", "portable", "x64", "x86", "win64", "win32" };
            foreach (string suffix in suffixes)
                name = name.Replace("-" + suffix, "", StringComparison.OrdinalIgnoreCase)
                           .Replace("_" + suffix, "", StringComparison.OrdinalIgnoreCase)
                           .Replace(" " + suffix, "", StringComparison.OrdinalIgnoreCase);
            return new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }

        private static bool NameMatches(string value, string hint)
        {
            if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(hint)) return false;
            string normalized = new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            return normalized.Contains(hint, StringComparison.OrdinalIgnoreCase) ||
                   hint.Contains(normalized, StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasPathPart(string path, string part)
        {
            return path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(p => p.Equals(part, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsInside(string root, string path)
        {
            string normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string normalizedPath = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class Candidate
        {
            public Candidate(string path, int score, int depth)
            {
                Path = path;
                Score = score;
                Depth = depth;
            }

            public string Path { get; }
            public int Score { get; }
            public int Depth { get; }
        }
    }
}
