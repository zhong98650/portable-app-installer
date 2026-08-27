using System;
using System.IO;
using System.Text;

namespace AppInstaller.Core
{
    public static class FormatDetector
    {
        private static readonly byte[] SevenZipSignature = { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C };
        private static readonly byte[] Rar4Signature = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00 };
        private static readonly byte[] Rar5Signature = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00 };

        public static InstallerFormat Detect(string path)
        {
            if (!File.Exists(path)) return InstallerFormat.Unknown;

            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".msix" || extension == ".appx" ||
                extension == ".msixbundle" || extension == ".appxbundle")
                return InstallerFormat.Msix;
            if (extension == ".msi")
                return InstallerFormat.Msi;

            byte[] head = new byte[16];
            using (var fs = File.OpenRead(path))
                fs.Read(head, 0, head.Length);

            // MSI: OLE compound document header
            if (head[0] == 0xD0 && head[1] == 0xCF && head[2] == 0x11 && head[3] == 0xE0)
                return InstallerFormat.Msi;

            // zip-based (MSIX / AppX is a zip containing AppxManifest.xml)
            if (head[0] == 0x50 && head[1] == 0x4B)
            {
                if (ContainsAscii(path, "AppxManifest.xml"))
                    return InstallerFormat.Msix;
                return InstallerFormat.Zip;
            }

            // raw 7z
            if (Matches(head, SevenZipSignature))
                return InstallerFormat.SevenZip;

            if (Matches(head, Rar4Signature) || Matches(head, Rar5Signature))
                return InstallerFormat.Rar;

            // PE executable (MZ) — could be NSIS / Inno / Squirrel / 7z SFX
            if (head[0] == 0x4D && head[1] == 0x5A)
            {
                if (ContainsAscii(path, "NullsoftInst") || ContainsAscii(path, "Nullsoft.NSIS"))
                    return InstallerFormat.Nsis;
                if (ContainsAscii(path, "Inno Setup Setup Data"))
                    return InstallerFormat.InnoSetup;
                if (ContainsAscii(path, ".nupkg") &&
                    (ContainsAscii(path, "Squirrel") ||
                     Path.GetFileName(path).Contains("setup", StringComparison.OrdinalIgnoreCase)))
                    return InstallerFormat.Squirrel;
                if (ContainsBytes(path, SevenZipSignature))
                    return InstallerFormat.SevenZip;
                return InstallerFormat.Executable;
            }

            return InstallerFormat.Unknown;
        }

        private static bool Matches(byte[] data, byte[] sig)
        {
            if (data.Length < sig.Length) return false;
            for (int i = 0; i < sig.Length; i++)
                if (data[i] != sig[i]) return false;
            return true;
        }

        // 安装器标记通常位于 PE 头部；32 MB 足以覆盖绝大多数 SFX 引导区。
        private static bool ContainsAscii(string path, string needle)
        {
            var buf = ReadHead(path, 32 * 1024 * 1024);
            if (buf == null) return false;
            string s = Encoding.ASCII.GetString(buf);
            return s.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // 查找自解压 7z 的载荷签名。
        private static bool ContainsBytes(string path, byte[] needle)
        {
            var buf = ReadHead(path, 32 * 1024 * 1024);
            if (buf == null) return false;
            return IndexOf(buf, needle) >= 0;
        }

        private static byte[] ReadHead(string path, int max)
        {
            try
            {
                int len = (int)Math.Min(max, new FileInfo(path).Length);
                var buf = new byte[len];
                using (var fs = File.OpenRead(path))
                    fs.Read(buf, 0, len);
                return buf;
            }
            catch { return null; }
        }

        private static int IndexOf(byte[] hay, byte[] needle)
        {
            for (int i = 0; i <= hay.Length - needle.Length; i++)
            {
                bool ok = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (hay[i + j] != needle[j]) { ok = false; break; }
                }
                if (ok) return i;
            }
            return -1;
        }
    }
}
