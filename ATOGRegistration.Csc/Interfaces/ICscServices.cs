using ATOGRegistration.Csc.Models;

namespace ATOGRegistration.Csc.Interfaces
{
    /// <summary>The host's applications, as the VLE service fee needs them. Register one with AddCscSubjectSource.</summary>
    public interface ICscSubjectSource
    {
        /// <summary>Null when there is no such application.</summary>
        Task<CscSubject?> FindAsync(string subjectId, CancellationToken cancellationToken = default);
    }

    /// <summary>The VLE service fee: what a VLE owes on an application, paying it from the CSC wallet, and the records.</summary>
    public interface ICscWalletService
    {
        /// <summary>True when the fee is turned on (Csc:Enabled) and the merchant is set up.</summary>
        bool Enabled { get; }

        /// <summary>The configured fee of a service (Csc:Fees), e.g. for a form not saved yet.</summary>
        decimal FeeFor(string? serviceCode, CscFeeKind kind);

        /// <summary>What this VLE must pay before submitting the application (nothing for people without a CSC id).</summary>
        Task<CscFeeDto> GetFeeAsync(string subjectId, CscVle vle, CancellationToken cancellationToken = default);

        /// <summary>
        /// Starts a wallet payment of the fee: the form the browser posts to CSC's payment page. Throws CscException when
        /// nothing is owed.
        /// </summary>
        Task<CscCheckoutDto> StartAsync(string subjectId, CscVle vle, string? continueUrl, string? returnUrl, CancellationToken cancellationToken = default);

        /// <summary>
        /// Reads the wallet's answer (bridgeResponseMessage), logs it and applies it when CSC's signature checks out.
        /// Null when the message names no payment of ours.
        /// </summary>
        Task<CscPaymentDto?> HandleCallbackAsync(string bridgeResponseMessage, CancellationToken cancellationToken = default);

        /// <summary>Asks CSC Bridge for a pending payment's status (transaction enquiry) and applies it.</summary>
        Task<CscPaymentDto?> RefreshAsync(Guid paymentId, CancellationToken cancellationToken = default);

        /// <summary>This VLE has paid the fee of this application (so may submit it, now and again later).</summary>
        Task<bool> HasPaidAsync(string subjectId, string vleUserId, CancellationToken cancellationToken = default);

        Task<CscPaymentDto?> GetPaymentAsync(Guid paymentId, CancellationToken cancellationToken = default);

        Task<CscPagedResult<CscPaymentDto>> SearchPaymentsAsync(CscPaymentFilter filter, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<CscPaymentLogDto>> GetLogsAsync(Guid paymentId, CancellationToken cancellationToken = default);
    }

    public class CscException : Exception
    {
        public CscException(string message) : base(message)
        {
        }
    }
}
