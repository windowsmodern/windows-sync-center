using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Win32.SyncCenter
{
    public static class TaskSchedulerHelper
    {
        public const string ScheduledTaskName = "XpSyncCenter Scheduled Sync";
        public const string ScheduledSyncArgument = "--scheduled-sync";

        public static bool Apply(bool enabled, int minutes, string password, out string message)
        {
            try
            {
                if (!enabled)
                {
                    string ignored;
                    int delExit = RunSchTasks("/Delete /TN " + QuoteArg(ScheduledTaskName) + " /F", out ignored);
                    message = delExit == 0 ? "已删除系统计划同步任务。" : "未找到系统计划同步任务，或删除失败。";
                    return true;
                }
                if (minutes < 1) minutes = 1;
                if (minutes > 1439) minutes = 1439;
                if (string.IsNullOrEmpty(password))
                {
                    message = "启用系统计划同步需要填写 Windows 登录密码。";
                    return false;
                }
                string exePath;
                try { exePath = System.Reflection.Assembly.GetEntryAssembly().Location; }
                catch { exePath = Process.GetCurrentProcess().MainModule.FileName; }
                if (string.IsNullOrEmpty(exePath)) exePath = Process.GetCurrentProcess().MainModule.FileName;
                string user = Environment.UserDomainName + "\\" + Environment.UserName;
                string taskRun = "\"" + exePath + "\" " + ScheduledSyncArgument;
                string ignored2;
                RunSchTasks("/Delete /TN " + QuoteArg(ScheduledTaskName) + " /F", out ignored2);
                string args = "/Create /TN " + QuoteArg(ScheduledTaskName)
                    + " /TR " + QuoteArg(taskRun)
                    + " /SC MINUTE /MO " + minutes
                    + " /RU " + QuoteArg(user)
                    + " /RP " + QuoteArg(password);
                string output;
                int exit = RunSchTasks(args, out output);
                if (exit != 0)
                {
                    message = "创建系统计划同步任务失败（退出码 " + exit + "）：" + CleanOutput(output);
                    return false;
                }
                message = "已创建系统计划任务，每 " + minutes + " 分钟运行一次，程序关闭后仍会执行。";
                return true;
            }
            catch (Exception ex)
            {
                message = "计划任务操作失败：" + ex.Message;
                return false;
            }
        }

        private static string QuoteArg(string arg)
        {
            if (arg == null) arg = "";
            if (arg.Length > 0 && arg.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0) return arg;
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') backslashes++;
                else if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                }
                else
                {
                    if (backslashes > 0) { sb.Append('\\', backslashes); backslashes = 0; }
                    sb.Append(c);
                }
            }
            if (backslashes > 0) sb.Append('\\', backslashes * 2);
            sb.Append('"');
            return sb.ToString();
        }

        private static int RunSchTasks(string arguments, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
            psi.Arguments = arguments;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                output = stdout + stderr;
                return p.ExitCode;
            }
        }

        private static string CleanOutput(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length > 300) s = s.Substring(0, 300);
            return s;
        }
    }
}
