using System;
using System.IO;
using System.Runtime.InteropServices;
// ReSharper disable InconsistentNaming

namespace Vrime.Rime
{
    /// <summary>
    /// Locates an installed Weasel (小狼毫). vrime reuses its rime.dll, which is built
    /// with the lua/octagram/predict plugins that popular schemas rely on, its shared
    /// data, and the user's Rime config directory.
    /// </summary>
    public sealed class WeaselInstall
    {
        public string Root { get; private set; }
        public string RimeDll => Path.Combine(Root, "rime.dll");
        public string SharedDataDir => Path.Combine(Root, "data");
        public string UserDataDir { get; private set; }

        public static WeaselInstall Find()
        {
            var root = ReadRegistryString(HKEY_LOCAL_MACHINE, @"SOFTWARE\WOW6432Node\Rime\Weasel", "WeaselRoot")
                       ?? ReadRegistryString(HKEY_LOCAL_MACHINE, @"SOFTWARE\Rime\Weasel", "WeaselRoot");
            if (string.IsNullOrEmpty(root) || !File.Exists(Path.Combine(root, "rime.dll")))
                throw new InvalidOperationException("Weasel not found: install 小狼毫 or check HKLM\\SOFTWARE\\WOW6432Node\\Rime\\Weasel\\WeaselRoot.");

            var userDir = ReadRegistryString(HKEY_CURRENT_USER, @"Software\Rime\Weasel", "RimeUserDir");
            if (string.IsNullOrEmpty(userDir))
                userDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rime");

            return new WeaselInstall { Root = root, UserDataDir = userDir };
        }

        /// <summary>Loads rime.dll from the Weasel directory so later DllImport("rime") binds to it.</summary>
        public void LoadRimeDll()
        {
            if (LoadLibraryExW(RimeDll, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH) == IntPtr.Zero)
                throw new InvalidOperationException($"LoadLibrary failed for {RimeDll}: Win32 error {Marshal.GetLastWin32Error()}");
        }

        private static readonly IntPtr HKEY_CURRENT_USER = new IntPtr(unchecked((int)0x80000001));
        private static readonly IntPtr HKEY_LOCAL_MACHINE = new IntPtr(unchecked((int)0x80000002));
        private const uint RRF_RT_REG_SZ = 0x00000002;
        private const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x00000008;

        private static string ReadRegistryString(IntPtr hive, string subKey, string valueName)
        {
            var buffer = new char[1024];
            var bytes = (uint)(buffer.Length * sizeof(char));
            if (RegGetValueW(hive, subKey, valueName, RRF_RT_REG_SZ, IntPtr.Zero, buffer, ref bytes) != 0)
                return null;
            var chars = (int)(bytes / sizeof(char));
            // Returned size includes the terminating null.
            while (chars > 0 && buffer[chars - 1] == '\0') chars--;
            return new string(buffer, 0, chars);
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegGetValueW(IntPtr hkey, string subKey, string value, uint flags, IntPtr type, char[] data, ref uint dataBytes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryExW(string fileName, IntPtr file, uint flags);
    }
}
