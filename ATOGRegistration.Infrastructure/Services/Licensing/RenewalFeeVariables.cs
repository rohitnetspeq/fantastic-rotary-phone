using System.Globalization;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// The "renewal" values renewal fee lines read (Admin → Licences → Renewal fees), e.g. renewal.daysLate * 10 or
    /// renewal.inGrace: isRenewal, daysLate, monthsLate and yearsLate (started months / years after the old expiry),
    /// inGrace, afterGrace, graceDays, licenceNumber and validTo (yyyy-MM-dd).
    /// </summary>
    public static class RenewalFeeVariables
    {
        public const string Name = "renewal";

        /// <summary>The grace period's length in days for a licence (a calendar rule gives its end date), else the settings' days.</summary>
        public static int GraceDaysOf(DateTime? validTo, DateTime? graceEndsOn, int fallback) =>
            validTo != null && graceEndsOn != null ? Math.Max(0, (int)(graceEndsOn.Value.Date - validTo.Value.Date).TotalDays) : fallback;

        public static Dictionary<string, object?> Build(int daysLate, int graceDays, DateTime? validTo, string? licenceNumber)
        {
            daysLate = Math.Max(0, daysLate);
            var expiry = (validTo ?? DateTime.Today.AddDays(-daysLate)).Date;
            var lateUntil = expiry.AddDays(daysLate);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["isRenewal"] = true,
                ["daysLate"] = (decimal)daysLate,
                ["monthsLate"] = (decimal)StartedMonths(expiry, lateUntil),
                ["yearsLate"] = (decimal)((StartedMonths(expiry, lateUntil) + 11) / 12),
                ["inGrace"] = daysLate > 0 && daysLate <= graceDays,
                ["afterGrace"] = daysLate > graceDays,
                ["graceDays"] = (decimal)graceDays,
                ["licenceNumber"] = licenceNumber,
                ["validTo"] = validTo?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            };
        }

        /// <summary>Months begun between the two days: 31 Mar → 1 Apr is 1, → 1 May is 2; none for the same day.</summary>
        internal static int StartedMonths(DateTime from, DateTime to)
        {
            if (to <= from)
                return 0;
            var months = (to.Year - from.Year) * 12 + to.Month - from.Month;
            if (from.AddMonths(months) < to)
                months++;
            return months;
        }
    }
}
