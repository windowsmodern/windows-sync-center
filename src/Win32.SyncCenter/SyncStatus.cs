using System;

namespace Win32.SyncCenter
{
    /// <summary>Structured lifecycle status of a synchronization item.</summary>
    public enum SyncRunStatus
    {
        Unknown = 0,
        Pending,
        Updating,
        UpdatingIndeterminate,
        Succeeded,
        Failed,
        Paused,
        Resuming,
        Skipped,
        Stopped,
        Deleted
    }

    /// <summary>
    /// Severity for presentation badges. Values are ordered:
    /// None &lt; Information &lt; Warning &lt; Error.
    /// </summary>
    public enum SyncSeverity
    {
        None = 0,
        Information = 1,
        Warning = 2,
        Error = 3
    }

    /// <summary>
    /// Converts native synchronization statuses and log levels into the
    /// structured status/severity values exposed by SyncRunItemResult and
    /// ProgressSnapshot. Classification never depends on display text.
    /// </summary>
    public static class SyncStatus
    {
        public static SyncRunStatus FromLegacyStatus(uint status)
        {
            switch (status)
            {
                case 0: return SyncRunStatus.Stopped;
                case 1: return SyncRunStatus.Skipped;
                case 2: return SyncRunStatus.Pending;
                case 3: return SyncRunStatus.Updating;
                case 4: return SyncRunStatus.Succeeded;
                case 5: return SyncRunStatus.Failed;
                case 6: return SyncRunStatus.Paused;
                case 7: return SyncRunStatus.Resuming;
                case 8: return SyncRunStatus.UpdatingIndeterminate;
                case 0x100: return SyncRunStatus.Deleted;
                default: return SyncRunStatus.Unknown;
            }
        }

        public static SyncRunStatus Parse(string statusType)
        {
            if (string.IsNullOrEmpty(statusType)) return SyncRunStatus.Unknown;
            switch (statusType.Trim().ToUpperInvariant())
            {
                case "PENDING": return SyncRunStatus.Pending;
                case "UPDATING": return SyncRunStatus.Updating;
                case "UPDATING_INDETERMINATE": return SyncRunStatus.UpdatingIndeterminate;
                case "SUCCEEDED": return SyncRunStatus.Succeeded;
                case "FAILED": return SyncRunStatus.Failed;
                case "PAUSED": return SyncRunStatus.Paused;
                case "RESUMING": return SyncRunStatus.Resuming;
                case "SKIPPED": return SyncRunStatus.Skipped;
                case "STOPPED": return SyncRunStatus.Stopped;
                case "DELETED": return SyncRunStatus.Deleted;
                default: return SyncRunStatus.Unknown;
            }
        }

        public static SyncSeverity SeverityOf(SyncRunStatus status)
        {
            return status == SyncRunStatus.Failed ? SyncSeverity.Error : SyncSeverity.None;
        }

        public static SyncSeverity FromLegacyLogLevel(uint level)
        {
            if (level >= 3) return SyncSeverity.Error;
            if (level == 2) return SyncSeverity.Warning;
            if (level == 1) return SyncSeverity.Information;
            return SyncSeverity.None;
        }

        public static SyncSeverity Max(SyncSeverity a, SyncSeverity b)
        {
            return a >= b ? a : b;
        }
    }
}
