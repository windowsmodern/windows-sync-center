using System;
using System.Runtime.InteropServices;
using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace Win32.SyncCenter
{
    internal static class ModernSyncConstants
    {
        public static readonly Guid CLSID_SyncMgrControl = new Guid("1a1f4206-0688-4e7f-be03-d82ec69df9a5");
        public static readonly Guid CLSID_SyncMgrClient = new Guid("1202db60-1dac-42c5-aed5-1abdd432248e");
        public static readonly Guid CLSID_SyncMgrFolder = new Guid("9c73f5e5-7ae7-4e32-a8e8-8d23b85255bf");
        public const uint CLSCTX_ALL = 0x17;
        public const int S_OK = 0;
        public const int S_FALSE = 1;
        public const int E_NOTIMPL = unchecked((int)0x80004001);
        public const int E_NOINTERFACE = unchecked((int)0x80004002);
        public const int E_FAIL = unchecked((int)0x80004005);
        public const int E_ACCESSDENIED = unchecked((int)0x80070005);
        public const int REGDB_E_CLASSNOTREG = unchecked((int)0x80040154);
    }

    [ComImport, ComVisible(true), Guid("04ec2e43-ac77-49f9-9b98-0307ef7a72a2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncMgrHandler
    {
        [PreserveSig] int GetName(out IntPtr ppszName);
        [PreserveSig] int GetHandlerInfo(out ISyncMgrHandlerInfo ppHandlerInfo);
        [PreserveSig] int GetObject(ref Guid rguidObjectID, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetCapabilities(out uint pmCapabilities);
        [PreserveSig] int GetPolicies(out uint pmPolicies);
        [PreserveSig] int Activate([MarshalAs(UnmanagedType.Bool)] bool fActivate);
        [PreserveSig] int Enable([MarshalAs(UnmanagedType.Bool)] bool fEnable);
        [PreserveSig] int Synchronize(IntPtr ppszItemIDs, uint cItems, IntPtr hwndOwner, IntPtr pSessionCreator, IntPtr punk);
    }

    [ComImport, ComVisible(true), Guid("4ff1d798-ecf7-4524-aa81-1e362a0aef3a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncMgrHandlerInfo
    {
        [PreserveSig] int GetType(out int pnType);
        [PreserveSig] int GetTypeLabel(out IntPtr ppszTypeLabel);
        [PreserveSig] int GetComment(out IntPtr ppszComment);
        [PreserveSig] int GetLastSyncTime(out FILETIME pftLastSync);
        [PreserveSig] int IsActive();
        [PreserveSig] int IsEnabled();
        [PreserveSig] int IsConnected();
    }

    [ComImport, ComVisible(true), Guid("90701133-be32-4129-a65c-99e616cafff4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncMgrSyncItemContainer
    {
        [PreserveSig] int GetSyncItem([MarshalAs(UnmanagedType.LPWStr)] string pszItemID, out ISyncMgrSyncItem ppItem);
        [PreserveSig] int GetSyncItemEnumerator(out IEnumSyncMgrSyncItems ppenum);
        [PreserveSig] int GetSyncItemCount(out uint pcItems);
    }

    [ComImport, ComVisible(true), Guid("54b3abf3-f085-4181-b546-e29c403c726b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumSyncMgrSyncItems
    {
        [PreserveSig] int Next(uint celt, out IntPtr rgelt, out uint pceltFetched);
        [PreserveSig] int Skip(uint celt);
        [PreserveSig] int Reset();
        [PreserveSig] int Clone(out IEnumSyncMgrSyncItems ppenum);
    }

    [ComImport, ComVisible(true), Guid("b20b24ce-2593-4f04-bd8b-7ad6c45051cd"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncMgrSyncItem
    {
        [PreserveSig] int GetItemID(out IntPtr ppszItemID);
        [PreserveSig] int GetName(out IntPtr ppszName);
        [PreserveSig] int GetItemInfo(out ISyncMgrSyncItemInfo ppItemInfo);
        [PreserveSig] int GetObject(ref Guid rguidObjectID, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetCapabilities(out uint pmCapabilities);
        [PreserveSig] int GetPolicies(out uint pmPolicies);
        [PreserveSig] int Enable([MarshalAs(UnmanagedType.Bool)] bool fEnable);
        [PreserveSig] int Delete();
    }

    [ComImport, ComVisible(true), Guid("e7fd9502-be0c-4464-90a1-2b5277031232"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncMgrSyncItemInfo
    {
        [PreserveSig] int GetTypeLabel(out IntPtr ppszTypeLabel);
        [PreserveSig] int GetComment(out IntPtr ppszComment);
        [PreserveSig] int GetLastSyncTime(out FILETIME pftLastSync);
        [PreserveSig] int IsEnabled();
        [PreserveSig] int IsConnected();
    }

    [ComImport, ComVisible(true), Guid("a7f337a3-d20b-45cb-9ed7-87d094ca5045"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncMgrHandlerCollection
    {
        [PreserveSig] int GetHandlerEnumerator(out IEnumString ppenum);
        [PreserveSig] int BindToHandler([MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, ref Guid riid, out IntPtr ppv);
    }

    [ComImport, ComVisible(true), Guid("00000101-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumString
    {
        [PreserveSig] int Next(uint celt, out IntPtr rgelt, out uint pceltFetched);
        [PreserveSig] int Skip(uint celt);
        [PreserveSig] int Reset();
        [PreserveSig] int Clone(out IEnumString ppenum);
    }

    [ComImport, ComVisible(true), Guid("9B63616C-36B2-46BC-959F-C1593952D19B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncMgrControl
    {
        [PreserveSig] int StartHandlerSync([MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, IntPtr hwndOwner, IntPtr punk, uint nSyncControlFlags, [MarshalAs(UnmanagedType.Interface)] ISyncMgrSyncResult pResult);
        [PreserveSig] int StartItemSync([MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] ppszItemIDs, uint cItems, IntPtr hwndOwner, IntPtr punk, uint nSyncControlFlags, [MarshalAs(UnmanagedType.Interface)] ISyncMgrSyncResult pResult);
        [PreserveSig] int StartSyncAll(IntPtr hwndOwner);
        [PreserveSig] int StopHandlerSync([MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID);
        [PreserveSig] int StopItemSync([MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] ppszItemIDs, uint cItems);
        [PreserveSig] int StopSyncAll();
        [PreserveSig] int UpdateHandlerCollection(ref Guid rclsidCollectionID, uint nControlFlags);
        [PreserveSig] int UpdateHandler([MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, uint nControlFlags);
        [PreserveSig] int UpdateItem([MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, [MarshalAs(UnmanagedType.LPWStr)] string pszItemID, uint nControlFlags);
        [PreserveSig] int UpdateEvents([MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, [MarshalAs(UnmanagedType.LPWStr)] string pszItemID, uint nControlFlags);
        [PreserveSig] int UpdateConflict([MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, [MarshalAs(UnmanagedType.LPWStr)] string pszItemID, IntPtr pConflict, uint nReason);
        [PreserveSig] int UpdateConflicts([MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, [MarshalAs(UnmanagedType.LPWStr)] string pszItemID, uint nControlFlags);
        [PreserveSig] int ActivateHandler([MarshalAs(UnmanagedType.Bool)] bool fActivate, [MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, IntPtr hwndOwner, uint nControlFlags);
        [PreserveSig] int EnableHandler([MarshalAs(UnmanagedType.Bool)] bool fEnable, [MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, IntPtr hwndOwner, uint nControlFlags);
        [PreserveSig] int EnableItem([MarshalAs(UnmanagedType.Bool)] bool fEnable, [MarshalAs(UnmanagedType.LPWStr)] string pszHandlerID, [MarshalAs(UnmanagedType.LPWStr)] string pszItemID, IntPtr hwndOwner, uint nControlFlags);
    }

    [ComImport, ComVisible(true), Guid("2b90f17e-5a3e-4b33-bb7f-1bc48056b94d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISyncMgrSyncResult
    {
        [PreserveSig] int Result(int nStatus, uint cError, uint cConflicts);
    }
}
