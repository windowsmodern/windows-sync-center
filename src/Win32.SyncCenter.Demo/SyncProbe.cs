using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Win32.SyncCenter;

namespace Win32.SyncCenter.Demo
{
    internal static class SyncProbe
    {
        public static int Run(string outputPath, string itemFilter = null)
        {
            var sb = new StringBuilder();
            var log = new List<string>();
            var logLock = new object();
            StreamWriter liveWriter = null;
            try
            {
                string fullOutput = Path.GetFullPath(outputPath);
                string outDir = Path.GetDirectoryName(fullOutput);
                if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
                try
                {
                    liveWriter = new StreamWriter(fullOutput + ".live.log", false, new UTF8Encoding(false));
                    liveWriter.AutoFlush = true;
                }
                catch { liveWriter = null; }
                StreamWriter live = liveWriter;
                Action<string> addLog = delegate (string m)
                {
                    string line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + m;
                    lock (logLock)
                    {
                        log.Add(line);
                        if (live != null) { try { live.WriteLine(line); } catch { } }
                    }
                };
                sb.AppendLine("XpSyncCenter 同步探测报告 (" + SyncCenter.BackendName + ")");
                sb.AppendLine("生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("操作系统: " + SyncCenter.GetOsVersionText());
                sb.AppendLine("CLR: " + Environment.Version + "  进程位数: " + (IntPtr.Size * 8) + "  用户: " + Environment.UserName);
                sb.AppendLine("itemFilter: " + (itemFilter ?? ""));
                sb.AppendLine();

                addLog("同步探测开始，枚举处理器。");
                List<HandlerSnapshot> before = SyncCenter.EnumerateAll(addLog);
                sb.AppendLine("== 同步前 ==");
                AppendSnapshots(sb, before);

                var jobs = new List<SyncJob>();
                int totalItems = 0;
                foreach (HandlerSnapshot h in before)
                {
                    if (h.Items.Count == 0) continue;
                    var job = new SyncJob();
                    job.Handler = h;
                    foreach (ItemSnapshot item in h.Items)
                    {
                        if (string.IsNullOrEmpty(itemFilter) || item.Name.IndexOf(itemFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            job.Items.Add(item);
                        }
                    }
                    if (job.Items.Count == 0) continue;
                    jobs.Add(job);
                    totalItems += job.Items.Count;
                }
                sb.AppendLine();
                sb.AppendLine("将同步处理器 " + jobs.Count + " 个，同步项 " + totalItems + " 个（itemFilter=" + (itemFilter ?? "") + "）。");

                List<SyncRunItemResult> results = null;
                if (SyncCenter.IsModern)
                {
                    var runner = new ModernSyncRunner(jobs, IntPtr.Zero, 180000);
                    runner.Log += addLog;
                    addLog("调用 ModernSyncRunner.Run()。");
                    runner.Run();
                    results = runner.GetResults();
                    addLog("ModernSyncRunner.Run() 返回。");
                }
                else
                {
                    var runner = new SyncRunner(jobs, IntPtr.Zero, 30000, 180000);
                    runner.Log += addLog;
                    addLog("调用 SyncRunner.Run()。");
                    runner.Run();
                    results = runner.GetResults();
                    addLog("SyncRunner.Run() 返回。");
                }
                if (results != null)
                {
                    sb.AppendLine();
                    sb.AppendLine("== 同步结果 ==");
                    foreach (SyncRunItemResult r in results)
                    {
                        sb.AppendLine(r.HandlerName + " | " + r.ItemName + " | " + r.StatusType + " | " + r.StatusText + (string.IsNullOrEmpty(r.Detail) ? "" : " | " + r.Detail));
                    }
                }

                List<HandlerSnapshot> after = SyncCenter.EnumerateAll(addLog);
                sb.AppendLine();
                sb.AppendLine("== 同步后 ==");
                AppendSnapshots(sb, after);

                sb.AppendLine();
                sb.AppendLine("== 同步过程日志 ==");
                lock (logLock) { foreach (string line in log) sb.AppendLine(line); }

                WriteReport(outputPath, sb);
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    sb.AppendLine();
                    sb.AppendLine("同步探测自身异常: " + ex);
                    sb.AppendLine();
                    sb.AppendLine("== 日志 ==");
                    lock (logLock) { foreach (string line in log) sb.AppendLine(line); }
                    WriteReport(outputPath, sb);
                }
                catch { }
                return 1;
            }
            finally
            {
                if (liveWriter != null) { try { liveWriter.Close(); } catch { } }
            }
        }

        private static void AppendSnapshots(StringBuilder sb, List<HandlerSnapshot> snapshots)
        {
            foreach (HandlerSnapshot h in snapshots)
            {
                sb.AppendLine("处理器: " + h.Name + " (" + h.ClsidText + ")  项数=" + h.Items.Count + (h.IsModern ? "  后端=" + h.BackendName : "  Init=" + h.InitFlagsText));
                if (h.IsModern)
                {
                    sb.AppendLine("  类型: " + (h.TypeLabel ?? "") + "  激活: " + BoolText(h.Active) + "  启用: " + BoolText(h.Enabled) + "  连接: " + BoolText(h.Connected));
                    sb.AppendLine("  上次同步: " + (string.IsNullOrEmpty(h.LastSyncDisplay) ? "(未提供)" : h.LastSyncDisplay));
                }
                if (!string.IsNullOrEmpty(h.Error)) sb.AppendLine("  错误: " + h.Error);
                foreach (ItemSnapshot item in h.Items)
                {
                    sb.AppendLine("  - " + item.Name);
                    sb.AppendLine("      ItemID=" + item.DisplayId + "  State=" + item.StateText);
                    if (item.IsModern)
                    {
                        sb.AppendLine("      TypeLabel=" + (item.TypeLabel ?? "") + "  Enabled=" + BoolText(item.Enabled) + "  Connected=" + BoolText(item.Connected));
                        sb.AppendLine("      Comment=" + (item.Comment ?? ""));
                    }
                    else
                    {
                        sb.AppendLine("      Flags=" + item.FlagsText);
                    }
                    sb.AppendLine("      LastUpdate=" + item.LastUpdateDisplay + "  (flag=" + item.HasLastUpdateFlag + ", FILETIME=" + item.LastUpdateFileTime + ")");
                }
            }
        }

        private static string BoolText(bool? value)
        {
            if (!value.HasValue) return "未知";
            return value.Value ? "是" : "否";
        }

        private static void WriteReport(string outputPath, StringBuilder sb)
        {
            string fullPath = Path.GetFullPath(outputPath);
            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(fullPath, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
