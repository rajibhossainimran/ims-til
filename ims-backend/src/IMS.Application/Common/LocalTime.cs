namespace IMS.Application.Common
{
    /// <summary>Bangladesh time (UTC+6, no daylight saving) decides which day and month a movement belongs to.</summary>
    public static class LocalTime
    {
        private static readonly TimeSpan Offset = TimeSpan.FromHours(6);

        public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow + Offset);

        /// <summary>The UTC moment at which a local day starts.</summary>
        public static DateTime StartOfDayUtc(DateOnly day) =>
            DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - Offset, DateTimeKind.Utc);
    }
}
