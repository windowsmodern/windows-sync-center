using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Win32.SyncCenter
{
    /// <summary>
    /// Formats last-sync timestamps. Order: Windows Shell friendly/relative date
    /// (Vista+), compact resource templates, then the current-culture absolute date/time.
    /// </summary>
    public static class SyncTimeFormatter
    {
        public const string JustNowKey = "TILE_SYNC_TIME_JUSTNOW";
        public const string MinuteKey = "TILE_SYNC_TIME_MINUTE";
        public const string MinutesKey = "TILE_SYNC_TIME_MINUTES";
        public const string HourKey = "TILE_SYNC_TIME_HOUR";
        public const string HoursKey = "TILE_SYNC_TIME_HOURS";
        public const string YesterdayKey = "TILE_SYNC_TIME_YESTERDAY";
        public const string DayKey = "TILE_SYNC_TIME_DAY";
        public const string DaysKey = "TILE_SYNC_TIME_DAYS";

        private const uint PDFF_LONGTIME = 0x20;
        private const uint PDFF_LONGDATE = 0x100;
        private const uint PDFF_RELATIVEDATE = 0x400;
        private const uint PDFF_PREFERFRIENDLY = 0x10000000;
        private const ushort VT_FILETIME = 64;
        private static readonly Guid DateModifiedFmtid = new Guid("B725F130-47EF-101A-A5F1-02608C9EEDAC");

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public long hVal;
        }

        [DllImport("propsys.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void PSFormatForDisplayAlloc(ref PROPERTYKEY key, ref PROPVARIANT propvar, uint flags, out IntPtr ppszDisplay);

        [DllImport("ole32.dll")]
        private static extern void CoTaskMemFree(IntPtr pv);

        /// <summary>Formats a UTC timestamp using the current local time as the reference.</summary>
        public static string Format(DateTime utc, Func<string, string> resourceProvider)
        {
            return Format(utc, DateTime.Now, resourceProvider);
        }

        /// <summary>Formats a UTC timestamp relative to the supplied local reference time.</summary>
        public static string Format(DateTime utc, DateTime nowLocal, Func<string, string> resourceProvider)
        {
            DateTime local = ToLocal(utc);
            DateTime now = nowLocal.Kind == DateTimeKind.Utc ? nowLocal.ToLocalTime() : nowLocal;

            string windowsText;
            if (TryFormatWindowsFriendlyDate(utc, local, out windowsText)) return windowsText;

            string relativeText;
            if (TryFormatResourceRelative(local, now, resourceProvider, out relativeText)) return relativeText;

            return local.ToString("g", CultureInfo.CurrentCulture);
        }

        private static DateTime ToLocal(DateTime value)
        {
            if (value.Kind == DateTimeKind.Local) return value;
            try { return value.ToLocalTime(); }
            catch { return value; }
        }

        private static bool TryFormatWindowsFriendlyDate(DateTime utc, DateTime local, out string text)
        {
            text = null;
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
            try
            {
                DateTime utcValue = utc.Kind == DateTimeKind.Utc ? utc : utc.ToUniversalTime();
                long fileTime = utcValue.ToFileTimeUtc();
                var key = new PROPERTYKEY { fmtid = DateModifiedFmtid, pid = 14 };
                string absoluteDefault = FormatProperty(key, fileTime, 0);
                string absoluteLong = FormatProperty(key, fileTime, PDFF_LONGDATE | PDFF_LONGTIME);
                string preferred = FormatProperty(key, fileTime, PDFF_RELATIVEDATE | PDFF_PREFERFRIENDLY);
                if (IsUsableRelativeWording(preferred, absoluteDefault, absoluteLong, local.Year))
                {
                    text = preferred.Trim();
                    return true;
                }
                string relative = FormatProperty(key, fileTime, PDFF_RELATIVEDATE);
                if (IsUsableRelativeWording(relative, absoluteDefault, absoluteLong, local.Year))
                {
                    text = relative.Trim();
                    return true;
                }
                return false;
            }
            catch
            {
                text = null;
                return false;
            }
        }

        private static string FormatProperty(PROPERTYKEY key, long fileTime, uint flags)
        {
            var propvar = new PROPVARIANT();
            propvar.vt = VT_FILETIME;
            propvar.hVal = fileTime;
            IntPtr display;
            try { PSFormatForDisplayAlloc(ref key, ref propvar, flags, out display); }
            catch { return null; }
            if (display == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(display); }
            finally { CoTaskMemFree(display); }
        }

        private static bool IsUsableRelativeWording(string candidate, string absoluteDefault, string absoluteLong, int localYear)
        {
            if (string.IsNullOrEmpty(candidate)) return false;
            string value = candidate.Trim();
            if (value.Length == 0) return false;
            if (!string.IsNullOrEmpty(absoluteDefault) && string.Equals(value, absoluteDefault.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrEmpty(absoluteLong) && string.Equals(value, absoluteLong.Trim(), StringComparison.OrdinalIgnoreCase)) return false;

            bool hasLetter = false;
            for (int i = 0; i < value.Length; i++)
            {
                if (char.IsLetter(value[i])) { hasLetter = true; break; }
            }
            if (!hasLetter) return false;

            string year = localYear.ToString(CultureInfo.InvariantCulture);
            if (year.Length == 4 && value.IndexOf(year, StringComparison.Ordinal) >= 0) return false;
            return true;
        }

        private static bool TryFormatResourceRelative(DateTime local, DateTime now, Func<string, string> resourceProvider, out string result)
        {
            result = null;
            if (resourceProvider == null) return false;
            TimeSpan elapsed = now - local;
            if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;

            if (elapsed.TotalSeconds < 60)
            {
                string justNow = GetResource(resourceProvider, JustNowKey);
                if (string.IsNullOrEmpty(justNow)) return false;
                result = justNow;
                return true;
            }

            if (elapsed.TotalMinutes < 60)
            {
                int minutes = (int)elapsed.TotalMinutes;
                if (minutes < 1) minutes = 1;
                string template = minutes == 1 ? GetResource(resourceProvider, MinuteKey) : null;
                if (string.IsNullOrEmpty(template)) template = GetResource(resourceProvider, MinutesKey);
                return TryApplyTemplate(template, minutes, out result);
            }

            int dayDelta = (now.Date - local.Date).Days;
            if (dayDelta <= 0)
            {
                int hours = (int)elapsed.TotalHours;
                if (hours < 1) hours = 1;
                if (hours > 23) hours = 23;
                string template = hours == 1 ? GetResource(resourceProvider, HourKey) : null;
                if (string.IsNullOrEmpty(template)) template = GetResource(resourceProvider, HoursKey);
                return TryApplyTemplate(template, hours, out result);
            }

            if (dayDelta == 1)
            {
                string yesterday = GetResource(resourceProvider, YesterdayKey);
                if (string.IsNullOrEmpty(yesterday)) return false;
                result = yesterday;
                return true;
            }

            {
                int days = dayDelta;
                string template = days == 1 ? GetResource(resourceProvider, DayKey) : null;
                if (string.IsNullOrEmpty(template)) template = GetResource(resourceProvider, DaysKey);
                return TryApplyTemplate(template, days, out result);
            }
        }

        private static string GetResource(Func<string, string> provider, string key)
        {
            try
            {
                string value = provider(key);
                if (string.IsNullOrEmpty(value) || string.Equals(value, key, StringComparison.Ordinal)) return null;
                return value;
            }
            catch
            {
                return null;
            }
        }

        private static bool TryApplyTemplate(string template, int value, out string result)
        {
            result = null;
            if (string.IsNullOrEmpty(template)) return false;
            try
            {
                string formatted = string.Format(CultureInfo.CurrentCulture, template, value);
                if (string.IsNullOrEmpty(formatted)) return false;
                result = formatted;
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
