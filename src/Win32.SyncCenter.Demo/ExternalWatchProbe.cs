using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Win32.SyncCenter;

namespace Win32.SyncCenter.Demo
{
    internal static class ExternalWatchProbe
    {
        public static int Run(string outputPath, int durationMs)
        {
            var sb = new StringBuilder();
            sb.AppendLine("External SyncMgr UI watch starting " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Stopwatch sw = Stopwatch.StartNew();
            string lastFp = null;
            try
            {
                while (sw.ElapsedMilliseconds < durationMs)
                {
                    ExternalSyncState state = null;
                    try { state = ExternalSyncMonitor.Poll(); }
                    catch (Exception ex) { sb.AppendLine("ERROR " + ex.GetType().Name + ": " + ex.Message); Thread.Sleep(200); continue; }
                    if (state.Fingerprint != lastFp)
                    {
                        lastFp = state.Fingerprint;
                        sb.AppendLine();
                        sb.AppendLine("--- " + DateTime.Now.ToString("HH:mm:ss.fff") + " ---");
                        sb.AppendLine(state.ToDetailedText());
                    }
                    Thread.Sleep(50);
                }
            }
            catch (Exception ex) { sb.AppendLine("FATAL " + ex); }
            try
            {
                string fullPath = Path.GetFullPath(outputPath);
                string dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(fullPath, sb.ToString(), new UTF8Encoding(true));
                return 0;
            }
            catch { return 1; }
        }
    }
}
