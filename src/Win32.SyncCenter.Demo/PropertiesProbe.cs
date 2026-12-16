using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Win32.SyncCenter;

namespace Win32.SyncCenter.Demo
{
    internal static class PropertiesProbe
    {
        public static int Run(string outputPath, string itemFilter)
        {
            var sb = new StringBuilder();
            var log = new List<string>();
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
                    log.Add(line);
                    if (live != null) { try { live.WriteLine(line); } catch { } }
                };
                sb.AppendLine("XpSyncCenter 属性对话框探测报告");
                sb.AppendLine("生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  filter=" + (itemFilter ?? ""));
                List<HandlerSnapshot> snaps = SyncDiscovery.EnumerateAll(addLog);
                HandlerSnapshot owner = null;
                ItemSnapshot target = null;
                foreach (HandlerSnapshot h in snaps)
                {
                    foreach (ItemSnapshot item in h.Items)
                    {
                        if (string.IsNullOrEmpty(itemFilter) || item.Name.IndexOf(itemFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            owner = h; target = item; break;
                        }
                    }
                    if (target != null) break;
                }
                if (target == null)
                {
                    addLog("未找到匹配的同步项。");
                }
                else
                {
                    addLog("调用 PropertiesRunner.Show: " + target.Name);
                    PropertiesRunner.Show(owner.Clsid, owner.Name, target.ItemId, target.Name, IntPtr.Zero, addLog);
                    addLog("PropertiesRunner.Show 返回。");
                }
                sb.AppendLine();
                sb.AppendLine("== 日志 ==");
                foreach (string line in log) sb.AppendLine(line);
                File.WriteAllText(fullOutput, sb.ToString(), new UTF8Encoding(true));
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    sb.AppendLine();
                    sb.AppendLine("属性探测异常: " + ex);
                    foreach (string line in log) sb.AppendLine(line);
                    File.WriteAllText(Path.GetFullPath(outputPath), sb.ToString(), new UTF8Encoding(true));
                }
                catch { }
                return 1;
            }
            finally
            {
                if (liveWriter != null) { try { liveWriter.Close(); } catch { } }
            }
        }
    }
}
