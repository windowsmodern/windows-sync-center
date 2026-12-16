using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Win32.SyncCenter
{
    public static class SyncMgrApi
    {
        public const int S_OK = 0;
        public const int S_FALSE = 1;
        public const int E_FAIL = unchecked((int)0x80004005);
        public const int E_NOINTERFACE = unchecked((int)0x80004002);
        public const int E_ACCESSDENIED = unchecked((int)0x80070005);
        public const int E_OUTOFMEMORY = unchecked((int)0x8007000E);
        public const int E_INVALIDARG = unchecked((int)0x80070057);
        public const int REGDB_E_CLASSNOTREG = unchecked((int)0x80040154);
        public const int S_SYNCMGR_MISSINGITEMS = 0x00040201;
        public const int S_SYNCMGR_CANCELITEM = 0x00040203;
        public const int S_SYNCMGR_CANCELALL = 0x00040204;
        public const uint CLSCTX_ALL = 0x17;

        public static string HrText(int hr)
        {
            switch (hr)
            {
                case S_OK: return "S_OK";
                case S_FALSE: return "S_FALSE";
                case E_FAIL: return "E_FAIL";
                case E_NOINTERFACE: return "E_NOINTERFACE";
                case E_ACCESSDENIED: return "E_ACCESSDENIED";
                case E_OUTOFMEMORY: return "E_OUTOFMEMORY";
                case E_INVALIDARG: return "E_INVALIDARG";
                case REGDB_E_CLASSNOTREG: return "REGDB_E_CLASSNOTREG";
                case S_SYNCMGR_MISSINGITEMS: return "S_SYNCMGR_MISSINGITEMS";
                case S_SYNCMGR_CANCELITEM: return "S_SYNCMGR_CANCELITEM";
                case S_SYNCMGR_CANCELALL: return "S_SYNCMGR_CANCELALL";
            }
            return string.Format("0x{0:X8}", unchecked((uint)hr));
        }

        public static string InitFlagsText(uint flags)
        {
            uint eventPart = flags & 0xFF;
            string eventText;
            switch (eventPart)
            {
                case 1: eventText = "CONNECT"; break;
                case 2: eventText = "PENDINGDISCONNECT"; break;
                case 3: eventText = "MANUAL"; break;
                case 4: eventText = "IDLE"; break;
                case 5: eventText = "INVOKE"; break;
                case 6: eventText = "SCHEDULED"; break;
                default: eventText = "EVENT=0x" + eventPart.ToString("X"); break;
            }
            string extra = "";
            if ((flags & 0x100) != 0) extra += "|SETTINGS";
            if ((flags & 0x200) != 0) extra += "|MAYBOTHERUSER";
            return "0x" + flags.ToString("X") + " (" + eventText + extra + ")";
        }

        public static string ItemFlagsText(uint flags)
        {
            if (flags == 0) return "0";
            var parts = new System.Collections.Generic.List<string>();
            if ((flags & 0x1) != 0) parts.Add("HASPROPERTIES");
            if ((flags & 0x2) != 0) parts.Add("TEMPORARY");
            if ((flags & 0x4) != 0) parts.Add("ROAMINGUSER");
            if ((flags & 0x8) != 0) parts.Add("LASTUPDATETIME");
            if ((flags & 0x10) != 0) parts.Add("MAYDELETEITEM");
            if ((flags & 0x20) != 0) parts.Add("HIDDEN");
            uint rest = flags & ~0x3Fu;
            if (rest != 0) parts.Add("0x" + rest.ToString("X"));
            return "0x" + flags.ToString("X") + " (" + string.Join("|", parts.ToArray()) + ")";
        }

        public static string HandlerFlagsText(uint flags)
        {
            if (flags == 0) return "0";
            var parts = new System.Collections.Generic.List<string>();
            if ((flags & 0x1) != 0) parts.Add("HASPROPERTIES");
            if ((flags & 0x2) != 0) parts.Add("MAYESTABLISHCONNECTION");
            if ((flags & 0x4) != 0) parts.Add("ALWAYSLISTHANDLER");
            if ((flags & 0x8) != 0) parts.Add("HIDDEN");
            uint rest = flags & ~0xFu;
            if (rest != 0) parts.Add("0x" + rest.ToString("X"));
            return "0x" + flags.ToString("X") + " (" + string.Join("|", parts.ToArray()) + ")";
        }

        public static string StatusTypeText(uint status)
        {
            switch (status)
            {
                case 0: return "STOPPED";
                case 1: return "SKIPPED";
                case 2: return "PENDING";
                case 3: return "UPDATING";
                case 4: return "SUCCEEDED";
                case 5: return "FAILED";
                case 6: return "PAUSED";
                case 7: return "RESUMING";
                case 8: return "UPDATING_INDETERMINATE";
                case 0x100: return "DELETED";
            }
            return "0x" + status.ToString("X");
        }
    }

    internal enum SYNCMGRFLAG : uint
    {
        CONNECT = 0x1,
        PENDINGDISCONNECT = 0x2,
        MANUAL = 0x3,
        IDLE = 0x4,
        INVOKE = 0x5,
        SCHEDULED = 0x6,
        EVENTMASK = 0xff,
        SETTINGS = 0x100,
        MAYBOTHERUSER = 0x200
    }

    [Flags]
    internal enum SYNCMGRITEMFLAGS : uint
    {
        HASPROPERTIES = 0x1,
        TEMPORARY = 0x2,
        ROAMINGUSER = 0x4,
        LASTUPDATETIME = 0x8,
        MAYDELETEITEM = 0x10,
        HIDDEN = 0x20
    }

    internal enum SYNCMGRITEMSTATE : uint
    {
        UNCHECKED = 0,
        CHECKED = 1
    }

    internal enum SYNCMGRLOGLEVEL : uint
    {
        INFORMATION = 1,
        WARNING = 2,
        ERROR = 3
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct SYNCMGRITEM
    {
        public uint cbSize;
        public uint dwFlags;
        public Guid ItemID;
        public uint dwItemState;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string wszItemName;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftLastUpdate;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct SYNCMGRHANDLERINFO
    {
        public uint cbSize;
        public IntPtr hIcon;
        public uint SyncMgrHandlerFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string wszHandlerName;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SYNCMGRPROGRESSITEM
    {
        public uint cbSize;
        public uint mask;
        public IntPtr lpcStatusText;
        public uint dwStatusType;
        public int iProgValue;
        public int iMaxValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SYNCMGRLOGERRORINFO
    {
        public uint cbSize;
        public uint mask;
        public uint dwSyncMgrErrorFlags;
        public Guid ErrorID;
        public Guid ItemID;
    }

    [ComImport, Guid("6295DF40-35EE-11d1-8707-00C04FD93327"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISyncMgrSynchronize
    {
        [PreserveSig] int Initialize(uint dwReserved, uint dwSyncMgrFlags, uint cbCookie, IntPtr lpCookie);
        [PreserveSig] int GetHandlerInfo(out IntPtr ppSyncMgrHandlerInfo);
        [PreserveSig] int EnumSyncMgrItems([MarshalAs(UnmanagedType.Interface)] out ISyncMgrEnumItems ppSyncMgrEnumItems);
        [PreserveSig] int GetItemObject(ref Guid ItemID, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int ShowProperties(IntPtr hWndParent, ref Guid ItemID);
        [PreserveSig] int SetProgressCallback([MarshalAs(UnmanagedType.Interface)] ISyncMgrSynchronizeCallback lpCallBack);
        [PreserveSig] int PrepareForSync(uint cbNumItems, IntPtr pItemIDs, IntPtr hWndParent, uint dwReserved);
        [PreserveSig] int Synchronize(IntPtr hWndParent);
        [PreserveSig] int SetItemStatus(ref Guid pItemID, uint dwSyncMgrStatus);
        [PreserveSig] int ShowError(IntPtr hWndParent, ref Guid ErrorID);
    }

    [ComImport, Guid("6295DF2A-35EE-11d1-8707-00C04FD93327"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISyncMgrEnumItems
    {
        [PreserveSig] int Next(uint celt, IntPtr rgelt, out uint pceltFetched);
        [PreserveSig] int Skip(uint celt);
        [PreserveSig] int Reset();
        [PreserveSig] int Clone([MarshalAs(UnmanagedType.Interface)] out ISyncMgrEnumItems ppenum);
    }

    [ComImport, ComVisible(true), Guid("6295DF41-35EE-11d1-8707-00C04FD93327"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncMgrSynchronizeCallback
    {
        [PreserveSig] int ShowPropertiesCompleted(int hr);
        [PreserveSig] int PrepareForSyncCompleted(int hr);
        [PreserveSig] int SynchronizeCompleted(int hr);
        [PreserveSig] int ShowErrorCompleted(int hr, uint cItems, IntPtr pItemIDs);
        [PreserveSig] int EnableModeless([MarshalAs(UnmanagedType.Bool)] bool fEnable);
        [PreserveSig] int Progress(ref Guid ItemID, IntPtr pSyncProgressItem);
        [PreserveSig] int LogError(uint dwErrorLevel, IntPtr pszErrorText, IntPtr pSyncLogError);
        [PreserveSig] int DeleteLogError(ref Guid ErrorID, uint dwReserved);
        [PreserveSig] int EstablishConnection(IntPtr pwszConnection, uint dwReserved);
    }
}
