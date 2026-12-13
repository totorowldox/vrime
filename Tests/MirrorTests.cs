using System;
using System.IO;
using Vrime.Rime;

namespace Vrime.Tests
{
    internal static class MirrorTests
    {
        internal static void Run()
        {
            var root = Path.Combine(AppContext.BaseDirectory, "test-output", "mirror-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Run(root, SameAndNestedRootsRejected);
                Run(root, CopiesAndExcludes);
                Run(root, StaleCleanupKeepsRuntimeState);
                Run(root, ReplacesTypeConflicts);
                Run(root, LargeFileMirrored);
                Run(root, TargetLinkNotFollowed);
                Run(root, SourceLinkIntoTargetSkipped);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static void Run(string root, Action<string, string> test)
        {
            var dir = Path.Combine(root, Guid.NewGuid().ToString("N"));
            var src = Path.Combine(dir, "src");
            var dst = Path.Combine(dir, "dst");
            Directory.CreateDirectory(src);
            Directory.CreateDirectory(dst);
            test(src, dst);
        }

        private static void Put(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        private static void SameAndNestedRootsRejected(string src, string dst)
        {
            Put(Path.Combine(src, "a.yaml"), "a");
            Check.Throws<ArgumentException>(() => RimeConfigMirror.Sync(src, src));
            Check.Throws<ArgumentException>(() => RimeConfigMirror.Sync(src, src + Path.DirectorySeparatorChar));
            var inner = Path.Combine(src, "mirror");
            Check.Throws<ArgumentException>(() => RimeConfigMirror.Sync(src, inner));
            Check.True(!Directory.Exists(inner));
            Directory.CreateDirectory(inner);
            Check.Throws<ArgumentException>(() => RimeConfigMirror.Sync(inner, src));
            Check.True(File.Exists(Path.Combine(src, "a.yaml")));
        }

        private static void CopiesAndExcludes(string src, string dst)
        {
            Put(Path.Combine(src, "a.yaml"), "a");
            Put(Path.Combine(src, "sub", "b.yaml"), "b");
            Put(Path.Combine(src, "build", "x.bin"), "x");
            Put(Path.Combine(src, "user.yaml"), "u");
            Put(Path.Combine(src, "luna.userdb", "LOG"), "l");
            Put(Path.Combine(src, "pack.zip"), "z");

            Check.Equal(2, RimeConfigMirror.Sync(src, dst));
            Check.Equal("a", File.ReadAllText(Path.Combine(dst, "a.yaml")));
            Check.Equal("b", File.ReadAllText(Path.Combine(dst, "sub", "b.yaml")));
            Check.True(!Directory.Exists(Path.Combine(dst, "build")));
            Check.True(!File.Exists(Path.Combine(dst, "user.yaml")));
            Check.True(!Directory.Exists(Path.Combine(dst, "luna.userdb")));
            Check.True(!File.Exists(Path.Combine(dst, "pack.zip")));
            Check.Equal(0, RimeConfigMirror.Sync(src, dst));
        }

        private static void StaleCleanupKeepsRuntimeState(string src, string dst)
        {
            Put(Path.Combine(src, "keep.yaml"), "k");
            RimeConfigMirror.Sync(src, dst);

            Put(Path.Combine(dst, "old.yaml"), "o");
            Put(Path.Combine(dst, "olddir", "c.yaml"), "c");
            Put(Path.Combine(dst, "olddir", "inner.userdb", "LOG"), "l");
            Put(Path.Combine(dst, "build", "keep.bin"), "b");
            Put(Path.Combine(dst, "installation.yaml"), "i");
            Put(Path.Combine(dst, "user.yaml"), "u");
            Put(Path.Combine(dst, "my.userdb", "LOG"), "l");

            RimeConfigMirror.Sync(src, dst);
            Check.True(!File.Exists(Path.Combine(dst, "old.yaml")));
            Check.True(!File.Exists(Path.Combine(dst, "olddir", "c.yaml")));
            Check.True(File.Exists(Path.Combine(dst, "olddir", "inner.userdb", "LOG")));
            Check.True(File.Exists(Path.Combine(dst, "build", "keep.bin")));
            Check.True(File.Exists(Path.Combine(dst, "installation.yaml")));
            Check.True(File.Exists(Path.Combine(dst, "user.yaml")));
            Check.True(File.Exists(Path.Combine(dst, "my.userdb", "LOG")));
            Check.True(File.Exists(Path.Combine(dst, "keep.yaml")));

            // Fully stale directory with no protected content is removed entirely.
            Put(Path.Combine(dst, "gone", "deep", "f.yaml"), "f");
            RimeConfigMirror.Sync(src, dst);
            Check.True(!Directory.Exists(Path.Combine(dst, "gone")));
            Check.Equal(0, RimeConfigMirror.Sync(src, dst));
        }

        private static void ReplacesTypeConflicts(string src, string dst)
        {
            Put(Path.Combine(src, "a.yaml"), "new!");
            Put(Path.Combine(dst, "a.yaml"), "old");
            Put(Path.Combine(src, "d", "f.yaml"), "f");
            Put(Path.Combine(dst, "d"), "file where dir expected");
            Put(Path.Combine(src, "e"), "file");
            Put(Path.Combine(dst, "e", "x.yaml"), "x");

            RimeConfigMirror.Sync(src, dst);
            Check.Equal("new!", File.ReadAllText(Path.Combine(dst, "a.yaml")));
            Check.Equal("f", File.ReadAllText(Path.Combine(dst, "d", "f.yaml")));
            Check.Equal("file", File.ReadAllText(Path.Combine(dst, "e")));
        }

        private static void LargeFileMirrored(string src, string dst)
        {
            // Above the hard-link threshold: hard link or copy, contents must match either way.
            var big = Path.Combine(src, "big.dict.yaml");
            using (var fs = new FileStream(big, FileMode.Create))
                fs.SetLength(17L * 1024 * 1024);
            Check.Equal(1, RimeConfigMirror.Sync(src, dst));
            Check.Equal(17L * 1024 * 1024, new FileInfo(Path.Combine(dst, "big.dict.yaml")).Length);
            Check.Equal(0, RimeConfigMirror.Sync(src, dst));
        }

        private static bool TryLink(string link, string target)
        {
            try { Directory.CreateSymbolicLink(link, target); return true; }
            catch (UnauthorizedAccessException) { Console.WriteLine("SKIP: symbolic link privilege unavailable"); return false; }
            catch (IOException e) when ((e.HResult & 0xffff) == 1314)
            {
                Console.WriteLine("SKIP: symbolic link privilege unavailable");
                return false;
            }
        }

        private static void TargetLinkNotFollowed(string src, string dst)
        {
            var outside = Path.Combine(Path.GetDirectoryName(src)!, "outside");
            Put(Path.Combine(outside, "precious.txt"), "p");
            if (!TryLink(Path.Combine(dst, "lnk"), outside)) return; // symlinks need privilege
            Check.Throws<IOException>(() => RimeConfigMirror.Sync(src, Path.Combine(dst, "lnk")));
            // Stale link: only the link is removed.
            RimeConfigMirror.Sync(src, dst);
            Check.True(!Directory.Exists(Path.Combine(dst, "lnk")));
            Check.True(File.Exists(Path.Combine(outside, "precious.txt")));

            // Link where the source has a real directory: replaced, linked content untouched.
            Put(Path.Combine(src, "lnk", "n.yaml"), "n");
            TryLink(Path.Combine(dst, "lnk"), outside);
            RimeConfigMirror.Sync(src, dst);
            Check.True(File.Exists(Path.Combine(outside, "precious.txt")));
            Check.True(!File.Exists(Path.Combine(outside, "n.yaml")));
            Check.Equal("n", File.ReadAllText(Path.Combine(dst, "lnk", "n.yaml")));
        }

        private static void SourceLinkIntoTargetSkipped(string src, string dst)
        {
            Put(Path.Combine(src, "a.yaml"), "a");
            Put(Path.Combine(dst, "runtime.txt"), "r");
            if (!TryLink(Path.Combine(src, "loop"), dst)) return;
            RimeConfigMirror.Sync(src, dst);
            Check.True(!Directory.Exists(Path.Combine(dst, "loop")));
            Check.True(File.Exists(Path.Combine(dst, "a.yaml")));
        }
    }
}
