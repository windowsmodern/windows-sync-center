using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Win32.SyncCenter
{
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class ModernSyncCallback : ISyncMgrSyncResult
    {
        private readonly ManualResetEvent _done = new ManualResetEvent(false);
        private readonly string _handlerName;
        private readonly Action<string> _log;
        public int Status;
        public uint Errors;
        public uint Conflicts;

        public ModernSyncCallback(string handlerName, Action<string> log)
        {
            _handlerName = handlerName;
            _log = log;
        }

        public int Result(int nStatus, uint cError, uint cConflicts)
        {
            Status = nStatus;
            Errors = cError;
            Conflicts = cConflicts;
            ModernSyncCenter.SafeLog(_log, "[" + _handlerName + "] Sync Center Result: " + ModernSyncCenter.StatusText(nStatus) + " errors=" + cError + " conflicts=" + cConflicts);
            _done.Set();
            return ModernSyncConstants.S_OK;
        }

        public bool Wait(int timeoutMs)
        {
            int start = Environment.TickCount;
            while (true)
            {
                if (_done.WaitOne(10)) return true;
                MessagePump.Pump();
                if (timeoutMs >= 0 && unchecked(Environment.TickCount - start) >= timeoutMs)
                {
                    return _done.WaitOne(0);
                }
            }
        }
    }

    public sealed class ModernSyncRunner
    {
        private sealed class HandlerGroup
        {
            public HandlerSnapshot Handler;
            public List<ItemSnapshot> Items = new List<ItemSnapshot>();
            public bool HandlerLevel;
        }

        private readonly List<SyncJob> _jobs;
        private readonly IntPtr _ownerHwnd;
        private readonly int _timeoutMs;
        private readonly object _lock = new object();
        private readonly List<SyncRunItemResult> _results = new List<SyncRunItemResult>();
        private readonly HashSet<string> _cancelGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _cancelItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private volatile bool _cancelAll;
        public event Action<string> Log;

        public ModernSyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd)
            : this(jobs, ownerHwnd, 30 * 60 * 1000)
        {
        }

        public ModernSyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd, int timeoutMs)
        {
            _jobs = jobs ?? new List<SyncJob>();
            _ownerHwnd = ownerHwnd;
            _timeoutMs = timeoutMs;
            foreach (SyncJob job in _jobs)
            {
                foreach (ItemSnapshot item in job.Items)
                {
                    var r = new SyncRunItemResult();
                    r.HandlerName = job.Handler.Name;
                    r.ItemId = Guid.Empty;
                    r.ItemIdText = item.Key;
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

        public void RequestCancelHandler(string handlerKey)
        {
            lock (_lock) { _cancelGroups.Add(handlerKey ?? ""); }
        }

        public void RequestCancelItem(string handlerKey, string itemKey)
        {
            lock (_lock) { _cancelItems.Add((handlerKey ?? "") + "|" + (itemKey ?? "")); }
        }

        private bool IsItemCancelled(string handlerKey, string itemKey)
        {
            if (_cancelAll) return true;
            lock (_lock)
            {
                if (_cancelGroups.Contains(handlerKey ?? "")) return true;
                return _cancelItems.Contains((handlerKey ?? "") + "|" + (itemKey ?? ""));
            }
        }

        public List<SyncRunItemResult> GetResults()
        {
            lock (_lock)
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

        private void RaiseLog(string message)
        {
            Action<string> handler = Log;
            if (handler == null) return;
            try { handler(message); } catch { }
        }

        private void MarkResult(string handlerName, string itemKey, string statusType, string statusText, bool terminal, string detail)
        {
            MarkResult(handlerName, itemKey, statusType, statusText, terminal, detail, SyncSeverity.None, 0, 0);
        }

        private void MarkResult(string handlerName, string itemKey, string statusType, string statusText, bool terminal, string detail, SyncSeverity severityHint, int errorCount, int conflictCount)
        {
            lock (_lock)
            {
                foreach (SyncRunItemResult r in _results)
                {
                    if (r.ItemIdText == itemKey && string.Equals(r.HandlerName, handlerName, StringComparison.Ordinal))
                    {
                        if (r.IsTerminal) continue;
                        r.StatusType = statusType;
                        r.StatusText = statusText ?? "";
                        r.Status = SyncStatus.Parse(statusType);
                        r.Severity = SyncStatus.Max(SyncStatus.SeverityOf(r.Status), severityHint);
                        r.ErrorCount = errorCount;
                        r.ConflictCount = conflictCount;
                        if (!string.IsNullOrEmpty(detail))
                        {
                            if (!string.IsNullOrEmpty(r.Detail)) r.Detail += " | ";
                            r.Detail += detail;
                        }
                        r.IsTerminal = terminal;
                        break;
                    }
                }
            }
        }

        private void MarkGroupFailed(HandlerGroup group, string reason)
        {
            foreach (ItemSnapshot item in group.Items)
            {
                MarkResult(group.Handler.Name, item.Key, "FAILED", reason, true, reason);
            }
        }

        private void MarkAllPendingFailed(string reason)
        {
            lock (_lock)
            {
                foreach (SyncRunItemResult r in _results)
                {
                    if (r.IsTerminal) continue;
                    r.StatusType = "FAILED";
                    r.Status = SyncRunStatus.Failed;
                    r.Severity = SyncSeverity.Error;
                    r.StatusText = reason;
                    r.Detail = reason;
                    r.IsTerminal = true;
                }
            }
        }

        private List<HandlerGroup> BuildGroups()
        {
            var groups = new List<HandlerGroup>();
            var map = new Dictionary<string, HandlerGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (SyncJob job in _jobs)
            {
                string key = job.Handler.HandlerKey;
                HandlerGroup g;
                if (!map.TryGetValue(key, out g))
                {
                    g = new HandlerGroup();
                    g.Handler = job.Handler;
                    g.HandlerLevel = true;
                    map[key] = g;
                    groups.Add(g);
                }
                foreach (ItemSnapshot it in job.Items)
                {
                    g.Items.Add(it);
                    if (!it.IsHandlerLevel) g.HandlerLevel = false;
                }
            }
            return groups;
        }

        public void Run()
        {
            ISyncMgrControl control = null;
            try
            {
                int hrCreate;
                control = ModernSyncCenter.CreateControl(out hrCreate);
                if (control == null)
                {
                    string reason = "创建 ISyncMgrControl 失败: " + ModernSyncCenter.HrText(hrCreate);
                    RaiseLog(reason);
                    MarkAllPendingFailed(reason);
                    return;
                }
                RaiseLog("已创建 ISyncMgrControl。");

                foreach (HandlerGroup group in BuildGroups())
                {
                    string handlerName = group.Handler.Name;
                    string handlerId = group.Handler.HandlerId;
                    if (string.IsNullOrEmpty(handlerId))
                    {
                        RaiseLog("跳过处理器 " + handlerName + "：缺少 HandlerID");
                        MarkGroupFailed(group, "缺少 HandlerID");
                        continue;
                    }
                    if (_cancelAll)
                    {
                        RaiseLog("已请求停止：跳过处理器 " + handlerName);
                        foreach (ItemSnapshot it in group.Items) MarkResult(handlerName, it.Key, "SKIPPED", "已请求停止", true, "");
                        continue;
                    }
                    var activeItems = new List<ItemSnapshot>();
                    foreach (ItemSnapshot item in group.Items)
                    {
                        if (IsItemCancelled(group.Handler.HandlerKey, item.Key))
                        {
                            MarkResult(handlerName, item.Key, "SKIPPED", "已请求停止", true, "");
                        }
                        else
                        {
                            activeItems.Add(item);
                        }
                    }
                    if (activeItems.Count == 0)
                    {
                        RaiseLog("跳过处理器 " + handlerName + "：所有同步项已取消");
                        continue;
                    }
                    var callback = new ModernSyncCallback(handlerName, RaiseLog);
                    int hr;
                    if (group.HandlerLevel)
                    {
                        hr = control.StartHandlerSync(handlerId, _ownerHwnd, IntPtr.Zero, 0, callback);
                        RaiseLog("ISyncMgrControl.StartHandlerSync(" + handlerId + ") -> " + ModernSyncCenter.HrText(hr));
                    }
                    else
                    {
                        string[] itemIds = new string[activeItems.Count];
                        for (int i = 0; i < activeItems.Count; i++) itemIds[i] = activeItems[i].Key;
                        hr = control.StartItemSync(handlerId, itemIds, (uint)itemIds.Length, _ownerHwnd, IntPtr.Zero, 0, callback);
                        RaiseLog("ISyncMgrControl.StartItemSync(" + handlerId + ", " + itemIds.Length + " 项) -> " + ModernSyncCenter.HrText(hr));
                    }
                    if (hr < 0)
                    {
                        string reason = "StartItemSync 失败: " + ModernSyncCenter.HrText(hr);
                        foreach (ItemSnapshot item in activeItems) MarkResult(handlerName, item.Key, "FAILED", reason, true, reason);
                        continue;
                    }
                    bool completed = false;
                    bool stopRequested = false;
                    int start = Environment.TickCount;
                    while (!completed)
                    {
                        if (!stopRequested)
                        {
                            if (_cancelAll)
                            {
                                stopRequested = true;
                                int shr = control.StopHandlerSync(handlerId);
                                RaiseLog("ISyncMgrControl.StopHandlerSync(" + handlerId + ") -> " + ModernSyncCenter.HrText(shr));
                            }
                            else
                            {
                                var cancelIds = new List<string>();
                                foreach (ItemSnapshot item in activeItems)
                                {
                                    if (IsItemCancelled(group.Handler.HandlerKey, item.Key)) cancelIds.Add(item.Key);
                                }
                                if (cancelIds.Count > 0)
                                {
                                    stopRequested = true;
                                    if (group.HandlerLevel)
                                    {
                                        int shr = control.StopHandlerSync(handlerId);
                                        RaiseLog("ISyncMgrControl.StopHandlerSync(" + handlerId + ") -> " + ModernSyncCenter.HrText(shr));
                                    }
                                    else
                                    {
                                        int shr = control.StopItemSync(handlerId, cancelIds.ToArray(), (uint)cancelIds.Count);
                                        RaiseLog("ISyncMgrControl.StopItemSync(" + handlerId + ", " + cancelIds.Count + " 项) -> " + ModernSyncCenter.HrText(shr));
                                    }
                                }
                            }
                        }
                        if (callback.Wait(250))
                        {
                            completed = true;
                            break;
                        }
                        if (_timeoutMs >= 0 && unchecked(Environment.TickCount - start) >= _timeoutMs)
                        {
                            RaiseLog("等待 Sync Center 完成超时: " + handlerName);
                            break;
                        }
                    }
                    if (completed)
                    {
                        string statusType = ModernSyncCenter.StatusTypeText(callback.Status);
                        string statusText = ModernSyncCenter.StatusText(callback.Status);
                        string detail = "错误数=" + callback.Errors + "，冲突数=" + callback.Conflicts;
                        SyncSeverity severityHint = SyncSeverity.None;
                        if (callback.Errors > 0) severityHint = SyncSeverity.Error;
                        else if (callback.Conflicts > 0) severityHint = SyncSeverity.Warning;
                        foreach (ItemSnapshot item in activeItems)
                        {
                            MarkResult(handlerName, item.Key, statusType, statusText, true, detail, severityHint, unchecked((int)callback.Errors), unchecked((int)callback.Conflicts));
                        }
                    }
                    else
                    {
                        foreach (ItemSnapshot item in activeItems)
                        {
                            MarkResult(handlerName, item.Key, "UNKNOWN", "等待 Sync Center 结果超时", true, "timeout");
                        }
                    }
                    GC.KeepAlive(callback);
                }
            }
            catch (Exception ex)
            {
                string reason = ex.GetType().Name + ": " + ex.Message;
                RaiseLog("现代同步线程异常: " + reason);
                MarkAllPendingFailed(reason);
            }
            finally
            {
                ModernSyncCenter.SafeRelease(control);
            }
        }
    }
}
