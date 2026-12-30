using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Interfaces
{
    /// <summary>One payment gateway (Easebuzz, Razorpay, BillDesk). Stateless; the service persists everything.</summary>
    public interface IPaymentGateway
    {
        PayGateway Gateway { get; }

        /// <summary>Creates the gateway order and says how the browser continues.</summary>
        Task<GatewayCheckout> CreateCheckoutAsync(GatewayAccount account, utblPayTransaction transaction, CheckoutContext context, CancellationToken cancellationToken);

        /// <summary>Reads and verifies what the gateway posted back to the browser.</summary>
        Task<GatewayOutcome> ReadReturnAsync(GatewayAccount account, utblPayTransaction transaction, GatewayMessage message, CancellationToken cancellationToken);

        /// <summary>Asks the gateway for the transaction's status (server to server).</summary>
        Task<GatewayOutcome> QueryStatusAsync(GatewayAccount account, utblPayTransaction transaction, CancellationToken cancellationToken);

        /// <summary>Reads and verifies a webhook; the outcome names our order id so the transaction can be found.</summary>
        Task<GatewayOutcome> ReadWebhookAsync(GatewayAccount account, GatewayMessage message, CancellationToken cancellationToken);
    }

    /// <summary>A merchant account with its secrets decrypted, for the duration of one call.</summary>
    public class GatewayAccount
    {
        public utblPayMerchant Merchant { get; init; } = null!;
        public string Secret { get; init; } = string.Empty;
        public string? WebhookSecret { get; init; }
        public string? EncryptionKey { get; init; }
    }

    public class CheckoutContext
    {
        public string ReturnUrl { get; init; } = string.Empty;
        public string? Title { get; init; }
        public string? ClientIp { get; init; }
        public string? UserAgent { get; init; }
    }

    public class GatewayCheckout
    {
        public string Mode { get; init; } = CheckoutModes.Redirect;
        public string Url { get; init; } = string.Empty;
        public Dictionary<string, string> Fields { get; init; } = new();
        public string? Options { get; init; }
        public string? GatewayOrderId { get; init; }
    }

    /// <summary>What a gateway said about a transaction.</summary>
    public class GatewayOutcome
    {
        /// <summary>The message's hash/signature checked out (always true for status queries over TLS).</summary>
        public bool Verified { get; init; }

        /// <summary>Null: the message says nothing definite (e.g. a webhook for another event).</summary>
        public PayStatus? Status { get; init; }

        /// <summary>Our order id, as echoed by the gateway.</summary>
        public string? OrderId { get; init; }

        public decimal? Amount { get; init; }
        public string? GatewayOrderId { get; init; }
        public string? GatewayPaymentId { get; init; }
        public string? BankReference { get; init; }
        public string? PaymentMode { get; init; }
        public string? Message { get; init; }

        /// <summary>The message as received, without secrets, for utblPayCallbackLogs.</summary>
        public object? Payload { get; init; }

        /// <summary>A webhook that only names the order: its status is asked from the gateway at once (not taken from the message).</summary>
        public bool CheckStatusNow { get; init; }
    }
}
