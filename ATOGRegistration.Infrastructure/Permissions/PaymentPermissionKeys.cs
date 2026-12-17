namespace ATOGRegistration.Infrastructure.Permissions
{
    /// <summary>
    /// Default permission keys for the payment API, grouped like the workflow ones:
    ///   Applications.Read  – see the fee and payments of an application
    ///   Applications.Write – pay (the payment module also checks the workflow is waiting for this user's payment),
    ///                        and save a fee assessment (the workflow checks the step assesses it)
    ///   Payment.Manage     – merchant accounts, fee lines, transaction register (Super Admin passes automatically)
    /// Gateway returns and webhooks are anonymous and verified by the gateway's hash/signature.
    /// A key changed in utblAppPermissions still takes precedence.
    /// </summary>
    public static class PaymentPermissionKeys
    {
        public const string Read = "Applications.Read";
        public const string Pay = "Applications.Write";
        public const string Manage = "Payment.Manage";

        private static readonly Dictionary<string, string> ByAction = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Payments.Quote"] = Read,
            ["Payments.Gate"] = Read,
            ["Payments.Transaction"] = Read,
            ["Payments.ForSubject"] = Read,
            ["Payments.Initiate"] = Pay,
            ["Payments.SubmitOffline"] = Pay,
            ["Payments.Challan"] = Pay,
            ["Payments.GetChallan"] = Read,
            ["Payments.Refresh"] = Read,
            // Bank Receipts desk: the workflow decides which receipts each officer may verify
            ["Payments.Receipts"] = Read,
            ["Payments.VerifyReceipt"] = Read,
            // Fee assessment: saving changes the fee, so it needs the officers' write key; the workflow then decides who
            // may (the officer who can act at the step that assesses it). Seeing an assessment comes with the panel (Read).
            ["Payments.Assess"] = Pay,
            // Waive charges: the workflow button decides who may (its step or Wait for Event officers)
            ["FeeWaivers.Fee"] = Read,
            ["FeeWaivers.Action"] = Read,
            // VLE service fee (CSC wallet): paying is a write; the register shows a VLE their own payments and
            // administrators (Payment.Manage, checked inside) everything. The wallet's callback is anonymous and signed.
            ["Csc.Fee"] = Read,
            ["Csc.Start"] = Pay,
            ["Csc.Payment"] = Read,
            ["Csc.Refresh"] = Read,
            ["Csc.Payments"] = Read,
            ["Csc.Logs"] = Read
        };

        /// <summary>The grouped key for a payment endpoint, or null for any other controller.</summary>
        public static string? For(string controller, string action)
        {
            if (ByAction.TryGetValue($"{controller}.{action}", out var key))
                return key;

            return string.Equals(controller, "PaymentAdmin", StringComparison.OrdinalIgnoreCase) ? Manage : null;
        }
    }
}
