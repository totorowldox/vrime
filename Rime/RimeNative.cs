using System;
using System.Runtime.InteropServices;

namespace Vrime.Rime
{
    /// <summary>
    /// P/Invoke surface of librime's flat C API (rime_api.h, librime 1.x, x64).
    /// Struct layouts must match the header exactly; every Rime* struct starts
    /// with data_size, which callers set to sizeof(struct) - sizeof(int).
    /// </summary>
    internal static class RimeNative
    {
        // Resolved against the rime.dll preloaded by RimeLibrary.Load (Windows matches
        // already-loaded modules by base name before searching the disk).
        private const string Dll = "rime";

        public const int False = 0;
        public const int True = 1;

        [StructLayout(LayoutKind.Sequential)]
        public struct RimeTraits
        {
            public int data_size;
            public IntPtr shared_data_dir;
            public IntPtr user_data_dir;
            public IntPtr distribution_name;
            public IntPtr distribution_code_name;
            public IntPtr distribution_version;
            public IntPtr app_name;
            public IntPtr modules;
            public int min_log_level;
            public IntPtr log_dir;
            public IntPtr prebuilt_data_dir;
            public IntPtr staging_dir;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RimeComposition
        {
            public int length;
            public int cursor_pos;
            public int sel_start;
            public int sel_end;
            public IntPtr preedit;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RimeCandidate
        {
            public IntPtr text;
            public IntPtr comment;
            public IntPtr reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RimeMenu
        {
            public int page_size;
            public int page_no;
            public int is_last_page;
            public int highlighted_candidate_index;
            public int num_candidates;
            public IntPtr candidates;
            public IntPtr select_keys;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RimeCommit
        {
            public int data_size;
            public IntPtr text;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RimeContext
        {
            public int data_size;
            public RimeComposition composition;
            public RimeMenu menu;
            public IntPtr commit_text_preview;
            public IntPtr select_labels;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RimeStatus
        {
            public int data_size;
            public IntPtr schema_id;
            public IntPtr schema_name;
            public int is_disabled;
            public int is_composing;
            public int is_ascii_mode;
            public int is_full_shape;
            public int is_simplified;
            public int is_traditional;
            public int is_ascii_punct;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void NotificationHandler(IntPtr contextObject, UIntPtr sessionId, IntPtr messageType, IntPtr messageValue);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void RimeSetup(ref RimeTraits traits);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void RimeSetNotificationHandler(NotificationHandler handler, IntPtr contextObject);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void RimeInitialize(ref RimeTraits traits);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void RimeFinalize();

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeStartMaintenance(int fullCheck);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeIsMaintenancing();

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void RimeJoinMaintenanceThread();

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern UIntPtr RimeCreateSession();

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeDestroySession(UIntPtr sessionId);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeProcessKey(UIntPtr sessionId, int keycode, int mask);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void RimeClearComposition(UIntPtr sessionId);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeGetCommit(UIntPtr sessionId, ref RimeCommit commit);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeFreeCommit(ref RimeCommit commit);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeGetContext(UIntPtr sessionId, ref RimeContext context);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeFreeContext(ref RimeContext context);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeGetStatus(UIntPtr sessionId, ref RimeStatus status);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeFreeStatus(ref RimeStatus status);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RimeSelectCandidateOnCurrentPage(UIntPtr sessionId, UIntPtr index);

        // RimeConfig contains one opaque pointer. Strings are owned by the open config.
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int RimeConfigOpen(string id, out IntPtr config);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr RimeConfigGetCString(ref IntPtr config, string key);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int RimeConfigClose(ref IntPtr config);

        // Option names are ASCII identifiers, so the default ANSI marshaling is exact.
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void RimeSetOption(UIntPtr sessionId, [MarshalAs(UnmanagedType.LPStr)] string option, int value);

        public static int DataSize<T>() where T : struct => Marshal.SizeOf<T>() - sizeof(int);

        public static string FromUtf8(IntPtr p) => p == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(p);
    }
}
