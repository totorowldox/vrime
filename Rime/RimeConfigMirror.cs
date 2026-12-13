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
            if (!Path.IsPathFullyQualified(sourceDir) || !Path.IsPathFullyQualified(targetDir))
                throw new ArgumentException(Ui.T("Mirror paths must be absolute.", "镜像路径必须是绝对路径。", "鏡像路徑必須是絕對路徑。"));
            if (!Directory.Exists(sourceDir))
                throw new DirectoryNotFoundException(Ui.T("Rime user dir not found: ", "找不到 Rime 用户目录：", "找不到 Rime 使用者資料夾：") + sourceDir);

            var srcRoot = CheckedRoot(sourceDir);
            var dstRoot = CheckedRoot(targetDir);
            if (IsWithin(srcRoot, dstRoot) || IsWithin(dstRoot, srcRoot))
                throw new ArgumentException(Ui.T("Mirror source and target must not be nested.", "镜像源目录和目标目录不能互相嵌套。", "鏡像來源和目標資料夾不能互相巢狀。"));

            Directory.CreateDirectory(dstRoot);
            return SyncDirectory(srcRoot, dstRoot);
        }

        private static bool IsWithin(string root, string path) =>
            path.Equals(root, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);

        private static bool IsReparse(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        // Never let a link in either root redirect cleanup into another directory.
        private static string CheckedRoot(string path)
        {
            var root = new DirectoryInfo(path);
            for (var dir = root; dir != null; dir = dir.Parent)
            {
                try
                {
                    if (IsReparse(dir.FullName))
                        throw new IOException(Ui.T("Linked mirror path: ", "镜像路径包含链接：", "鏡像路徑含連結：") + dir.FullName);
                }
                catch (DirectoryNotFoundException) { }
                catch (FileNotFoundException) { }
            }
            return Path.TrimEndingDirectorySeparator(root.FullName);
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
                if (IsReparse(dir)) continue;
                seen.Add(name);
                var target = Path.Combine(dst, name);
                if (File.Exists(target) || (Directory.Exists(target) && IsReparse(target)))
                {
                    // Never follow a link in the target; remove the link itself.
                    if (Directory.Exists(target)) Directory.Delete(target, false);
                    else File.Delete(target);
                    changes++;
                }
                Directory.CreateDirectory(target);
                changes += SyncDirectory(dir, target);
            }

            foreach (var file in Directory.GetFiles(src))
            {
                var name = Path.GetFileName(file);
                if (IsExcluded(name) || IsReparse(file)) continue;
                seen.Add(name);
                var target = Path.Combine(dst, name);
                if (Directory.Exists(target))
                {
                    changes += RemoveOwned(target);
                    if (Directory.Exists(target)) continue; // holds runtime state; leave it alone
                }
                if (MirrorFile(file, target)) changes++;
            }

            // Drop files the user removed from their config. Excluded names are librime's own state.
            foreach (var dir in Directory.GetDirectories(dst))
            {
                var name = Path.GetFileName(dir);
                if (IsExcluded(name) || seen.Contains(name)) continue;
                changes += RemoveOwned(dir);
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

        /// <summary>
        /// Removes a mirror-owned path. Links are unlinked, never followed, and excluded runtime
        /// content (build/, *.userdb, ...) nested inside is kept, together with its parent directories.
        /// </summary>
        private static int RemoveOwned(string path)
        {
            if (IsReparse(path))
            {
                Directory.Delete(path);
                return 1;
            }
            int changes = 0;
            foreach (var dir in Directory.GetDirectories(path))
                if (!IsExcluded(Path.GetFileName(dir))) changes += RemoveOwned(dir);
            foreach (var file in Directory.GetFiles(path))
            {
                if (IsExcluded(Path.GetFileName(file))) continue;
                File.Delete(file);
                changes++;
            }
            if (Directory.GetFileSystemEntries(path).Length != 0) return changes;
            Directory.Delete(path);
            return changes + 1;
        }

        private static bool MirrorFile(string src, string dst)
        {
            var srcInfo = new FileInfo(src);
            var dstInfo = new FileInfo(dst);
            bool dstIsLink = dstInfo.Exists && (dstInfo.Attributes & FileAttributes.ReparsePoint) != 0;
            if (dstInfo.Exists && !dstIsLink && dstInfo.Length == srcInfo.Length && dstInfo.LastWriteTimeUtc == srcInfo.LastWriteTimeUtc)
                return false;

            // Never clear read-only attributes: a hard link shares them with its source.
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
