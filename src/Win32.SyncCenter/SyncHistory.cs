using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace Win32.SyncCenter
{
    public sealed class SyncHistoryEntry
    {
        public string TimeLocal;
        public string HandlerName;
        public string ItemName;
        public string ItemId;
        public string StatusType;
        public string StatusText;
        public string Detail;
    }

    public sealed class SyncHistorySession
    {
        public string StartedLocal;
        public string FinishedLocal;
        public string Source;
        public string Outcome;
        public string Summary;
        public List<SyncHistoryEntry> Entries = new List<SyncHistoryEntry>();
    }

    [XmlRoot("XpSyncCenterHistory")]
    public sealed class HistoryFile
    {
        public List<SyncHistorySession> Sessions = new List<SyncHistorySession>();
    }

    public static class SyncHistoryStore
    {
        public const int MaxSessions = 100;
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
            return Path.Combine(dir, "sync-history.xml");
        }

        public static List<SyncHistorySession> Load()
        {
            lock (_lock) { return LoadUnlocked(GetStoragePath()); }
        }

        private static List<SyncHistorySession> LoadUnlocked(string path)
        {
            try
            {
                if (!File.Exists(path)) return new List<SyncHistorySession>();
                var serializer = new XmlSerializer(typeof(HistoryFile));
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var file = serializer.Deserialize(fs) as HistoryFile;
                    if (file == null || file.Sessions == null) return new List<SyncHistorySession>();
                    return file.Sessions;
                }
            }
            catch { return new List<SyncHistorySession>(); }
        }

        public static bool Append(SyncHistorySession session)
        {
            if (session == null) return false;
            lock (_lock)
            {
                string path = GetStoragePath();
                string dir = Path.GetDirectoryName(path);
                try
                {
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    List<SyncHistorySession> sessions = LoadUnlocked(path);
                    sessions.Insert(0, session);
                    if (sessions.Count > MaxSessions) sessions.RemoveRange(MaxSessions, sessions.Count - MaxSessions);
                    var serializer = new XmlSerializer(typeof(HistoryFile));
                    var file = new HistoryFile();
                    file.Sessions = sessions;
                    string tmp = path + ".tmp";
                    using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        serializer.Serialize(fs, file);
                    }
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                    return true;
                }
                catch { return false; }
            }
        }

        public static bool Clear()
        {
            lock (_lock)
            {
                string path = GetStoragePath();
                try
                {
                    if (File.Exists(path)) File.Delete(path);
                    return true;
                }
                catch { return false; }
            }
        }
    }

    public static class SyncHistoryBuilder
    {
        public static SyncHistorySession CreateFromResults(List<SyncRunItemResult> results, string startedLocal, string source)
        {
            var session = new SyncHistorySession();
            session.StartedLocal = startedLocal ?? "";
            session.FinishedLocal = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            session.Source = source ?? "本程序";
            if (results == null) return session;
            int success = 0, fail = 0, skipped = 0, other = 0;
            foreach (SyncRunItemResult r in results)
            {
                var e = new SyncHistoryEntry();
                e.TimeLocal = DateTime.Now.ToString("MM-dd HH:mm:ss");
                e.HandlerName = r.HandlerName;
                e.ItemName = r.ItemName;
                e.ItemId = !string.IsNullOrEmpty(r.ItemIdText) ? r.ItemIdText : r.ItemId.ToString("B");
                e.StatusType = r.StatusType;
                e.StatusText = r.StatusText ?? "";
                e.Detail = r.Detail ?? "";
                session.Entries.Add(e);
                string st = (r.StatusType ?? "").ToUpperInvariant();
                if (st == "SUCCEEDED") success++;
                else if (st == "FAILED") fail++;
                else if (st == "SKIPPED" || st == "STOPPED") skipped++;
                else other++;
            }
            session.Outcome = fail > 0 ? "部分失败" : (other > 0 ? "未完成" : "完成");
            session.Summary = string.Format("共 {0} 项：成功 {1}，失败 {2}，跳过/停止 {3}，其他 {4}", results.Count, success, fail, skipped, other);
            return session;
        }
    }

    public static class SyncDisplay
    {
        public static string Status(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            switch (s.ToUpperInvariant())
            {
                case "PENDING": return "等待";
                case "UPDATING": return "正在同步";
                case "UPDATING_INDETERMINATE": return "正在同步";
                case "SUCCEEDED": return "成功";
                case "FAILED": return "失败";
                case "SKIPPED": return "已跳过";
                case "STOPPED": return "已停止";
                case "PAUSED": return "已暂停";
                case "RESUMING": return "恢复中";
                case "DELETED": return "已删除";
                case "UNKNOWN": return "未完成";
                default: return s;
            }
        }
    }
}
