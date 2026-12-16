using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Win32.SyncCenter
{
    public static class PropertiesRunner
    {
        public static void Show(Guid handlerClsid, string handlerName, Guid itemId, string itemName, IntPtr ownerHwnd, Action<string> log)
        {
            Action<string> safeLog = delegate (string m) { if (log != null) { try { log(m); } catch { } } };
            ISyncMgrSynchronize sync = null;
            try
            {
                int hr = SyncRunner.CreateHandler(handlerClsid, out sync);
                safeLog("[属性] CoCreateInstance -> " + SyncMgrApi.HrText(hr));
                if (hr < 0 || sync == null) return;
                uint initFlags = (uint)SYNCMGRFLAG.MANUAL | (uint)SYNCMGRFLAG.MAYBOTHERUSER;
                hr = sync.Initialize(0, initFlags, 0, IntPtr.Zero);
                safeLog("[属性] Initialize(" + SyncMgrApi.InitFlagsText(initFlags) + ") -> " + SyncMgrApi.HrText(hr));
                if (hr < 0 || hr == SyncMgrApi.S_FALSE)
                {
                    safeLog("[属性] 处理器未初始化成功，无法显示属性对话框。");
                    return;
                }
                ISyncMgrEnumItems en = null;
                hr = sync.EnumSyncMgrItems(out en);
                safeLog("[属性] EnumSyncMgrItems -> " + SyncMgrApi.HrText(hr));
                if (en != null) { try { Marshal.FinalReleaseComObject(en); } catch { } }
                var names = new Dictionary<Guid, string>();
                names[itemId] = itemName;
                var runner = new SyncRunner(new List<SyncJob>(), IntPtr.Zero);
                runner.Log += safeLog;
                var callback = new SyncCallback(runner, handlerName, names, false);
                hr = sync.SetProgressCallback(callback);
                safeLog("[属性] SetProgressCallback -> " + SyncMgrApi.HrText(hr));
                if (hr < 0) return;
                hr = sync.ShowProperties(ownerHwnd, ref itemId);
                safeLog("[属性] ShowProperties -> " + SyncMgrApi.HrText(hr));
                if (callback.WaitShowPropertiesCompleted(3000))
                {
                    safeLog("[属性] ShowPropertiesCompleted hr=" + SyncMgrApi.HrText(callback.ShowPropertiesCompletedHr));
                }
                else
                {
                    safeLog("[属性] 未在 3 秒内收到 ShowPropertiesCompleted（对话框可能异步或处理器未回调）。");
                }
            }
            catch (Exception ex)
            {
                safeLog("[属性] 异常: " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (sync != null)
                {
                    try { sync.SetProgressCallback(null); } catch { }
                    try { Marshal.FinalReleaseComObject(sync); } catch { }
                }
            }
        }
    }
}
