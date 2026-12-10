using System;

namespace TK.Notification
{
    /// <summary>
    /// Optional quiet-hours window. Enabled + [StartHour, EndHour) in device-local wall-clock time.
    /// Apply() shifts a fire time that lands inside the window forward to EndHour:00. Supports wrapping
    /// windows (e.g. 23→7). An hour of 24 means midnight (24:00 is the next day's 00:00), so 22→24 is 22→0.
    /// default(QuietHoursSettings) is disabled (a no-op), and so is a window with any other hour outside 0-23:
    /// such a window does not throw, it is ignored. Apply() reads the hour of the DateTime it is given;
    /// NotificationService converts a UTC fire time to local first.
    /// </summary>
    public readonly struct QuietHoursSettings
    {
        public bool Enabled { get; }
        public int StartHour { get; }   // inclusive, 0-23 (24 = 0)
        public int EndHour { get; }     // exclusive, 0-23 (24 = 0)

        public QuietHoursSettings(bool enabled, int startHour, int endHour)
        {
            Enabled = enabled;
            StartHour = startHour;
            EndHour = endHour;
        }

        public DateTime Apply(DateTime fireTime)
        {
            if (!Enabled || !HasValidHours) return fireTime;
            var start = Hour(StartHour);
            var end = Hour(EndHour);
            if (start == end) return fireTime;

            var hour = fireTime.Hour;
            var wrapping = start > end;
            var inQuiet = wrapping
                ? (hour >= start || hour < end)
                : (hour >= start && hour < end);

            if (!inQuiet) return fireTime;

            var endToday = new DateTime(fireTime.Year, fireTime.Month, fireTime.Day,
                end, 0, 0, fireTime.Kind);

            // Late part of a wrapping window (e.g. 23:30 in 23→7) ends the NEXT day; everything else ends today.
            return wrapping && hour >= start ? endToday.AddDays(1) : endToday;
        }

        /// <summary>Both hours are in 0-24 (24 read as 0); a window that is not is ignored.</summary>
        internal bool HasValidHours => IsHour(Hour(StartHour)) && IsHour(Hour(EndHour));

        private static int Hour(int value) => value == 24 ? 0 : value;
        private static bool IsHour(int value) => value >= 0 && value <= 23;
    }
}
