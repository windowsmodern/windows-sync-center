using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Win32.SyncCenter
{
    public static class ScheduledSync
    {
        public static int Run(string outputPath = null)
        {
            string startedLocal = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            string logPath = ResolveLogPath(outputPath);
            object logLock = new object();
            StringBuilder logText = new StringBuilder();
            try
            {
                Action<string> log = delegate (string message)
                {
                    string line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message;
                    lock (logLock) { logText.AppendLine(line); }
                };
                log("计划同步开始（" + SyncCenter.BackendName + "）。");
                List<HandlerSnapshot> snapshots = SyncCenter.EnumerateAll(log);
                var jobs = new List<SyncJob>();
                int totalItems = 0;
                foreach (HandlerSnapshot h in snapshots)
                {
                    if (h == null || h.Items == null || h.Items.Count == 0) continue;
                    var job = new SyncJob();
                    job.Handler = h;
                    foreach (ItemSnapshot item in h.Items)
                    {
                        job.Items.Add(item);
                        totalItems++;
                    }
                    if (job.Items.Count > 0) jobs.Add(job);
                }
                log("将同步处理器 " + jobs.Count + " 个、同步项 " + totalItems + " 个。");
                if (totalItems == 0)
                {
                    log("没有可同步的项，计划同步结束。");
                    AppendLog(logPath, logText, logLock);
                    return 0;
                }
                List<SyncRunItemResult> results = null;
                if (SyncCenter.IsModern)
                {
                    var runner = new ModernSyncRunner(jobs, IntPtr.Zero, 180000);
                    runner.Log += log;
                    runner.Run();
                    results = runner.GetResults();
                }
                else
                {
                    var runner = new SyncRunner(jobs, IntPtr.Zero, 60000, 600000);
                    runner.Log += log;
                    runner.Run();
                    results = runner.GetResults();
                }
                SyncHistorySession session = SyncHistoryBuilder.CreateFromResults(results, startedLocal, "计划任务");
                bool saved = SyncHistoryStore.Append(session);
                log("同步结果：" + (session.Summary ?? "") + "；历史保存=" + (saved ? "成功" : "失败"));
                if (results != null)
                {
                    foreach (SyncRunItemResult r in results)
                    {
                        log(r.HandlerName + " | " + r.ItemName + " | " + r.StatusType + " | " + r.StatusText + (string.IsNullOrEmpty(r.Detail) ? "" : " | " + r.Detail));
                    }
                }
                AppendLog(logPath, logText, logLock);
                return 0;
            }
            catch (Exception ex)
            {
                lock (logLock) { logText.AppendLine(DateTime.Now.ToString("HH:mm:ss.fff") + "  计划同步异常: " + ex); }
                AppendLog(logPath, logText, logLock);
                return 1;
            }
        }

        private static string ResolveLogPath(string outputPath)
        {
            if (!string.IsNullOrEmpty(outputPath)) return Path.GetFullPath(outputPath);
            string dir = Path.GetDirectoryName(SettingsStore.GetStoragePath());
            if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(dir, "scheduled-sync.log");
        }

        private static void AppendLog(string path, StringBuilder logText, object logLock)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string text;
                lock (logLock) { text = logText.ToString(); }
                File.AppendAllText(path, "==== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====" + Environment.NewLine + text + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
