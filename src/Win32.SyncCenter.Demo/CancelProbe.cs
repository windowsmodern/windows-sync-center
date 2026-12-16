using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Win32.SyncCenter;

namespace Win32.SyncCenter.Demo
{
    internal static class CancelProbe
    {
        public static int Run(string outputPath, string itemFilter, int delayMs)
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
                sb.AppendLine("XpSyncCenter 取消探测报告");
                sb.AppendLine("生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  filter=" + (itemFilter ?? "") + "  delayMs=" + delayMs);
                sb.AppendLine("操作系统: " + Environment.OSVersion.VersionString + "  CLR: " + Environment.Version);
                addLog("取消探测开始，枚举处理器。");
                List<HandlerSnapshot> before = SyncDiscovery.EnumerateAll(addLog);
                sb.AppendLine();
                sb.AppendLine("== 同步前 ==");
                AppendSnapshots(sb, before);
                var jobs = new List<SyncJob>();
                foreach (HandlerSnapshot h in before)
                {
                    foreach (ItemSnapshot item in h.Items)
                    {
                        var job = new SyncJob();
                        job.Handler = h;
                        job.Items.Add(item);
                        jobs.Add(job);
                    }
                }
                Guid? targetId = null;
                string targetName = null;
                if (!string.IsNullOrEmpty(itemFilter))
                {
                    foreach (HandlerSnapshot h in before)
                    {
                        foreach (ItemSnapshot item in h.Items)
                        {
                            if (item.Name.IndexOf(itemFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                targetId = item.ItemId;
                                targetName = item.Name;
                                break;
                            }
                        }
                        if (targetId.HasValue) break;
                    }
                }
                var runner = new SyncRunner(jobs, IntPtr.Zero, 30000, 180000);
                runner.Log += addLog;
                var canceller = new Thread(delegate ()
                {
                    Thread.Sleep(delayMs);
                    if (targetId.HasValue)
                    {
                        runner.RequestCancelItem(targetId.Value);
                        addLog("已请求取消同步项: " + targetName);
                    }
                    else
                    {
                        runner.RequestCancelAll();
                        addLog("未找到过滤项，已请求取消全部同步");
                    }
                });
                canceller.IsBackground = true;
                canceller.Name = "CancelProbeTimer";
                canceller.Start();
                addLog("调用 SyncRunner.Run()。");
                runner.Run();
                addLog("SyncRunner.Run() 返回。");
                canceller.Join(2000);
                List<HandlerSnapshot> after = SyncDiscovery.EnumerateAll(addLog);
                sb.AppendLine();
                sb.AppendLine("== 同步后 ==");
                AppendSnapshots(sb, after);
                sb.AppendLine();
                sb.AppendLine("== 日志 ==");
                lock (logLock) { foreach (string line in log) sb.AppendLine(line); }
                WriteReport(fullOutput, sb);
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    sb.AppendLine();
                    sb.AppendLine("取消探测自身异常: " + ex);
                    lock (logLock) { foreach (string line in log) sb.AppendLine(line); }
                    WriteReport(Path.GetFullPath(outputPath), sb);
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
                sb.AppendLine("处理器: " + h.Name + " (" + h.ClsidText + ")  项数=" + h.Items.Count);
                foreach (ItemSnapshot item in h.Items)
                {
                    sb.AppendLine("  - " + item.Name + " | ItemID=" + item.ItemId.ToString("B") + " | LastUpdate=" + item.LastUpdateDisplay);
                }
            }
        }

        private static void WriteReport(string fullPath, StringBuilder sb)
        {
            File.WriteAllText(fullPath, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
