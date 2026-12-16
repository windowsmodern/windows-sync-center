using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Win32.SyncCenter
{
    public enum SyncCenterBackend
    {
        LegacyXp,
        ModernVistaPlus
    }

    public static class SyncCenter
    {
        private static readonly SyncCenterBackend _backend = DetectBackend();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OSVERSIONINFOEX
        {
            public int dwOSVersionInfoSize;
            public int dwMajorVersion;
            public int dwMinorVersion;
            public int dwBuildNumber;
            public int dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szCSDVersion;
            public ushort wServicePackMajor;
            public ushort wServicePackMinor;
            public ushort wSuiteMask;
            public byte wProductType;
            public byte wReserved;
        }

        [DllImport("ntdll.dll", CharSet = CharSet.Unicode)]
        private static extern int RtlGetVersion(ref OSVERSIONINFOEX info);

        public static SyncCenterBackend Backend { get { return _backend; } }
        public static bool IsModern { get { return _backend == SyncCenterBackend.ModernVistaPlus; } }
        public static bool IsLegacy { get { return _backend == SyncCenterBackend.LegacyXp; } }
        public static string BackendName
        {
            get
            {
                return IsModern
                    ? "Windows Vista+ Sync Center (ISyncMgrHandler / ISyncMgrControl)"
                    : "Windows XP Synchronization Manager (ISyncMgrSynchronize)";
            }
        }

        private static SyncCenterBackend DetectBackend()
        {
            try
            {
                OSVERSIONINFOEX info = new OSVERSIONINFOEX();
                info.dwOSVersionInfoSize = Marshal.SizeOf(typeof(OSVERSIONINFOEX));
                if (RtlGetVersion(ref info) == 0)
                {
                    return info.dwMajorVersion >= 6 ? SyncCenterBackend.ModernVistaPlus : SyncCenterBackend.LegacyXp;
                }
            }
            catch { }
            try
            {
                return Environment.OSVersion.Version.Major >= 6 ? SyncCenterBackend.ModernVistaPlus : SyncCenterBackend.LegacyXp;
            }
            catch { return SyncCenterBackend.LegacyXp; }
        }

        public static string GetOsVersionText()
        {
            try
            {
                OSVERSIONINFOEX info = new OSVERSIONINFOEX();
                info.dwOSVersionInfoSize = Marshal.SizeOf(typeof(OSVERSIONINFOEX));
                if (RtlGetVersion(ref info) == 0)
                {
                    string s = info.dwMajorVersion + "." + info.dwMinorVersion + "." + info.dwBuildNumber;
                    if (!string.IsNullOrEmpty(info.szCSDVersion)) s += " " + info.szCSDVersion.Trim();
                    return s;
                }
            }
            catch { }
            return Environment.OSVersion.VersionString;
        }

        public static List<HandlerSnapshot> EnumerateAll(Action<string> log)
        {
            if (IsModern) return ModernSyncCenter.EnumerateAll(log);
            return SyncDiscovery.EnumerateAll(log);
        }

        public static bool OpenSystemUI(Action<string> log)
        {
            try
            {
                if (IsModern)
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "shell:::{9c73f5e5-7ae7-4e32-a8e8-8d23b85255bf}"));
                    if (log != null) log("已启动系统 Sync Center: explorer.exe shell:::{9c73f5e5-7ae7-4e32-a8e8-8d23b85255bf}");
                    return true;
                }
                string path = Path.Combine(Environment.SystemDirectory, "mobsync.exe");
                Process.Start(path);
                if (log != null) log("已启动系统 Sync Manager: " + path);
                return true;
            }
            catch (Exception ex)
            {
                if (log != null) log("启动系统同步界面失败: " + ex.Message);
                return false;
            }
        }
    }
}
