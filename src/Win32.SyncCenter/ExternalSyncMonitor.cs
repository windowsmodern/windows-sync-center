using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Win32.SyncCenter
{
    public enum ExternalSyncRowState
    {
        Unknown = 0,
        Active,
        Succeeded,
        Warning,
        Error
    }

    public static class ExternalSyncStatus
    {
        public static ExternalSyncRowState Classify(string status, string detail)
        {
            string s = (status ?? "").Trim();
            string d = (detail ?? "").Trim();
            if (s.Length > 0)
            {
                if (Has(s, "失败", "错误", "出错", "无法", "failed", "fail", "error")) return ExternalSyncRowState.Error;
                if (Has(s, "警告", "warning")) return ExternalSyncRowState.Warning;
                if (Has(s, "成功", "完成", "已更新", "已同步", "跳过", "取消", "停止", "success", "succeeded", "completed", "done", "skipped", "cancel", "stopped")) return ExternalSyncRowState.Succeeded;
                if (Has(s, "正在", "同步中", "等待", "准备", "处理中", "搁置", "synchronizing", "updating", "pending", "queued", "connecting", "retrying", "paused")) return ExternalSyncRowState.Active;
            }
            if (Has(d, "警告", "warning")) return ExternalSyncRowState.Warning;
            if (s.Length == 0 && Has(d, "失败", "错误", "failed", "error")) return ExternalSyncRowState.Error;
            return ExternalSyncRowState.Active;
        }

        private static bool Has(string text, params string[] values)
        {
            if (string.IsNullOrEmpty(text) || values == null) return false;
            for (int i = 0; i < values.Length; i++)
            {
                if (!string.IsNullOrEmpty(values[i]) && text.IndexOf(values[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }
    }

    public sealed class ExternalSyncRow
    {
        public string Item = "";
        public string Status = "";
        public string Detail = "";
        public ExternalSyncRowState State = ExternalSyncRowState.Unknown;
    }

    public sealed class ExternalSyncState
    {
        public bool Found;
        public int ListControlId;
        public string WindowClass = "";
        public string DialogTitle = "";
        public string Headline = "";
        public string CurrentItemText = "";
        public string CurrentStatusText = "";
        public string SummaryText = "";
        public bool HasProgress;
        public int ProgressValue;
        public int ProgressMin;
        public int ProgressMax;
        public bool ProgressVisible;
        public bool StopEnabled;
        public List<ExternalSyncRow> Rows = new List<ExternalSyncRow>();
        public string Fingerprint = "";
        public string LogKey = "";

        public bool IsCompletion
        {
            get
            {
                if (!Found) return false;
                // 使用窗口结构判定，不依赖本地化文本：
                // 进度对话框（列表 ID 1015）出现进度条（ID 1000），同步完成后该进度条被隐藏。
                if (ListControlId == 1015 && HasProgress && !ProgressVisible && (ProgressMax > ProgressMin || Rows.Count > 0)) return true;
                return false;
            }
        }

        public string ToLogLine()
        {
            if (!Found) return "未检测到外部 SyncMgr 窗口";
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(DialogTitle)) parts.Add("窗口=" + DialogTitle);
            if (!string.IsNullOrEmpty(Headline) && Headline != DialogTitle) parts.Add("标题=" + Headline);
            if (!string.IsNullOrEmpty(CurrentItemText)) parts.Add("当前项=" + CurrentItemText);
            if (!string.IsNullOrEmpty(CurrentStatusText)) parts.Add("状态=" + CurrentStatusText);
            if (!string.IsNullOrEmpty(SummaryText)) parts.Add("汇总=" + SummaryText);
            if (HasProgress && ProgressMax > 0) parts.Add("进度=" + ProgressValue + "/" + ProgressMax);
            parts.Add("行数=" + Rows.Count);
            return string.Join("；", parts.ToArray());
        }

        public string ToDetailedText()
        {
            var sb = new StringBuilder();
            if (!Found)
            {
                sb.AppendLine("未检测到外部 SyncMgr 窗口。");
                return sb.ToString();
            }
            sb.AppendLine("窗口标题: " + DialogTitle);
            sb.AppendLine("窗口类: " + WindowClass);
            sb.AppendLine("列表框 ID: " + ListControlId);
            sb.AppendLine("Headline: " + Headline);
            sb.AppendLine("CurrentItemText: " + CurrentItemText);
            sb.AppendLine("CurrentStatusText: " + CurrentStatusText);
            sb.AppendLine("SummaryText: " + SummaryText);
            sb.AppendLine("Progress: visible=" + ProgressVisible + " value=" + ProgressValue + " min=" + ProgressMin + " max=" + ProgressMax + " stopEnabled=" + StopEnabled);
            foreach (ExternalSyncRow row in Rows)
            {
                sb.AppendLine("ROW: " + row.Item + " | " + row.Status + " | " + row.Detail);
            }
            return sb.ToString();
        }
    }

    public static class ExternalSyncMonitor
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] private static extern IntPtr SendMessageTimeoutStr(IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] private static extern IntPtr SendMessageTimeoutInt(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr addr, IntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr addr, IntPtr size, uint freeType);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr baseAddress, ref LVITEMW buffer, IntPtr size, out IntPtr written);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr baseAddress, byte[] buffer, IntPtr size, out IntPtr read);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

        [StructLayout(LayoutKind.Sequential)] private struct LVITEMW
        {
            public uint mask; public int iItem; public int iSubItem; public uint state; public uint stateMask;
            public IntPtr pszText; public int cchTextMax; public int iImage; public IntPtr lParam;
            public int iIndent; public int iGroupId; public uint cColumns; public IntPtr puColumns; public IntPtr piColFmt; public int iGroup;
        }

        private const uint WM_GETTEXT = 0x000D;
        private const uint LVM_GETITEMCOUNT = 0x1004;
        private const uint LVM_GETITEMTEXTW = 0x1073;
        private const uint LVM_GETHEADER = 0x101F;
        private const uint HDM_GETITEMCOUNT = 0x1200;
        private const uint PBM_GETPOS = 0x0408;
        private const uint PBM_GETRANGE = 0x0407;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private const uint LVIF_TEXT = 0x0001;
        private const uint PROCESS_ACCESS = 0x0010 | 0x0020 | 0x0008 | 0x0400;
        private const uint MEM_COMMIT_RESERVE = 0x1000 | 0x2000;
        private const uint PAGE_READWRITE = 0x04;
        private const uint MEM_RELEASE = 0x8000;

        private static string GetClass(IntPtr h)
        {
            var sb = new StringBuilder(256);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }

        private static string GetTitle(IntPtr h)
        {
            var sb = new StringBuilder(1024);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        private static string SafeText(IntPtr h)
        {
            try
            {
                var sb = new StringBuilder(1024);
                IntPtr res;
                SendMessageTimeoutStr(h, WM_GETTEXT, (IntPtr)sb.Capacity, sb, SMTO_ABORTIFHUNG, 300, out res);
                if (sb.Length > 0) return sb.ToString();
            }
            catch { }
            return GetTitle(h);
        }

        private static IntPtr SendIntPtr(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            IntPtr res;
            SendMessageTimeoutInt(h, msg, w, l, SMTO_ABORTIFHUNG, 500, out res);
            return res;
        }

        private static int SendInt(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            return unchecked((int)SendIntPtr(h, msg, w, l).ToInt64());
        }

        private static string ReadRemoteUnicode(IntPtr hProc, IntPtr addr, int bytes)
        {
            var buf = new byte[bytes];
            IntPtr read;
            if (!ReadProcessMemory(hProc, addr, buf, (IntPtr)buf.Length, out read)) return "";
            string s = Encoding.Unicode.GetString(buf);
            int z = s.IndexOf('\0');
            if (z >= 0) s = s.Substring(0, z);
            return s;
        }

        private static List<ExternalSyncRow> ReadListRows(IntPtr listHwnd, uint pid, int listId)
        {
            var rows = new List<ExternalSyncRow>();
            if (listHwnd == IntPtr.Zero) return rows;
            IntPtr hProc = OpenProcess(PROCESS_ACCESS, false, pid);
            if (hProc == IntPtr.Zero) return rows;
            try
            {
                int count = SendInt(listHwnd, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero);
                IntPtr header = SendIntPtr(listHwnd, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
                int cols = header != IntPtr.Zero ? SendInt(header, HDM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero) : (listId == 1015 ? 3 : 2);
                if (cols < 1) cols = 1;
                IntPtr remote = VirtualAllocEx(hProc, IntPtr.Zero, (IntPtr)8192, MEM_COMMIT_RESERVE, PAGE_READWRITE);
                if (remote == IntPtr.Zero) return rows;
                try
                {
                    int maxItems = Math.Min(count, 250);
                    for (int i = 0; i < maxItems; i++)
                    {
                        var cols2 = new List<string>();
                        for (int j = 0; j < cols && j < 8; j++)
                        {
                            var lvi = new LVITEMW();
                            lvi.mask = LVIF_TEXT; lvi.iItem = i; lvi.iSubItem = j;
                            lvi.pszText = IntPtr.Add(remote, 128); lvi.cchTextMax = 512;
                            IntPtr written;
                            WriteProcessMemory(hProc, remote, ref lvi, (IntPtr)Marshal.SizeOf(typeof(LVITEMW)), out written);
                            SendIntPtr(listHwnd, LVM_GETITEMTEXTW, (IntPtr)i, remote);
                            cols2.Add(ReadRemoteUnicode(hProc, lvi.pszText, 1024));
                        }
                        var row = new ExternalSyncRow();
                        row.Item = cols2.Count > 0 ? cols2[0] : "";
                        if (listId == 1015)
                        {
                            row.Status = cols2.Count > 1 ? cols2[1] : "";
                            row.Detail = cols2.Count > 2 ? cols2[2] : "";
                        }
                        else
                        {
                            row.Status = cols2.Count > 1 ? cols2[1] : "";
                            row.Detail = "";
                        }
                        row.State = ExternalSyncStatus.Classify(row.Status, row.Detail);
                        rows.Add(row);
                    }
                }
                finally { VirtualFreeEx(hProc, remote, IntPtr.Zero, MEM_RELEASE); }
            }
            finally { CloseHandle(hProc); }
            return rows;
        }

        private static ExternalSyncState BuildState(IntPtr top)
        {
            var state = new ExternalSyncState();
            state.Found = true;
            state.WindowClass = GetClass(top);
            state.DialogTitle = GetTitle(top);
            IntPtr progressList = IntPtr.Zero;
            IntPtr selectionList = IntPtr.Zero;
            IntPtr progressBar = IntPtr.Zero;
            bool progressVisible = false;
            bool stopEnabled = false;
            EnumChildWindows(top, delegate (IntPtr ch, IntPtr lp)
            {
                string cls = GetClass(ch);
                int id = GetDlgCtrlID(ch);
                string text = SafeText(ch);
                bool vis = IsWindowVisible(ch);
                bool en = IsWindowEnabled(ch);
                if (cls.StartsWith("SysListView32", StringComparison.OrdinalIgnoreCase))
                {
                    if (id == 1015) progressList = ch;
                    else if (id == 1) selectionList = ch;
                }
                else if (id == 1000 || cls.StartsWith("msctls_progress32", StringComparison.OrdinalIgnoreCase))
                {
                    progressBar = ch;
                    progressVisible = vis;
                }
                else if (cls.StartsWith("Button", StringComparison.OrdinalIgnoreCase))
                {
                    if (id == 1022) stopEnabled = en;
                }
                else if (cls.StartsWith("Static", StringComparison.OrdinalIgnoreCase))
                {
                    if (id == 1031) state.Headline = text;
                    else if (id == 1019) state.CurrentItemText = text;
                    else if (id == 1055) state.CurrentStatusText = text;
                    else if (id == 1020) state.SummaryText = text;
                }
                return true;
            }, IntPtr.Zero);
            state.StopEnabled = stopEnabled;
            IntPtr list = progressList != IntPtr.Zero ? progressList : selectionList;
            state.ListControlId = progressList != IntPtr.Zero ? 1015 : (selectionList != IntPtr.Zero ? 1 : 0);
            uint pid;
            GetWindowThreadProcessId(top, out pid);
            if (list != IntPtr.Zero && pid != 0) state.Rows = ReadListRows(list, pid, state.ListControlId);
            if (progressBar != IntPtr.Zero)
            {
                state.HasProgress = true;
                state.ProgressVisible = progressVisible;
                state.ProgressValue = SendInt(progressBar, PBM_GETPOS, IntPtr.Zero, IntPtr.Zero);
                int r0 = SendInt(progressBar, PBM_GETRANGE, IntPtr.Zero, IntPtr.Zero);
                int r1 = SendInt(progressBar, PBM_GETRANGE, (IntPtr)1, IntPtr.Zero);
                state.ProgressMin = Math.Min(r0, r1);
                state.ProgressMax = Math.Max(r0, r1);
            }
            var fp = new StringBuilder();
            fp.Append(state.DialogTitle).Append('|').Append(state.Headline).Append('|').Append(state.CurrentItemText).Append('|').Append(state.CurrentStatusText).Append('|').Append(state.SummaryText).Append('|').Append(state.ProgressVisible).Append('|').Append(state.ProgressValue).Append('|').Append(state.ProgressMin).Append('|').Append(state.ProgressMax).Append('|').Append(state.StopEnabled);
            foreach (ExternalSyncRow r in state.Rows)
            {
                fp.Append('\u001E').Append(r.Item).Append('\u001F').Append(r.Status).Append('\u001F').Append(r.Detail);
            }
            state.Fingerprint = fp.ToString();
            var lk = new StringBuilder();
            lk.Append(state.DialogTitle).Append('|').Append(state.Headline).Append('|').Append(state.CurrentItemText).Append('|').Append(state.CurrentStatusText).Append('|').Append(state.SummaryText);
            foreach (ExternalSyncRow r in state.Rows)
            {
                lk.Append('\u001E').Append(r.Item).Append('\u001F').Append(r.Status).Append('\u001F').Append(r.Detail);
            }
            state.LogKey = lk.ToString();
            return state;
        }

        public static ExternalSyncState Poll()
        {
            ExternalSyncState best = null;
            int bestPriority = -1;
            EnumWindows(delegate (IntPtr h, IntPtr lp)
            {
                try
                {
                    if (!IsWindowVisible(h)) return true;
                    if (GetClass(h) != "SyncMgr_HwndDialog") return true;
                    ExternalSyncState s = BuildState(h);
                    int pr = s.ListControlId == 1015 ? 2 : (s.ListControlId == 1 ? 1 : 0);
                    if (pr > bestPriority) { bestPriority = pr; best = s; }
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            if (best == null)
            {
                var none = new ExternalSyncState();
                none.Found = false;
                none.Fingerprint = "none";
                none.LogKey = "none";
                return none;
            }
            return best;
        }
    }
}
