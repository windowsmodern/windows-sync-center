using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Win32.SyncCenter
{
    public static class SyncDiscovery
    {
        public const string HklmHandlersPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\SyncMgr\Handlers";
        public const string HkcuHandlersPath = @"Software\Microsoft\Windows\CurrentVersion\SyncMgr\Handlers";

        public static readonly uint[] UiInitFlags = new uint[]
        {
            (uint)SYNCMGRFLAG.MANUAL,
            (uint)SYNCMGRFLAG.MANUAL | (uint)SYNCMGRFLAG.SETTINGS,
            (uint)SYNCMGRFLAG.SETTINGS
        };

        public static readonly uint[] ProbeInitFlags = new uint[]
        {
            (uint)SYNCMGRFLAG.MANUAL,
            (uint)SYNCMGRFLAG.MANUAL | (uint)SYNCMGRFLAG.MAYBOTHERUSER,
            (uint)SYNCMGRFLAG.MANUAL | (uint)SYNCMGRFLAG.SETTINGS,
            (uint)SYNCMGRFLAG.SETTINGS
        };

        public static List<HandlerRegistration> ReadHandlerRegistrations(Action<string> log)
        {
            var result = new List<HandlerRegistration>();
            var seen = new HashSet<Guid>();
            ReadFromHive(Registry.LocalMachine, HklmHandlersPath, "HKLM", result, seen, log);
            ReadFromHive(Registry.CurrentUser, HkcuHandlersPath, "HKCU", result, seen, log);
            return result;
        }

        private static void ReadFromHive(RegistryKey root, string path, string hiveName, List<HandlerRegistration> result, HashSet<Guid> seen, Action<string> log)
        {
            try
            {
                using (RegistryKey handlers = root.OpenSubKey(path))
                {
                    if (handlers == null)
                    {
                        SafeLog(log, "注册表项不存在: " + hiveName + "\\" + path);
                        return;
                    }
                    foreach (string subName in handlers.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey key = handlers.OpenSubKey(subName))
                            {
                                if (key == null) continue;
                                string defaultName = key.GetValue(null) as string;
                                string defaultIcon = null;
                                using (RegistryKey iconKey = key.OpenSubKey("DefaultIcon"))
                                {
                                    if (iconKey != null) defaultIcon = iconKey.GetValue(null) as string;
                                }
                                uint? regFlags = TryGetUInt(key, "RegistrationFlags");
                                Guid clsid;
                                bool parsed = Guid.TryParse(subName, out clsid);
                                if (!parsed)
                                {
                                    parsed = TryGuidFromValue(key, "CLSID", out clsid)
                                          || TryGuidFromValue(key, "Handler", out clsid)
                                          || TryGuidFromValue(key, "HandlerCLSID", out clsid)
                                          || (!string.IsNullOrEmpty(defaultName) && Guid.TryParse(defaultName, out clsid));
                                }
                                if (!parsed)
                                {
                                    SafeLog(log, "无法把注册表处理器项解析成 CLSID: " + hiveName + "\\" + path + "\\" + subName);
                                    continue;
                                }
                                if (!seen.Add(clsid)) continue;
                                result.Add(new HandlerRegistration
                                {
                                    Clsid = clsid,
                                    Hive = hiveName,
                                    SubKeyName = subName,
                                    DefaultName = defaultName,
                                    DefaultIcon = defaultIcon,
                                    RegistrationFlags = regFlags
                                });
                                SafeLog(log, string.Format("发现处理器 {0} [{1}] {2}", clsid.ToString("B"), hiveName, defaultName ?? "(无注册名称)"));
                            }
                        }
                        catch (Exception ex)
                        {
                            SafeLog(log, "读取处理器子项失败: " + hiveName + "\\" + path + "\\" + subName + " : " + ex.Message);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                SafeLog(log, "读取处理器注册表失败: " + hiveName + "\\" + path + " : " + ex.Message);
            }
        }

        private static bool TryGuidFromValue(RegistryKey key, string valueName, out Guid result)
        {
            result = Guid.Empty;
            try
            {
                string s = key.GetValue(valueName) as string;
                return !string.IsNullOrEmpty(s) && Guid.TryParse(s.Trim(), out result);
            }
            catch { return false; }
        }

        private static uint? TryGetUInt(RegistryKey key, string valueName)
        {
            try
            {
                object value = key.GetValue(valueName);
                if (value == null) return null;
                return Convert.ToUInt32(value);
            }
            catch { return null; }
        }

        public static List<HandlerSnapshot> EnumerateAll(Action<string> log)
        {
            List<HandlerRegistration> regs = ReadHandlerRegistrations(log);
            var result = new List<HandlerSnapshot>();
            foreach (HandlerRegistration reg in regs)
            {
                var attempts = new List<HandlerSnapshot>();
                HandlerSnapshot chosen = null;
                foreach (uint flags in UiInitFlags)
                {
                    if (chosen != null) break;
                    HandlerSnapshot snap = EnumerateHandlerOnce(reg, flags, log);
                    attempts.Add(snap);
                    if (snap.Error == null && snap.InitializeOk && snap.Items.Count > 0) chosen = snap;
                    if (!snap.CoCreateOk) break;
                }
                if (chosen == null) chosen = ChooseBest(attempts);
                if (chosen == null) continue;
                if (attempts.Count > 1)
                {
                    chosen.Messages.Add(string.Format("枚举时共尝试 {0} 种 Initialize 标志。", attempts.Count));
                }
                result.Add(chosen);
            }
            return result;
        }

        private static HandlerSnapshot ChooseBest(List<HandlerSnapshot> attempts)
        {
            if (attempts.Count == 0) return null;
            HandlerSnapshot best = null;
            foreach (HandlerSnapshot a in attempts)
            {
                if (!a.InitializeOk) continue;
                if (best == null || a.Items.Count > best.Items.Count) best = a;
            }
            if (best != null) return best;
            foreach (HandlerSnapshot a in attempts)
            {
                if (a.CoCreateOk) return a;
            }
            return attempts[0];
        }

        private static readonly Guid IID_ISyncMgrSynchronize = new Guid("6295DF40-35EE-11d1-8707-00C04FD93327");

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance([In] ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, [In] ref Guid riid, out IntPtr ppv);

        private static int CreateHandler(Guid clsid, out ISyncMgrSynchronize sync)
        {
            sync = null;
            Guid iid = IID_ISyncMgrSynchronize;
            IntPtr p = IntPtr.Zero;
            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, SyncMgrApi.CLSCTX_ALL, ref iid, out p);
            if (hr < 0 || p == IntPtr.Zero)
            {
                if (p != IntPtr.Zero) Marshal.Release(p);
                return hr;
            }
            try
            {
                object obj = Marshal.GetObjectForIUnknown(p);
                sync = obj as ISyncMgrSynchronize;
                if (sync == null) return SyncMgrApi.E_NOINTERFACE;
            }
            catch (Exception ex)
            {
                return Marshal.GetHRForException(ex);
            }
            finally
            {
                Marshal.Release(p);
            }
            return hr;
        }

        internal static HandlerSnapshot EnumerateHandlerOnce(HandlerRegistration reg, uint initFlags, Action<string> log)
        {
            var snap = new HandlerSnapshot { Registration = reg, InitFlags = initFlags };
            snap.Name = FirstNonEmpty(reg.DefaultName, "处理器 " + reg.Clsid.ToString("B"));
            snap.Icon = IconUtil.TryLoadFromIconLocation(reg.DefaultIcon);
            snap.Icon32 = IconUtil.TryLoadFromIconLocation(reg.DefaultIcon, 32);
            ISyncMgrSynchronize sync = null;
            ISyncMgrEnumItems en = null;
            try
            {
                int hr = CreateHandler(reg.Clsid, out sync);
                snap.CoCreateHr = hr;
                snap.CoCreateOk = (hr >= 0 && sync != null);
                snap.Messages.Add("CoCreateInstance(ISyncMgrSynchronize) -> " + SyncMgrApi.HrText(hr));
                if (!snap.CoCreateOk)
                {
                    snap.Error = "CoCreateInstance 失败: " + SyncMgrApi.HrText(hr);
                    return snap;
                }

                IntPtr pInfo = IntPtr.Zero;
                hr = sync.GetHandlerInfo(out pInfo);
                snap.GetHandlerInfoHr = hr;
                snap.Messages.Add("GetHandlerInfo -> " + SyncMgrApi.HrText(hr));
                if (hr >= 0 && pInfo != IntPtr.Zero)
                {
                    try
                    {
                        var info = (SYNCMGRHANDLERINFO)Marshal.PtrToStructure(pInfo, typeof(SYNCMGRHANDLERINFO));
                        string name = CleanName(info.wszHandlerName);
                        if (!string.IsNullOrEmpty(name)) snap.ComHandlerName = name;
                        snap.HandlerFlags = info.SyncMgrHandlerFlags;
                        Bitmap comIcon = IconUtil.ToBitmap(info.hIcon, 16);
                        if (comIcon != null) snap.Icon = comIcon;
                        Bitmap comIcon32 = IconUtil.ToBitmapIfNativeSize(info.hIcon, 32);
                        if (comIcon32 != null) snap.Icon32 = comIcon32;
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(pInfo);
                    }
                }
                snap.Name = FirstNonEmpty(snap.ComHandlerName, reg.DefaultName, "处理器 " + reg.Clsid.ToString("B"));

                hr = sync.Initialize(0, initFlags, 0, IntPtr.Zero);
                snap.InitHr = hr;
                snap.Messages.Add("Initialize(" + SyncMgrApi.InitFlagsText(initFlags) + ") -> " + SyncMgrApi.HrText(hr));
                if (hr < 0)
                {
                    snap.Error = "Initialize 失败: " + SyncMgrApi.HrText(hr);
                    return snap;
                }
                if (hr == SyncMgrApi.S_FALSE)
                {
                    snap.Messages.Add("Initialize 返回 S_FALSE：处理器不处理该事件，未枚举同步项。");
                    return snap;
                }
                snap.InitializeOk = true;

                ISyncMgrEnumItems enumerator;
                hr = sync.EnumSyncMgrItems(out enumerator);
                snap.EnumHr = hr;
                snap.Messages.Add("EnumSyncMgrItems -> " + SyncMgrApi.HrText(hr));
                if (hr < 0 || enumerator == null)
                {
                    snap.Error = "EnumSyncMgrItems 失败: " + SyncMgrApi.HrText(hr);
                    return snap;
                }
                en = enumerator;
                snap.EnumOk = true;

                int itemSize = Marshal.SizeOf(typeof(SYNCMGRITEM));
                snap.Messages.Add("Marshal.SizeOf(SYNCMGRITEM) = " + itemSize);
                IntPtr buffer = Marshal.AllocHGlobal(itemSize);
                try
                {
                    byte[] zero = new byte[itemSize];
                    for (int i = 0; i < 10000; i++)
                    {
                        Marshal.Copy(zero, 0, buffer, itemSize);
                        Marshal.WriteInt32(buffer, itemSize);
                        uint fetched;
                        int nhr = en.Next(1, buffer, out fetched);
                        if (nhr < 0)
                        {
                            snap.Messages.Add("ISyncMgrEnumItems::Next -> " + SyncMgrApi.HrText(nhr));
                            break;
                        }
                        if (fetched == 0) break;
                        var native = (SYNCMGRITEM)Marshal.PtrToStructure(buffer, typeof(SYNCMGRITEM));
                        snap.Items.Add(CreateItemSnapshot(native));
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            catch (Exception ex)
            {
                snap.Error = ex.GetType().Name + ": " + ex.Message;
                snap.Messages.Add("异常: " + ex);
                SafeLog(log, "处理器 " + reg.Clsid.ToString("B") + " 枚举失败: " + ex.Message);
            }
            finally
            {
                if (en != null) { try { Marshal.FinalReleaseComObject(en); } catch { } }
                if (sync != null) { try { Marshal.FinalReleaseComObject(sync); } catch { } }
            }
            return snap;
        }

        private static ItemSnapshot CreateItemSnapshot(SYNCMGRITEM native)
        {
            var item = new ItemSnapshot();
            item.ItemId = native.ItemID;
            item.Name = CleanName(native.wszItemName);
            if (string.IsNullOrEmpty(item.Name)) item.Name = "(未命名项)";
            item.Flags = native.dwFlags;
            item.State = native.dwItemState;
            item.HasLastUpdateFlag = (native.dwFlags & (uint)SYNCMGRITEMFLAGS.LASTUPDATETIME) != 0;
            uint low = unchecked((uint)native.ftLastUpdate.dwLowDateTime);
            uint high = unchecked((uint)native.ftLastUpdate.dwHighDateTime);
            item.LastUpdateFileTime = ((long)high << 32) | low;
            if (item.HasLastUpdateFlag && item.LastUpdateFileTime != 0)
            {
                try { item.LastUpdateUtc = DateTime.FromFileTimeUtc(item.LastUpdateFileTime); }
                catch { item.LastUpdateUtc = null; }
            }
            if (!item.HasLastUpdateFlag) item.LastUpdateDisplay = "(未提供)";
            else if (item.LastUpdateUtc.HasValue) item.LastUpdateDisplay = item.LastUpdateUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            else item.LastUpdateDisplay = "(无)";
            item.Icon = IconUtil.ToBitmap(native.hIcon, 16);
            return item;
        }

        private static string CleanName(string value)
        {
            if (value == null) return "";
            return value.TrimEnd('\0').Trim();
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string v in values)
            {
                if (!string.IsNullOrEmpty(v)) return v;
            }
            return "";
        }

        private static void SafeLog(Action<string> log, string message)
        {
            if (log == null) return;
            try { log(message); } catch { }
        }
    }
}
