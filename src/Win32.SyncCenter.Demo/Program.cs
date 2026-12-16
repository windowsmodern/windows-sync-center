using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Win32.SyncCenter;

namespace Win32.SyncCenter.Demo
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Any(a => string.Equals(a, "--scheduled-sync", StringComparison.OrdinalIgnoreCase)))
            {
                string[] positional = args.Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
                return ScheduledSync.Run(positional.Length > 0 ? positional[0] : null);
            }

            if (args.Any(a => string.Equals(a, "--cancel-probe", StringComparison.OrdinalIgnoreCase)))
            {
                string[] positional = args.Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
                string cancelOutput = positional.Length > 0 ? positional[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "XpSyncCenter-cancel-probe.txt");
                string filter = positional.Length > 1 ? positional[1] : "";
                int delay = 300;
                if (positional.Length > 2)
                {
                    int parsed;
                    if (int.TryParse(positional[2], out parsed) && parsed >= 0) delay = parsed;
                }
                return CancelProbe.Run(cancelOutput, filter, delay);
            }

            if (args.Any(a => string.Equals(a, "--props-probe", StringComparison.OrdinalIgnoreCase)))
            {
                string[] positional = args.Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
                string propsOutput = positional.Length > 0 ? positional[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "XpSyncCenter-props-probe.txt");
                string filter = positional.Length > 1 ? positional[1] : "";
                return PropertiesProbe.Run(propsOutput, filter);
            }

            if (args.Any(a => string.Equals(a, "--watch-external", StringComparison.OrdinalIgnoreCase)))
            {
                string[] positional = args.Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
                string watchOutput = positional.Length > 0 ? positional[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "XpSyncCenter-external.txt");
                int duration = 15000;
                if (positional.Length > 1)
                {
                    int parsed;
                    if (int.TryParse(positional[1], out parsed) && parsed > 0) duration = parsed;
                }
                return ExternalWatchProbe.Run(watchOutput, duration);
            }

            if (args.Any(a => string.Equals(a, "--sync-probe", StringComparison.OrdinalIgnoreCase)))
            {
                string[] positional = args.Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
                string syncOutput = positional.Length > 0 ? positional[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "XpSyncCenter-sync-probe.txt");
                string syncFilter = positional.Length > 1 ? positional[1] : "";
                return SyncProbe.Run(syncOutput, syncFilter);
            }

            bool probe = args.Any(a => string.Equals(a, "--probe", StringComparison.OrdinalIgnoreCase));
            if (probe)
            {
                string output = args.Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
                if (string.IsNullOrEmpty(output))
                {
                    output = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "XpSyncCenter-probe.txt");
                }
                return Probe.Run(output);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate (object sender, ThreadExceptionEventArgs e)
            {
                MessageBox.Show("界面线程异常:\n" + e.Exception, "XpSyncCenter", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            Application.Run(new MainForm());
            return 0;
        }
    }
}
