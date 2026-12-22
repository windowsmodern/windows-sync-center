using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace Win32.SyncCenter
{
    internal static class ModernSyncCenter
    {
        private const string HklmHandlersPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\SyncMgr\Handlers";
        private const string HkcuHandlersPath = @"Software\Microsoft\Windows\CurrentVersion\SyncMgr\Handlers";
        private const string HklmCollectionsPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\SyncMgr\HandlerCollections";
        private const string HkcuCollectionsPath = @"Software\Microsoft\Windows\CurrentVersion\SyncMgr\HandlerCollections";
        private static readonly Guid IID_ISyncMgrHandler = new Guid("04ec2e43-ac77-49f9-9b98-0307ef7a72a2");
        private static readonly Guid IID_ISyncMgrHandlerCollection = new Guid("a7f337a3-d20b-45cb-9ed7-87d094ca5045");

        [DllImport("ole32.dll", PreserveSig = true)]
        private static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, out IntPtr ppv);

        internal static string HrText(int hr)
        {
            switch (hr)
            {
                case ModernSyncConstants.S_OK: return "S_OK";
                case ModernSyncConstants.S_FALSE: return "S_FALSE";
                case ModernSyncConstants.E_NOTIMPL: return "E_NOTIMPL";
                case ModernSyncConstants.E_NOINTERFACE: return "E_NOINTERFACE";
                case ModernSyncConstants.E_FAIL: return "E_FAIL";
                case ModernSyncConstants.E_ACCESSDENIED: return "E_ACCESSDENIED";
                case ModernSyncConstants.REGDB_E_CLASSNOTREG: return "REGDB_E_CLASSNOTREG";
                default: return SyncMgrApi.HrText(hr);
            }
        }

        private static string TakeStr(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            try { return Marshal.PtrToStringUni(p) ?? ""; }
            catch { return ""; }
            finally { try { Marshal.FreeCoTaskMem(p); } catch { } }
        }

        private static bool? BoolHr(int hr)
        {
            if (hr == ModernSyncConstants.S_OK) return true;
            if (hr == ModernSyncConstants.S_FALSE) return false;
            return null;
        }

        internal static ISyncMgrControl CreateControl(out int hr)
        {
            Guid clsid = ModernSyncConstants.CLSID_SyncMgrControl;
            Guid iid = typeof(ISyncMgrControl).GUID;
            IntPtr p = IntPtr.Zero;
            hr = CoCreateInstance(ref clsid, IntPtr.Zero, ModernSyncConstants.CLSCTX_ALL, ref iid, out p);
            if (hr < 0 || p == IntPtr.Zero)
            {
                if (p != IntPtr.Zero) { try { Marshal.Release(p); } catch { } }
                return null;
            }
            try { return (ISyncMgrControl)Marshal.GetObjectForIUnknown(p); }
            catch { return null; }
            finally { try { Marshal.Release(p); } catch { } }
        }

        private static ISyncMgrHandler CreateHandler(Guid clsid, out int hr)
        {
            Guid iid = IID_ISyncMgrHandler;
            IntPtr p = IntPtr.Zero;
            hr = CoCreateInstance(ref clsid, IntPtr.Zero, ModernSyncConstants.CLSCTX_ALL, ref iid, out p);
            if (hr < 0 || p == IntPtr.Zero)
            {
                if (p != IntPtr.Zero) { try { Marshal.Release(p); } catch { } }
                return null;
            }
            try { return (ISyncMgrHandler)Marshal.GetObjectForIUnknown(p); }
            catch { return null; }
            finally { try { Marshal.Release(p); } catch { } }
        }

        public static List<HandlerSnapshot> EnumerateAll(Action<string> log)
        {
            var result = new List<HandlerSnapshot>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReadDirectHandlers(Registry.LocalMachine, HklmHandlersPath, "HKLM", result, seen, log);
            ReadDirectHandlers(Registry.CurrentUser, HkcuHandlersPath, "HKCU", result, seen, log);
            ReadHandlerCollections(Registry.LocalMachine, HklmCollectionsPath, "HKLM", result, seen, log);
            ReadHandlerCollections(Registry.CurrentUser, HkcuCollectionsPath, "HKCU", result, seen, log);
            return result;
        }

        private static void ReadDirectHandlers(RegistryKey root, string path, string hiveName, List<HandlerSnapshot> result, HashSet<string> seen, Action<string> log)
        {
            try
            {
                using (RegistryKey baseKey = root.OpenSubKey(path))
                {
                    if (baseKey == null)
                    {
                        SafeLog(log, "注册表项不存在: " + hiveName + "\\" + path);
                        return;
                    }
                    foreach (string subName in baseKey.GetSubKeyNames())
                    {
                        try
                        {
                            string defaultName = null;
                            string defaultIcon = null;
                            using (RegistryKey key = baseKey.OpenSubKey(subName))
                            {
                                if (key != null)
                                {
                                    defaultName = key.GetValue(null) as string;
                                    defaultIcon = ReadDefaultIcon(key);
                                }
                            }
                            Guid clsid;
                            if (!Guid.TryParse(subName, out clsid))
                            {
                                SafeLog(log, "跳过无法解析为 CLSID 的现代 Handlers 项: " + hiveName + "\\" + path + "\\" + subName);
                                continue;
                            }
                            string handlerId = subName;
                            if (!seen.Add(handlerId)) continue;
                            int hrCreate;
                            ISyncMgrHandler handler = CreateHandler(clsid, out hrCreate);
                            if (handler == null)
                            {
                                var fail = NewFailedHandler(handlerId, defaultName, defaultIcon, hiveName + "\\Handlers\\" + subName, "CoCreateInstance(ISyncMgrHandler) -> " + HrText(hrCreate));
                                result.Add(fail);
                                SafeLog(log, "现代处理器创建失败 " + subName + ": " + HrText(hrCreate));
                                continue;
                            }
                            try
                            {
                                HandlerSnapshot snap = BuildHandlerSnapshot(handlerId, handler, clsid, defaultName, defaultIcon, hiveName + "\\Handlers\\" + subName, hrCreate, log);
                                result.Add(snap);
                            }
                            finally { SafeRelease(handler); }
                        }
                        catch (Exception ex) { SafeLog(log, "枚举现代处理器异常: " + ex.Message); }
                    }
                }
            }
            catch (Exception ex) { SafeLog(log, "读取现代 Handlers 注册表失败: " + hiveName + "\\" + path + " : " + ex.Message); }
        }

        private static void ReadHandlerCollections(RegistryKey root, string path, string hiveName, List<HandlerSnapshot> result, HashSet<string> seen, Action<string> log)
        {
            try
            {
                using (RegistryKey baseKey = root.OpenSubKey(path))
                {
                    if (baseKey == null) return;
                    foreach (string subName in baseKey.GetSubKeyNames())
                    {
                        try
                        {
                            Guid clsid;
                            if (!Guid.TryParse(subName, out clsid) || clsid == Guid.Empty)
                            {
                                SafeLog(log, "跳过静态/非 GUID HandlerCollection: " + hiveName + "\\" + path + "\\" + subName);
                                continue;
                            }
                            Guid collIid = IID_ISyncMgrHandlerCollection;
                            IntPtr pColl = IntPtr.Zero;
                            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, ModernSyncConstants.CLSCTX_ALL, ref collIid, out pColl);
                            if (hr < 0 || pColl == IntPtr.Zero)
                            {
                                SafeLog(log, "HandlerCollection CoCreateInstance 失败 " + subName + ": " + HrText(hr));
                                continue;
                            }
                            ISyncMgrHandlerCollection coll = null;
                            try { coll = (ISyncMgrHandlerCollection)Marshal.GetObjectForIUnknown(pColl); }
                            catch { coll = null; }
                            finally { try { Marshal.Release(pColl); } catch { } }
                            if (coll == null) continue;
                            string collectionIcon = null;
                            try
                            {
                                using (RegistryKey collectionKey = baseKey.OpenSubKey(subName))
                                {
                                    if (collectionKey != null) collectionIcon = ReadDefaultIcon(collectionKey);
                                }
                            }
                            catch { }
                            try
                            {
                                IEnumString en;
                                hr = coll.GetHandlerEnumerator(out en);
                                if (hr < 0 || en == null)
                                {
                                    SafeLog(log, "HandlerCollection.GetHandlerEnumerator 失败 " + subName + ": " + HrText(hr));
                                    continue;
                                }
                                try
                                {
                                    for (int i = 0; i < 500; i++)
                                    {
                                        IntPtr pStr; uint fetched;
                                        hr = en.Next(1, out pStr, out fetched);
                                        if (hr < 0 || fetched == 0 || pStr == IntPtr.Zero) break;
                                        string handlerId = TakeStr(pStr);
                                        if (string.IsNullOrEmpty(handlerId)) continue;
                                        if (!seen.Add(handlerId)) continue;
                                        Guid iidHandler = IID_ISyncMgrHandler;
                                        IntPtr pHandler = IntPtr.Zero;
                                        hr = coll.BindToHandler(handlerId, ref iidHandler, out pHandler);
                                        if (hr < 0 || pHandler == IntPtr.Zero)
                                        {
                                            var fail = NewFailedHandler(handlerId, null, collectionIcon, hiveName + "\\HandlerCollections\\" + subName, "BindToHandler -> " + HrText(hr));
                                            result.Add(fail);
                                            SafeLog(log, "绑定现代处理器失败 " + handlerId + ": " + HrText(hr));
                                            continue;
                                        }
                                        ISyncMgrHandler handler = null;
                                        try { handler = (ISyncMgrHandler)Marshal.GetObjectForIUnknown(pHandler); }
                                        catch { handler = null; }
                                        finally { try { Marshal.Release(pHandler); } catch { } }
                                        if (handler == null)
                                        {
                                            var fail = NewFailedHandler(handlerId, null, collectionIcon, hiveName + "\\HandlerCollections\\" + subName, "无法包装 ISyncMgrHandler");
                                            result.Add(fail);
                                            continue;
                                        }
                                        try
                                        {
                                            HandlerSnapshot snap = BuildHandlerSnapshot(handlerId, handler, Guid.Empty, null, collectionIcon, hiveName + "\\HandlerCollections\\" + subName, hr, log);
                                            result.Add(snap);
                                        }
                                        finally { SafeRelease(handler); }
                                    }
                                }
                                finally { SafeRelease(en); }
                            }
                            finally { SafeRelease(coll); }
                        }
                        catch (Exception ex) { SafeLog(log, "枚举 HandlerCollection 异常: " + ex.Message); }
                    }
                }
            }
            catch (Exception ex) { SafeLog(log, "读取 HandlerCollections 注册表失败: " + hiveName + "\\" + path + " : " + ex.Message); }
        }

        private static string ReadDefaultIcon(RegistryKey key)
        {
            if (key == null) return null;
            try
            {
                using (RegistryKey iconKey = key.OpenSubKey("DefaultIcon"))
                {
                    if (iconKey != null)
                    {
                        string value = iconKey.GetValue(null) as string;
                        if (!string.IsNullOrEmpty(value)) return value;
                    }
                }
            }
            catch { }
            try { return key.GetValue("DefaultIcon") as string; }
            catch { return null; }
        }

        private static void LoadConfiguredIcon(HandlerSnapshot snap, string iconLocation)
        {
            if (snap == null || string.IsNullOrEmpty(iconLocation)) return;
            try
            {
                if (snap.Icon == null) snap.Icon = IconUtil.TryLoadFromIconLocation(iconLocation);
                if (snap.Icon32 == null) snap.Icon32 = IconUtil.TryLoadFromIconLocation(iconLocation, 32);
                if (snap.IconHighRes == null) snap.IconHighRes = IconUtil.TryLoadFromIconLocation(iconLocation, 256);
                string icon = snap.Icon != null ? snap.Icon.Width + "x" + snap.Icon.Height : "null";
                string icon32 = snap.Icon32 != null ? snap.Icon32.Width + "x" + snap.Icon32.Height : "null";
                string iconHighRes = snap.IconHighRes != null ? snap.IconHighRes.Width + "x" + snap.IconHighRes.Height : "null";
                snap.Messages.Add("DefaultIcon: " + iconLocation + " -> Icon=" + icon + ", Icon32=" + icon32 + ", IconHighRes=" + iconHighRes);
            }
            catch (Exception ex)
            {
                snap.Messages.Add("DefaultIcon 加载异常: " + ex.Message);
            }
        }

        private static HandlerSnapshot NewFailedHandler(string handlerId, string fallbackName, string fallbackIcon, string source, string error)
        {
            var snap = new HandlerSnapshot();
            snap.IsModern = true;
            snap.HandlerId = handlerId;
            snap.BackendName = "Windows Vista+ Sync Center (ISyncMgrHandler)";
            snap.Name = !string.IsNullOrEmpty(fallbackName) ? fallbackName : handlerId;
            snap.ComHandlerName = snap.Name;
            snap.Error = error;
            snap.Messages.Add("Source: " + source);
            LoadConfiguredIcon(snap, fallbackIcon);
            snap.Messages.Add(error);
            return snap;
        }

        private static HandlerSnapshot BuildHandlerSnapshot(string handlerId, ISyncMgrHandler handler, Guid clsid, string fallbackName, string fallbackIcon, string source, int createHr, Action<string> log)
        {
            var snap = new HandlerSnapshot();
            snap.IsModern = true;
            snap.HandlerId = handlerId;
            snap.BackendName = "Windows Vista+ Sync Center (ISyncMgrHandler)";
            snap.Name = !string.IsNullOrEmpty(fallbackName) ? fallbackName : handlerId;
            snap.ComHandlerName = snap.Name;
            snap.CoCreateHr = createHr;
            snap.CoCreateOk = true;
            snap.Messages.Add("Provider: " + snap.BackendName);
            snap.Messages.Add("Source: " + source);
            LoadConfiguredIcon(snap, fallbackIcon);
            snap.Messages.Add("HandlerID: " + handlerId + (clsid != Guid.Empty ? "  CLSID: " + clsid.ToString("B") : ""));
            snap.Messages.Add("CoCreateInstance/BindToHandler -> " + HrText(createHr));
            try
            {
                IntPtr pName;
                int hr = handler.GetName(out pName);
                snap.Messages.Add("ISyncMgrHandler.GetName -> " + HrText(hr));
                string name = TakeStr(pName);
                if (!string.IsNullOrEmpty(name))
                {
                    snap.Name = name;
                    snap.ComHandlerName = name;
                }
                uint caps, pol;
                hr = handler.GetCapabilities(out caps);
                snap.Capabilities = caps;
                snap.Messages.Add("ISyncMgrHandler.GetCapabilities -> " + HrText(hr) + " 0x" + caps.ToString("X"));
                hr = handler.GetPolicies(out pol);
                snap.Policies = pol;
                snap.Messages.Add("ISyncMgrHandler.GetPolicies -> " + HrText(hr) + " 0x" + pol.ToString("X"));

                ISyncMgrHandlerInfo info = null;
                hr = handler.GetHandlerInfo(out info);
                snap.GetHandlerInfoHr = hr;
                snap.Messages.Add("ISyncMgrHandler.GetHandlerInfo -> " + HrText(hr));
                if (hr >= 0 && info != null)
                {
                    try
                    {
                        int type;
                        hr = info.GetType(out type);
                        snap.Messages.Add("HandlerInfo.GetType -> " + HrText(hr) + " " + type);
                        IntPtr p;
                        hr = info.GetTypeLabel(out p);
                        snap.TypeLabel = TakeStr(p);
                        snap.Messages.Add("HandlerInfo.GetTypeLabel -> " + HrText(hr) + " \"" + snap.TypeLabel + "\"");
                        hr = info.GetComment(out p);
                        snap.Comment = TakeStr(p);
                        snap.Messages.Add("HandlerInfo.GetComment -> " + HrText(hr) + " \"" + snap.Comment + "\"");
                        FILETIME ft;
                        hr = info.GetLastSyncTime(out ft);
                        snap.Messages.Add("HandlerInfo.GetLastSyncTime -> " + HrText(hr));
                        if (hr >= 0) ApplyLastSync(ft, snap);
                        if (string.IsNullOrEmpty(snap.LastSyncDisplay)) snap.LastSyncDisplay = "(未提供)";
                        hr = info.IsActive();
                        snap.Active = BoolHr(hr);
                        snap.Messages.Add("HandlerInfo.IsActive -> " + HrText(hr));
                        hr = info.IsEnabled();
                        snap.Enabled = BoolHr(hr);
                        snap.Messages.Add("HandlerInfo.IsEnabled -> " + HrText(hr));
                        hr = info.IsConnected();
                        snap.Connected = BoolHr(hr);
                        snap.Messages.Add("HandlerInfo.IsConnected -> " + HrText(hr));
                    }
                    finally { SafeRelease(info); }
                }
                snap.InitializeOk = true;
                snap.EnumOk = true;

                ISyncMgrSyncItemContainer container = handler as ISyncMgrSyncItemContainer;
                if (container == null)
                {
                    snap.Messages.Add("处理器未提供 ISyncMgrSyncItemContainer");
                    return snap;
                }
                uint count;
                hr = container.GetSyncItemCount(out count);
                snap.Messages.Add("ISyncMgrSyncItemContainer.GetSyncItemCount -> " + HrText(hr) + " count=" + count);
                if (hr == ModernSyncConstants.E_ACCESSDENIED)
                {
                    snap.Error = "GetSyncItemCount 失败: " + HrText(hr);
                    return snap;
                }
                if (hr < 0) snap.Error = "GetSyncItemCount 失败: " + HrText(hr);
                IEnumSyncMgrSyncItems en;
                hr = container.GetSyncItemEnumerator(out en);
                snap.EnumHr = hr;
                snap.Messages.Add("ISyncMgrSyncItemContainer.GetSyncItemEnumerator -> " + HrText(hr));
                if (hr < 0 || en == null)
                {
                    if (string.IsNullOrEmpty(snap.Error)) snap.Error = "GetSyncItemEnumerator 失败: " + HrText(hr);
                    return snap;
                }
                try
                {
                    for (int i = 0; i < 500; i++)
                    {
                        IntPtr pItem; uint fetched;
                        hr = en.Next(1, out pItem, out fetched);
                        if (hr < 0 || fetched == 0 || pItem == IntPtr.Zero)
                        {
                            snap.Messages.Add("IEnumSyncMgrSyncItems.Next -> " + HrText(hr) + " fetched=" + fetched);
                            break;
                        }
                        ISyncMgrSyncItem item = null;
                        try { item = (ISyncMgrSyncItem)Marshal.GetObjectForIUnknown(pItem); }
                        catch { item = null; }
                        finally { try { Marshal.Release(pItem); } catch { } }
                        if (item == null) continue;
                        try { snap.Items.Add(BuildItemSnapshot(item, snap.Name, log)); }
                        catch (Exception ex) { snap.Messages.Add("读取同步项异常: " + ex.Message); }
                        finally { SafeRelease(item); }
                    }
                }
                finally { SafeRelease(en); }
                snap.EnumOk = hr >= 0;
                if (snap.Items.Count == 0 && string.IsNullOrEmpty(snap.Error) && snap.EnumOk)
                {
                    var placeholder = new ItemSnapshot();
                    placeholder.IsModern = true;
                    placeholder.IsHandlerLevel = true;
                    placeholder.ItemId = Guid.Empty;
                    placeholder.ProviderItemId = handlerId;
                    placeholder.Name = snap.Name;
                    placeholder.State = (uint)SYNCMGRITEMSTATE.CHECKED;
                    placeholder.TypeLabel = snap.TypeLabel;
                    placeholder.Comment = snap.Comment;
                    placeholder.Enabled = snap.Enabled;
                    placeholder.Connected = snap.Connected;
                    placeholder.HasLastUpdateFlag = snap.LastSyncUtc.HasValue;
                    placeholder.LastUpdateUtc = snap.LastSyncUtc;
                    placeholder.LastUpdateDisplay = string.IsNullOrEmpty(snap.LastSyncDisplay) ? "(未提供)" : snap.LastSyncDisplay;
                    placeholder.Capabilities = snap.Capabilities;
                    placeholder.Policies = snap.Policies;
                    snap.Items.Add(placeholder);
                    snap.Messages.Add("处理器没有子同步项：创建处理器级同步项（使用 ISyncMgrControl.StartHandlerSync）。");
                }
            }
            catch (Exception ex)
            {
                snap.Error = ex.GetType().Name + ": " + ex.Message;
                snap.Messages.Add("异常: " + ex);
                SafeLog(log, "处理现代处理器 " + handlerId + " 异常: " + ex.Message);
            }
            return snap;
        }

        private static void ApplyLastSync(FILETIME ft, HandlerSnapshot snap)
        {
            long fileTime = ((long)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;
            if (fileTime == 0) return;
            try
            {
                DateTime utc = DateTime.FromFileTimeUtc(fileTime);
                snap.LastSyncUtc = utc;
                snap.LastSyncDisplay = utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            }
            catch { }
        }

        private static void ApplyLastSync(FILETIME ft, ItemSnapshot snap)
        {
            long fileTime = ((long)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;
            if (fileTime == 0) return;
            try
            {
                DateTime utc = DateTime.FromFileTimeUtc(fileTime);
                snap.LastUpdateUtc = utc;
                snap.HasLastUpdateFlag = true;
                snap.LastUpdateFileTime = fileTime;
                snap.LastUpdateDisplay = utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            }
            catch { }
        }

        private static ItemSnapshot BuildItemSnapshot(ISyncMgrSyncItem item, string handlerName, Action<string> log)
        {
            var snap = new ItemSnapshot();
            snap.IsModern = true;
            snap.ItemId = Guid.Empty;
            snap.State = (uint)SYNCMGRITEMSTATE.CHECKED;
            IntPtr p;
            int hr = item.GetItemID(out p);
            snap.ProviderItemId = TakeStr(p);
            hr = item.GetName(out p);
            snap.Name = TakeStr(p);
            if (string.IsNullOrEmpty(snap.Name)) snap.Name = "(未命名项)";
            if (string.IsNullOrEmpty(snap.ProviderItemId)) snap.ProviderItemId = "name:" + handlerName + ":" + snap.Name;
            uint caps, pol;
            item.GetCapabilities(out caps);
            snap.Capabilities = caps;
            item.GetPolicies(out pol);
            snap.Policies = pol;
            ISyncMgrSyncItemInfo info = null;
            hr = item.GetItemInfo(out info);
            if (hr >= 0 && info != null)
            {
                try
                {
                    IntPtr t;
                    info.GetTypeLabel(out t); snap.TypeLabel = TakeStr(t);
                    info.GetComment(out t); snap.Comment = TakeStr(t);
                    FILETIME ft;
                    if (info.GetLastSyncTime(out ft) >= 0) ApplyLastSync(ft, snap);
                    snap.Enabled = BoolHr(info.IsEnabled());
                    snap.Connected = BoolHr(info.IsConnected());
                }
                finally { SafeRelease(info); }
            }
            if (!snap.HasLastUpdateFlag) snap.LastUpdateDisplay = "(未提供)";
            SafeLog(log, "现代同步项: " + snap.Name + " (Handler=" + handlerName + ", ItemID=" + snap.ProviderItemId + ")");
            return snap;
        }

        internal static string StatusTypeText(int status)
        {
            switch (status)
            {
                case 3: return "SUCCEEDED";
                case 4: return "FAILED";
                case 5: return "STOPPED";
                case 6: return "FAILED";
                default: return "UNKNOWN";
            }
        }

        internal static string StatusText(int status)
        {
            switch (status)
            {
                case 1: return "正在同步";
                case 2: return "正在同步（不确定进度）";
                case 3: return "成功";
                case 4: return "失败";
                case 5: return "已取消";
                case 6: return "已断开连接";
                default: return "状态 " + status;
            }
        }

        internal static void SafeRelease(object o)
        {
            if (o == null) return;
            try { Marshal.FinalReleaseComObject(o); } catch { }
        }

        internal static void SafeLog(Action<string> log, string message)
        {
            if (log == null) return;
            try { log(message); } catch { }
        }
    }
}
