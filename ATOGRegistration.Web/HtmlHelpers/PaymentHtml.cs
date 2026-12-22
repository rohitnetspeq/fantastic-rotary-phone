using System.Globalization;

namespace ATOGRegistration.Web.HtmlHelpers
{
    /// <summary>Display helpers for payment pages (statuses and gateways arrive as numbers from the API).</summary>
    public static class PaymentHtml
    {
        public const int Created = 0;
        public const int Pending = 1;
        public const int Success = 2;
        public const int Failed = 3;
        public const int Cancelled = 4;
        public const int AwaitingVerification = 5;
        public const int Rejected = 6;

        private static readonly CultureInfo India = new("en-IN");

        public static string Money(decimal amount) => "₹" + amount.ToString("#,##0.00", India);

        public static string StatusLabel(int status) => status switch
        {
            Created => "Not started",
            Pending => "Awaiting confirmation",
            Success => "Paid",
            Failed => "Failed",
            Cancelled => "Cancelled",
            AwaitingVerification => "Receipt being verified",
            Rejected => "Receipt not accepted",
            _ => "Unknown"
        };

        public static string StatusCss(int status) => status switch
        {
            Success => "bg-success",
            Failed => "bg-danger",
            Cancelled => "bg-secondary",
            Rejected => "bg-danger",
            _ => "bg-warning text-dark"
        };

        public static string GatewayName(int? gateway) => gateway switch
        {
            1 => "Easebuzz",
            2 => "Razorpay",
            3 => "BillDesk",
            4 => "State Bank of Sikkim",
            10 => "bank gateway",
            20 => "the service's own payment page",
            _ => "online gateway"
        };

        /// <summary>The amount in words, Indian numbering (lakh, crore), for challans: "Rupees One Thousand Two Hundred Only".</summary>
        public static string AmountInWords(decimal amount)
        {
            var rupees = (long)Math.Floor(amount);
            var paise = (int)Math.Round((amount - rupees) * 100);
            var words = "Rupees " + (rupees == 0 ? "Zero" : Words(rupees));
            if (paise > 0)
                words += " and " + Words(paise) + " Paise";
            return words + " Only";
        }

        private static readonly string[] Ones =
        {
            "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve",
            "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen"
        };

        private static readonly string[] Tens = { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };

        private static string Words(long n)
        {
            if (n < 20)
                return Ones[n];
            if (n < 100)
                return (Tens[n / 10] + " " + Ones[n % 10]).Trim();
            if (n < 1000)
                return (Ones[n / 100] + " Hundred " + Words(n % 100)).Trim();
            if (n < 100000)
                return (Words(n / 1000) + " Thousand " + Words(n % 1000)).Trim();
            if (n < 10000000)
                return (Words(n / 100000) + " Lakh " + Words(n % 100000)).Trim();
            return (Words(n / 10000000) + " Crore " + Words(n % 10000000)).Trim();
        }

        /// <summary>UTC from the API, shown in Indian time.</summary>
        public static string When(DateTime? utc) =>
            utc == null ? "—" : DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc).AddHours(5.5).ToString("dd MMM yyyy, hh:mm tt", CultureInfo.InvariantCulture);
    }
}
