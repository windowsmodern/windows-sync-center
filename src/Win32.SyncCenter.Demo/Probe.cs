using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Win32.SyncCenter;

namespace Win32.SyncCenter.Demo
{
    internal static class Probe
    {
        public static int Run(string outputPath)
        {
            var sb = new StringBuilder();
            var log = new List<string>();
            try
            {
                sb.AppendLine("XpSyncCenter 探测报告 (" + SyncCenter.BackendName + ")");
                sb.AppendLine("生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("操作系统: " + SyncCenter.GetOsVersionText() + "  ServicePack: " + Environment.OSVersion.ServicePack);
                sb.AppendLine("CLR: " + Environment.Version);
                sb.AppendLine("进程位数: " + (IntPtr.Size * 8) + ", 用户: " + Environment.UserName);
                sb.AppendLine("可执行文件: " + typeof(Probe).Assembly.Location);
                sb.AppendLine();

                Action<string> logAction = delegate (string m)
                {
                    log.Add(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + m);
                };

                if (SyncCenter.IsModern)
                {
                    sb.AppendLine("== 现代 Sync Center 处理器枚举 (ISyncMgrHandler) ==");
                    List<HandlerSnapshot> modernHandlers = SyncCenter.EnumerateAll(logAction);
                    sb.AppendLine("发现的处理器数量: " + modernHandlers.Count);
                    foreach (HandlerSnapshot h in modernHandlers)
                    {
                        sb.AppendLine();
                        sb.AppendLine("### " + h.Name + "  HandlerID=" + (h.HandlerId ?? "(无)"));
                        sb.AppendLine("  后端: " + (h.BackendName ?? SyncCenter.BackendName));
                        sb.AppendLine("  类型: " + (h.TypeLabel ?? ""));
                        sb.AppendLine("  注释: " + (h.Comment ?? ""));
                        sb.AppendLine("  激活: " + BoolText(h.Active) + "  启用: " + BoolText(h.Enabled) + "  连接: " + BoolText(h.Connected));
                        sb.AppendLine("  上次同步: " + (string.IsNullOrEmpty(h.LastSyncDisplay) ? "(未提供)" : h.LastSyncDisplay));
                        sb.AppendLine("  能力: 0x" + h.Capabilities.ToString("X") + "  策略: 0x" + h.Policies.ToString("X"));
                        sb.AppendLine("  同步项数量: " + h.Items.Count);
                        if (!string.IsNullOrEmpty(h.Error)) sb.AppendLine("  错误: " + h.Error);
                        int index = 0;
                        foreach (ItemSnapshot item in h.Items)
                        {
                            sb.AppendLine("    [" + (index++) + "] " + item.Name);
                            sb.AppendLine("       ItemID: " + item.DisplayId);
                            sb.AppendLine("       TypeLabel: " + (item.TypeLabel ?? ""));
                            sb.AppendLine("       Comment: " + (item.Comment ?? ""));
                            sb.AppendLine("       Enabled: " + BoolText(item.Enabled) + "  Connected: " + BoolText(item.Connected));
                            sb.AppendLine("       LastUpdate: " + item.LastUpdateDisplay + " (flag=" + item.HasLastUpdateFlag + ", FILETIME=" + item.LastUpdateFileTime + ")");
                            sb.AppendLine("       Capabilities: 0x" + item.Capabilities.ToString("X") + "  Policies: 0x" + item.Policies.ToString("X"));
                        }
                        sb.AppendLine("  调用记录:");
                        foreach (string msg in h.Messages) sb.AppendLine("    " + msg);
                    }
                }
                else
                {
                    List<HandlerRegistration> regs = SyncDiscovery.ReadHandlerRegistrations(logAction);
                    sb.AppendLine("== 注册表 Handlers 汇总 ==");
                    sb.AppendLine("HKLM\\" + SyncDiscovery.HklmHandlersPath);
                    sb.AppendLine("HKCU\\" + SyncDiscovery.HkcuHandlersPath);
                    sb.AppendLine("发现的处理器数量: " + regs.Count);
                    foreach (HandlerRegistration reg in regs)
                    {
                        sb.AppendLine();
                        sb.AppendLine("处理器 CLSID: " + reg.Clsid.ToString("B"));
                        sb.AppendLine("  注册位置: " + reg.Hive + "\\...\\" + reg.SubKeyName);
                        sb.AppendLine("  注册默认值: " + (reg.DefaultName ?? "(无)"));
                        sb.AppendLine("  DefaultIcon: " + (reg.DefaultIcon ?? "(无)"));
                        sb.AppendLine("  RegistrationFlags: " + (reg.RegistrationFlags.HasValue ? "0x" + reg.RegistrationFlags.Value.ToString("X") : "(无)"));
                    }
                    sb.AppendLine();
                    sb.AppendLine("== 各处理器在各 Initialize 标志下的枚举结果 ==");
                    foreach (HandlerRegistration reg in regs)
                    {
                        sb.AppendLine();
                        sb.AppendLine("### " + reg.Clsid.ToString("B") + " (" + (reg.DefaultName ?? "?") + ")");
                        foreach (uint flags in SyncDiscovery.ProbeInitFlags)
                        {
                            HandlerSnapshot snap = SyncDiscovery.EnumerateHandlerOnce(reg, flags, logAction);
                            sb.AppendLine();
                            sb.AppendLine("-- Initialize " + SyncMgrApi.InitFlagsText(flags) + " --");
                            sb.AppendLine("  CoCreateInstance: " + SyncMgrApi.HrText(snap.CoCreateHr) + (snap.CoCreateOk ? " (OK)" : " (失败)"));
                            if (snap.CoCreateOk)
                            {
                                sb.AppendLine("  GetHandlerInfo: " + SyncMgrApi.HrText(snap.GetHandlerInfoHr));
                                sb.AppendLine("  COM 处理器名: " + (string.IsNullOrEmpty(snap.ComHandlerName) ? "(空)" : snap.ComHandlerName));
                                sb.AppendLine("  处理器标志: " + SyncMgrApi.HandlerFlagsText(snap.HandlerFlags));
                                sb.AppendLine("  Initialize: " + SyncMgrApi.HrText(snap.InitHr) + (snap.InitializeOk ? " (OK)" : ""));
                                sb.AppendLine("  EnumSyncMgrItems: " + SyncMgrApi.HrText(snap.EnumHr) + (snap.EnumOk ? " (OK)" : ""));
                            }
                            if (!string.IsNullOrEmpty(snap.Error)) sb.AppendLine("  错误: " + snap.Error);
                            sb.AppendLine("  同步项数量: " + snap.Items.Count);
                            int index = 0;
                            foreach (ItemSnapshot item in snap.Items)
                            {
                                sb.AppendLine("    [" + (index++) + "] " + item.Name);
                                sb.AppendLine("       ItemID: " + item.ItemId.ToString("B"));
                                sb.AppendLine("       Flags: " + item.FlagsText);
                                sb.AppendLine("       State: " + item.StateText);
                                sb.AppendLine("       LastUpdate: " + item.LastUpdateDisplay + " (flag=" + item.HasLastUpdateFlag + ", FILETIME=" + item.LastUpdateFileTime + ")");
                                if (item.LastUpdateUtc.HasValue)
                                {
                                    sb.AppendLine("       LastUpdate UTC: " + item.LastUpdateUtc.Value.ToString("yyyy-MM-dd HH:mm:ss"));
                                }
                                sb.AppendLine("       Icon: " + (item.Icon != null ? "有" : "无"));
                            }
                            sb.AppendLine("  调用记录:");
                            foreach (string msg in snap.Messages) sb.AppendLine("    " + msg);
                        }
                    }
                }

                sb.AppendLine();
                sb.AppendLine("== 日志 ==");
                foreach (string line in log) sb.AppendLine(line);

                WriteReport(outputPath, sb);
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    sb.AppendLine();
                    sb.AppendLine("探测自身异常: " + ex);
                    sb.AppendLine();
                    sb.AppendLine("== 日志 ==");
                    lock (log) { foreach (string line in log) sb.AppendLine(line); }
                    WriteReport(outputPath, sb);
                }
                catch { }
                return 1;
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
