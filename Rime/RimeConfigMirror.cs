using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Vrime.Rime
{
    /// <summary>
    /// Mirrors the user's Rime config into vrime's own user data dir.
    /// vrime cannot share Weasel's user dir: user dictionaries (*.userdb) are LevelDB
    /// databases locked by whichever process opens them first.
    /// </summary>
    public static class RimeConfigMirror
    {
        // Runtime state owned by each Rime frontend, never mirrored.
        private static readonly HashSet<string> ExcludedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "build", "sync", "installation.yaml", "user.yaml",
        };

        // Large read-only inputs (dict sources, grammar models) are hard-linked instead of
        // copied. librime only reads them; compiled output goes to build/.
        private const long HardLinkThreshold = 16L * 1024 * 1024;

        /// <returns>Number of files added, updated or removed.</returns>
        public static int Sync(string sourceDir, string targetDir)
        {
            if (!Path.IsPathRooted(sourceDir) || !Path.IsPathRooted(targetDir))
                throw new ArgumentException(Ui.T("Mirror paths must be absolute.", "镜像路径必须是绝对路径。", "鏡像路徑必須是絕對路徑。"));
            if (string.Equals(Path.GetFullPath(sourceDir).TrimEnd('\\', '/'), Path.GetFullPath(targetDir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException(Ui.T("Mirror source and target are the same directory.", "镜像源目录和目标目录相同。", "鏡像來源和目標資料夾相同。"));
            if (!Directory.Exists(sourceDir))
                throw new DirectoryNotFoundException(Ui.T("Rime user dir not found: ", "找不到 Rime 用户目录：", "找不到 Rime 使用者資料夾：") + sourceDir);

            Directory.CreateDirectory(targetDir);
            return SyncDirectory(sourceDir, targetDir);
        }

        private static bool IsExcluded(string name) =>
            ExcludedNames.Contains(name)
            || name.EndsWith(".userdb", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

        private static int SyncDirectory(string src, string dst)
        {
            int changes = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var dir in Directory.GetDirectories(src))
            {
                var name = Path.GetFileName(dir);
                if (IsExcluded(name)) continue;
                seen.Add(name);
                var target = Path.Combine(dst, name);
                Directory.CreateDirectory(target);
                changes += SyncDirectory(dir, target);
            }

            foreach (var file in Directory.GetFiles(src))
            {
                var name = Path.GetFileName(file);
                if (IsExcluded(name)) continue;
                seen.Add(name);
                if (MirrorFile(file, Path.Combine(dst, name))) changes++;
            }

            // Drop files the user removed from their config. Excluded names are librime's own state.
            foreach (var dir in Directory.GetDirectories(dst))
            {
                var name = Path.GetFileName(dir);
                if (IsExcluded(name) || seen.Contains(name)) continue;
                Directory.Delete(dir, true);
                changes++;
            }
            foreach (var file in Directory.GetFiles(dst))
            {
                var name = Path.GetFileName(file);
                if (IsExcluded(name) || seen.Contains(name)) continue;
                File.Delete(file);
                changes++;
            }

            return changes;
        }

        private static bool MirrorFile(string src, string dst)
        {
            var srcInfo = new FileInfo(src);
            var dstInfo = new FileInfo(dst);
            if (dstInfo.Exists && dstInfo.Length == srcInfo.Length && dstInfo.LastWriteTimeUtc == srcInfo.LastWriteTimeUtc)
                return false;

            if (dstInfo.Exists) File.Delete(dst);
            if (srcInfo.Length < HardLinkThreshold || !CreateHardLinkW(dst, src, IntPtr.Zero))
                File.Copy(src, dst); // also the fallback when src and dst are on different volumes
            return true;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateHardLinkW(string newFile, string existingFile, IntPtr securityAttributes);
    }
}
