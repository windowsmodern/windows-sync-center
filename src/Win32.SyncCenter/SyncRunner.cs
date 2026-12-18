using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Win32.SyncCenter
{
    public sealed class SyncJob
    {
        public HandlerSnapshot Handler;
        public List<ItemSnapshot> Items = new List<ItemSnapshot>();
    }

    public sealed class SyncRunItemResult
    {
        public string HandlerName;
        public Guid ItemId;
        public string ItemIdText;
        public string ItemName;
        public string StatusType = "PENDING";
        public string StatusText = "";
        public string Detail = "";
        public bool IsTerminal;
        public SyncRunStatus Status = SyncRunStatus.Pending;
        public SyncSeverity Severity = SyncSeverity.None;
        public int ErrorCount;
        public int ConflictCount;
    }

    public sealed class ProgressSnapshot
    {
        public string HandlerName;
        public string ItemName;
        public Guid ItemId;
        public bool HasStatusText;
        public string StatusText;
        public bool HasStatusType;
        public uint StatusType;
        public SyncRunStatus Status = SyncRunStatus.Unknown;
        public SyncSeverity Severity = SyncSeverity.None;
        public bool HasProgressValue;
        public int ProgressValue;
        public bool HasProgressMax;
        public int ProgressMax;
        public DateTime UpdatedUtc;
    }

    public sealed class SyncRunner
    {
        private readonly object _stateLock = new object();
        private readonly List<SyncJob> _jobs;
        private readonly IntPtr _ownerHwnd;
        private readonly int _prepareTimeoutMs;
        private readonly int _syncTimeoutMs;
        private ProgressSnapshot _currentProgress;
        private volatile bool _cancelAll;
        private readonly HashSet<Guid> _cancelItems = new HashSet<Guid>();
        private readonly List<SyncRunItemResult> _results = new List<SyncRunItemResult>();

        public event Action<string> Log;
        public bool IsCancellationRequested { get { return _cancelAll; } }
        public ProgressSnapshot CurrentProgress { get { lock (_stateLock) { return _currentProgress; } } }

        public SyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd)
            : this(jobs, ownerHwnd, 120000, 30 * 60 * 1000)
        {
        }

        public SyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd, int prepareTimeoutMs, int syncTimeoutMs)
        {
            _jobs = jobs;
            _ownerHwnd = ownerHwnd;
            _prepareTimeoutMs = prepareTimeoutMs;
            _syncTimeoutMs = syncTimeoutMs;
            foreach (SyncJob job in _jobs)
            {
                foreach (ItemSnapshot item in job.Items)
                {
                    var r = new SyncRunItemResult();
                    r.HandlerName = job.Handler.Name;
                    r.ItemId = item.ItemId;
                    r.ItemIdText = item.ItemId.ToString("B");
                    r.ItemName = item.Name;
                    r.StatusType = "PENDING";
                    r.StatusText = "等待同步";
                    r.Status = SyncRunStatus.Pending;
                    r.Severity = SyncSeverity.None;
                    _results.Add(r);
                }
            }
        }

        public void RequestCancelAll()
        {
            _cancelAll = true;
        }

        public void RequestCancelItem(Guid itemId)
        {
            lock (_stateLock) { _cancelItems.Add(itemId); }
        }

        public bool IsItemCancellationRequested(Guid itemId)
        {
            lock (_stateLock) { return _cancelItems.Contains(itemId); }
        }

        public void Run()
        {
            foreach (SyncJob job in _jobs)
            {
                if (_cancelAll)
                {
                    RaiseLog("已请求停止：跳过 " + job.Handler.Name);
                    MarkJobItems(job, "SKIPPED", "已请求停止，跳过该处理器", true);
                    continue;
                }
                RunJob(job);
                MarkJobItems(job, "UNKNOWN", "未收到处理器最终状态", true);
            }
            SetCurrentProgress(null);
        }

        public List<SyncRunItemResult> GetResults()
        {
            lock (_stateLock)
            {
                var list = new List<SyncRunItemResult>();
                foreach (SyncRunItemResult r in _results)
                {
                    var copy = new SyncRunItemResult();
                    copy.HandlerName = r.HandlerName;
                    copy.ItemId = r.ItemId;
                    copy.ItemIdText = r.ItemIdText;
                    copy.ItemName = r.ItemName;
                    copy.StatusType = r.StatusType;
                    copy.StatusText = r.StatusText;
                    copy.Detail = r.Detail;
                    copy.IsTerminal = r.IsTerminal;
                    copy.Status = r.Status;
                    copy.Severity = r.Severity;
                    copy.ErrorCount = r.ErrorCount;
                    copy.ConflictCount = r.ConflictCount;
                    list.Add(copy);
                }
                return list;
            }
        }

        private static bool IsTerminalStatus(string statusType)
        {
            if (string.IsNullOrEmpty(statusType)) return false;
            switch (statusType.ToUpperInvariant())
            {
                case "SUCCEEDED":
                case "FAILED":
                case "SKIPPED":
                case "STOPPED":
                case "DELETED":
                    return true;
                default:
                    return false;
            }
        }

        private SyncRunItemResult FindResult(string handlerName, Guid itemId)
        {
            foreach (SyncRunItemResult r in _results)
            {
                if (r.ItemId == itemId && string.Equals(r.HandlerName, handlerName, StringComparison.Ordinal)) return r;
            }
            return null;
        }

        internal void UpdateItemProgress(string handlerName, Guid itemId, string statusType, string statusText, bool hasStatusType, bool hasStatusText)
        {
            lock (_stateLock)
            {
                SyncRunItemResult match = FindResult(handlerName, itemId);
                if (match == null) return;
                if (hasStatusType && !string.IsNullOrEmpty(statusType))
                {
                    match.StatusType = statusType;
                    match.Status = SyncStatus.Parse(statusType);
                    match.IsTerminal = IsTerminalStatus(statusType);
                    if (match.Status == SyncRunStatus.Failed) match.Severity = SyncStatus.Max(match.Severity, SyncSeverity.Error);
                }
                if (hasStatusText) match.StatusText = statusText ?? "";
            }
        }

        internal void RecordItemError(string handlerName, Guid itemId, string text, uint level)
        {
            lock (_stateLock)
            {
                SyncRunItemResult match = FindResult(handlerName, itemId);
                if (match == null) return;
                match.Severity = SyncStatus.Max(match.Severity, SyncStatus.FromLegacyLogLevel(level));
                string prefix = level >= 3 ? "错误: " : (level == 2 ? "警告: " : "");
                string line = prefix + (text ?? "");
                if (!string.IsNullOrEmpty(match.Detail)) match.Detail += " | ";
                match.Detail += line;
            }
        }

        internal void MarkJobItems(SyncJob job, string statusType, string statusText, bool terminal)
        {
            lock (_stateLock)
            {
                foreach (ItemSnapshot it in job.Items)
                {
                    SyncRunItemResult match = FindResult(job.Handler.Name, it.ItemId);
                    if (match == null || match.IsTerminal) continue;
                    match.StatusType = statusType;
                    match.Status = SyncStatus.Parse(statusType);
                    if (match.Status == SyncRunStatus.Failed) match.Severity = SyncStatus.Max(match.Severity, SyncSeverity.Error);
                    match.StatusText = statusText;
                    if (terminal) match.IsTerminal = true;
                }
            }
        }

        private void RunJob(SyncJob job)
        {
            string handlerName = job.Handler.Name;
            Guid clsid = job.Handler.Clsid;
            foreach (ItemSnapshot cancelledItem in job.Items)
            {
                if (IsItemCancellationRequested(cancelledItem.ItemId))
                {
                    lock (_stateLock)
                    {
                        SyncRunItemResult cancelledResult = FindResult(handlerName, cancelledItem.ItemId);
                        if (cancelledResult != null && !cancelledResult.IsTerminal)
                        {
                            cancelledResult.StatusType = "SKIPPED";
                            cancelledResult.StatusText = "已请求停止";
                            cancelledResult.IsTerminal = true;
                        }
                    }
                }
            }
            var effectiveItems = new List<ItemSnapshot>();
            foreach (ItemSnapshot it in job.Items)
            {
                if (!IsItemCancellationRequested(it.ItemId)) effectiveItems.Add(it);
            }
            if (effectiveItems.Count == 0)
            {
                RaiseLog("=== 跳过处理器: " + handlerName + "，所有同步项已被请求取消 ===");
                return;
            }
            RaiseLog("=== 开始同步处理器: " + handlerName + " (" + clsid.ToString("B") + ")，实际同步项 " + effectiveItems.Count + " 个（原 " + job.Items.Count + " 个） ===");

            ISyncMgrSynchronize sync = null;
            ISyncMgrEnumItems en = null;
            SyncCallback callback = null;
            try
            {
                int hr = CreateHandler(clsid, out sync);
                if (hr < 0 || sync == null)
                {
                    RaiseLog("  CoCreateInstance 失败: " + SyncMgrApi.HrText(hr));
                    return;
                }

                uint initFlags = (uint)SYNCMGRFLAG.MANUAL | (uint)SYNCMGRFLAG.MAYBOTHERUSER;
                hr = sync.Initialize(0, initFlags, 0, IntPtr.Zero);
                RaiseLog("  Initialize(" + SyncMgrApi.InitFlagsText(initFlags) + ") -> " + SyncMgrApi.HrText(hr));
                if (hr < 0 || hr == SyncMgrApi.S_FALSE)
                {
                    RaiseLog("  处理器未初始化成功，跳过。");
                    return;
                }

                hr = sync.EnumSyncMgrItems(out en);
                RaiseLog("  EnumSyncMgrItems -> " + SyncMgrApi.HrText(hr));
                if (en != null)
                {
                    try { Marshal.FinalReleaseComObject(en); } catch { }
                    en = null;
                }

                var names = new Dictionary<Guid, string>();
                foreach (ItemSnapshot item in effectiveItems)
                {
                    if (!names.ContainsKey(item.ItemId)) names.Add(item.ItemId, item.Name);
                }
                callback = new SyncCallback(this, handlerName, names, effectiveItems.Count == 1);
                RaiseLog("  调用 SetProgressCallback...");
                hr = sync.SetProgressCallback(callback);
                RaiseLog("  SetProgressCallback -> " + SyncMgrApi.HrText(hr));
                if (hr < 0)
                {
                    RaiseLog("  SetProgressCallback 失败，跳过。");
                    return;
                }

                Guid[] itemIds = new Guid[effectiveItems.Count];
                for (int i = 0; i < effectiveItems.Count; i++) itemIds[i] = effectiveItems[i].ItemId;
                RaiseLog("  调用 PrepareForSync（" + itemIds.Length + " 项）...");
                GCHandle pinned = GCHandle.Alloc(itemIds, GCHandleType.Pinned);
                try
                {
                    hr = sync.PrepareForSync((uint)itemIds.Length, pinned.AddrOfPinnedObject(), _ownerHwnd, 0);
                }
                finally
                {
                    pinned.Free();
                }
                RaiseLog("  PrepareForSync -> " + SyncMgrApi.HrText(hr));
                if (hr < 0)
                {
                    RaiseLog("  PrepareForSync 失败，跳过 Synchronize。");
                    return;
                }

                RaiseLog("  等待 PrepareForSyncCompleted...");
                if (!callback.WaitPrepareCompleted(_prepareTimeoutMs))
                {
                    RaiseLog("  等待 PrepareForSyncCompleted 超时（" + _prepareTimeoutMs + " ms），跳过 Synchronize。");
                    return;
                }
                int prepareHr = callback.PrepareCompletedHr;
                RaiseLog("  PrepareForSyncCompleted hr=" + SyncMgrApi.HrText(prepareHr));
                if (prepareHr < 0)
                {
                    RaiseLog("  PrepareForSyncCompleted 表示失败，跳过 Synchronize。");
                    return;
                }

                bool anyActive = false;
                foreach (ItemSnapshot it in effectiveItems)
                {
                    if (!IsItemCancellationRequested(it.ItemId)) { anyActive = true; break; }
                }
                if (_cancelAll || !anyActive)
                {
                    RaiseLog("  同步前已请求停止，跳过 Synchronize。");
                    return;
                }

                RaiseLog("  调用 Synchronize...");
                hr = sync.Synchronize(_ownerHwnd);
                RaiseLog("  Synchronize -> " + SyncMgrApi.HrText(hr));
                if (hr == SyncMgrApi.S_OK)
                {
                    RaiseLog("  等待 SynchronizeCompleted...");
                    if (!callback.WaitSynchronizeCompleted(_syncTimeoutMs))
                    {
                        RaiseLog("  等待 SynchronizeCompleted 超时（" + _syncTimeoutMs + " ms）。");
                    }
                    else
                    {
                        RaiseLog("  SynchronizeCompleted hr=" + SyncMgrApi.HrText(callback.SynchronizeCompletedHr));
                    }
                }
            }
            catch (Exception ex)
            {
                RaiseLog("  同步处理器异常: " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (sync != null)
                {
                    try { sync.SetProgressCallback(null); } catch { }
                }
                if (en != null) { try { Marshal.FinalReleaseComObject(en); } catch { } }
                if (sync != null) { try { Marshal.FinalReleaseComObject(sync); } catch { } }
                GC.KeepAlive(callback);
            }
        }

        private void SetCurrentProgress(ProgressSnapshot snapshot)
        {
            lock (_stateLock) { _currentProgress = snapshot; }
        }

        internal void UpdateProgress(string handlerName, string itemName, Guid itemId, uint mask, string statusText, uint statusType, int value, int max)
        {
            SetCurrentProgress(new ProgressSnapshot
            {
                HandlerName = handlerName,
                ItemName = itemName,
                ItemId = itemId,
                HasStatusText = (mask & 0x1) != 0,
                StatusText = statusText,
                HasStatusType = (mask & 0x2) != 0,
                StatusType = statusType,
                Status = (mask & 0x2) != 0 ? SyncStatus.FromLegacyStatus(statusType) : SyncRunStatus.Unknown,
                Severity = (mask & 0x2) != 0 ? SyncStatus.SeverityOf(SyncStatus.FromLegacyStatus(statusType)) : SyncSeverity.None,
                HasProgressValue = (mask & 0x4) != 0,
                ProgressValue = value,
                HasProgressMax = (mask & 0x8) != 0,
                ProgressMax = max,
                UpdatedUtc = DateTime.UtcNow
            });
        }

        internal void RaiseLog(string message)
        {
            Action<string> handler = Log;
            if (handler == null) return;
            try { handler(message); } catch { }
        }

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance([In] ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, [In] ref Guid riid, out IntPtr ppv);
        private static readonly Guid IID_ISyncMgrSynchronize = new Guid("6295DF40-35EE-11d1-8707-00C04FD93327");

        internal static int CreateHandler(Guid clsid, out ISyncMgrSynchronize sync)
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
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class SyncCallback : ISyncMgrSynchronizeCallback
    {
        private readonly SyncRunner _runner;
        private readonly string _handlerName;
        private readonly Dictionary<Guid, string> _itemNames;
        private readonly ManualResetEvent _prepareEvent = new ManualResetEvent(false);
        private readonly ManualResetEvent _syncEvent = new ManualResetEvent(false);
        private readonly ManualResetEvent _propertiesEvent = new ManualResetEvent(false);
        private readonly object _lock = new object();
        private readonly Dictionary<Guid, string> _lastStatusByItem = new Dictionary<Guid, string>();
        private readonly bool _singleItemJob;

        internal SyncCallback(SyncRunner runner, string handlerName, Dictionary<Guid, string> itemNames, bool singleItemJob)
        {
            _runner = runner;
            _handlerName = handlerName;
            _itemNames = itemNames;
            _singleItemJob = singleItemJob;
        }

        public int PrepareCompletedHr { get; private set; }
        public int SynchronizeCompletedHr { get; private set; }
        public int ShowPropertiesCompletedHr { get; private set; }

        public bool WaitPrepareCompleted(int timeoutMs)
        {
            return MessagePump.Wait(_prepareEvent, timeoutMs);
        }

        public bool WaitSynchronizeCompleted(int timeoutMs)
        {
            return MessagePump.Wait(_syncEvent, timeoutMs);
        }

        public bool WaitShowPropertiesCompleted(int timeoutMs)
        {
            return MessagePump.Wait(_propertiesEvent, timeoutMs);
        }

        public int ShowPropertiesCompleted(int hr)
        {
            lock (_lock) { ShowPropertiesCompletedHr = hr; }
            _runner.RaiseLog("  [" + _handlerName + "] ShowPropertiesCompleted hr=" + SyncMgrApi.HrText(hr));
            _propertiesEvent.Set();
            return SyncMgrApi.S_OK;
        }

        public int PrepareForSyncCompleted(int hr)
        {
            lock (_lock) { PrepareCompletedHr = hr; }
            _runner.RaiseLog("  [" + _handlerName + "] PrepareForSyncCompleted hr=" + SyncMgrApi.HrText(hr));
            _prepareEvent.Set();
            return SyncMgrApi.S_OK;
        }

        public int SynchronizeCompleted(int hr)
        {
            lock (_lock) { SynchronizeCompletedHr = hr; }
            _runner.RaiseLog("  [" + _handlerName + "] SynchronizeCompleted hr=" + SyncMgrApi.HrText(hr));
            _syncEvent.Set();
            return SyncMgrApi.S_OK;
        }

        public int ShowErrorCompleted(int hr, uint cItems, IntPtr pItemIDs)
        {
            _runner.RaiseLog("  [" + _handlerName + "] ShowErrorCompleted hr=" + SyncMgrApi.HrText(hr) + ", items=" + cItems);
            return SyncMgrApi.S_OK;
        }

        public int EnableModeless(bool fEnable)
        {
            return SyncMgrApi.S_OK;
        }

        public int Progress(ref Guid itemId, IntPtr pSyncProgressItem)
        {
            int result = SyncMgrApi.S_OK;
            try
            {
                if (_runner.IsCancellationRequested) result = SyncMgrApi.S_SYNCMGR_CANCELALL;
                else if (_runner.IsItemCancellationRequested(itemId))
                {
                    result = _singleItemJob ? SyncMgrApi.S_SYNCMGR_CANCELALL : SyncMgrApi.S_SYNCMGR_CANCELITEM;
                }
                if (pSyncProgressItem != IntPtr.Zero)
                {
                    var native = (SYNCMGRPROGRESSITEM)Marshal.PtrToStructure(pSyncProgressItem, typeof(SYNCMGRPROGRESSITEM));
                    string statusText = null;
                    if ((native.mask & 0x1) != 0 && native.lpcStatusText != IntPtr.Zero)
                    {
                        statusText = Marshal.PtrToStringUni(native.lpcStatusText);
                    }
                    string itemName;
                    if (!_itemNames.TryGetValue(itemId, out itemName)) itemName = itemId.ToString("B");
                    _runner.UpdateProgress(_handlerName, itemName, itemId, native.mask, statusText, native.dwStatusType, native.iProgValue, native.iMaxValue);
                    _runner.UpdateItemProgress(_handlerName, itemId, SyncMgrApi.StatusTypeText(native.dwStatusType), statusText, (native.mask & 0x2) != 0, (native.mask & 0x1) != 0);
                    string key = (statusText ?? "") + "|" + native.dwStatusType.ToString();
                    bool changed;
                    lock (_lock)
                    {
                        string previous;
                        changed = !_lastStatusByItem.TryGetValue(itemId, out previous) || previous != key;
                        if (changed) _lastStatusByItem[itemId] = key;
                    }
                    if (changed)
                    {
                        var parts = new List<string>();
                        parts.Add("  [" + _handlerName + " / " + itemName + "]");
                        if ((native.mask & 0x2) != 0) parts.Add("状态=" + SyncMgrApi.StatusTypeText(native.dwStatusType));
                        if (!string.IsNullOrEmpty(statusText)) parts.Add("文本=\"" + statusText + "\"");
                        if ((native.mask & 0x4) != 0) parts.Add("进度=" + native.iProgValue);
                        if ((native.mask & 0x8) != 0) parts.Add("最大=" + native.iMaxValue);
                        _runner.RaiseLog(string.Join(" ", parts.ToArray()));
                    }
                }
            }
            catch (Exception ex)
            {
                _runner.RaiseLog("  Progress 回调异常: " + ex.Message);
            }
            return result;
        }

        public int LogError(uint dwErrorLevel, IntPtr pszErrorText, IntPtr pSyncLogError)
        {
            try
            {
                string text = pszErrorText != IntPtr.Zero ? Marshal.PtrToStringUni(pszErrorText) : "";
                string level;
                switch (dwErrorLevel)
                {
                    case 1: level = "INFORMATION"; break;
                    case 2: level = "WARNING"; break;
                    case 3: level = "ERROR"; break;
                    default: level = "0x" + dwErrorLevel.ToString("X"); break;
                }
                string extra = "";
                if (pSyncLogError != IntPtr.Zero)
                {
                    var info = (SYNCMGRLOGERRORINFO)Marshal.PtrToStructure(pSyncLogError, typeof(SYNCMGRLOGERRORINFO));
                    extra = " [mask=" + info.mask + ", errorFlags=" + info.dwSyncMgrErrorFlags + ", errorId=" + info.ErrorID.ToString("B") + ", itemId=" + info.ItemID.ToString("B") + "]";
                    if (info.ItemID != Guid.Empty) _runner.RecordItemError(_handlerName, info.ItemID, text, dwErrorLevel);
                }
                _runner.RaiseLog("  [" + _handlerName + "] 处理器日志(" + level + "): " + text + extra);
            }
            catch (Exception ex)
            {
                _runner.RaiseLog("  LogError 回调异常: " + ex.Message);
            }
            return SyncMgrApi.S_OK;
        }

        public int DeleteLogError(ref Guid errorId, uint dwReserved)
        {
            _runner.RaiseLog("  [" + _handlerName + "] DeleteLogError " + errorId.ToString("B"));
            return SyncMgrApi.S_OK;
        }

        public int EstablishConnection(IntPtr pwszConnection, uint dwReserved)
        {
            try
            {
                string connection = pwszConnection != IntPtr.Zero ? Marshal.PtrToStringUni(pwszConnection) : "";
                _runner.RaiseLog("  [" + _handlerName + "] EstablishConnection: " + connection);
            }
            catch { }
            return SyncMgrApi.S_OK;
        }
    }
}
