using System;
using System.IO;
using System.Xml.Serialization;

namespace Win32.SyncCenter
{
    public sealed class AppSettings
    {
        public bool AutoSyncEnabled = false;
        public int AutoSyncMinutes = 30;
        public bool ScheduledSyncEnabled = false;
        public int ScheduledSyncMinutes = 30;
        public bool ShowBalloon = true;
        public bool MinimizeToTray = false;
    }

    public static class SettingsStore
    {
        private static readonly object _lock = new object();

        public static string GetStoragePath()
        {
            string dir = null;
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(local)) dir = Path.Combine(local, "XpSyncCenter");
            }
            catch { }
            if (string.IsNullOrEmpty(dir))
            {
                try { dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data"); }
                catch { dir = "Data"; }
            }
            return Path.Combine(dir, "settings.xml");
        }

        public static AppSettings Load()
        {
            lock (_lock)
            {
                try
                {
                    string path = GetStoragePath();
                    if (!File.Exists(path)) return new AppSettings();
                    var serializer = new XmlSerializer(typeof(AppSettings));
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        var loaded = serializer.Deserialize(fs) as AppSettings;
                        return Normalize(loaded);
                    }
                }
                catch { return new AppSettings(); }
            }
        }

        public static bool Save(AppSettings settings)
        {
            if (settings == null) return false;
            lock (_lock)
            {
                try
                {
                    string path = GetStoragePath();
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    var serializer = new XmlSerializer(typeof(AppSettings));
                    string tmp = path + ".tmp";
                    using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        serializer.Serialize(fs, Normalize(settings));
                    }
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                    return true;
                }
                catch { return false; }
            }
        }

        private static AppSettings Normalize(AppSettings s)
        {
            if (s == null) return new AppSettings();
            if (s.AutoSyncMinutes < 1) s.AutoSyncMinutes = 1;
            if (s.AutoSyncMinutes > 1440) s.AutoSyncMinutes = 1440;
            if (s.ScheduledSyncMinutes < 1) s.ScheduledSyncMinutes = 1;
            if (s.ScheduledSyncMinutes > 1439) s.ScheduledSyncMinutes = 1439;
            return s;
        }
    }
}
