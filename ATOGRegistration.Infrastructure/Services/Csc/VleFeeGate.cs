using Microsoft.AspNetCore.Http;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Csc;
using ATOGRegistration.Csc.Interfaces;
using ATOGRegistration.Csc.Models;

namespace ATOGRegistration.Infrastructure.Services.Csc
{
    /// <summary>
    /// The signed-in VLE's service fee (ATOGRegistration.Csc) as the payment gate shows and enforces it: paid once per
    /// application and VLE, before the department's fee and before every submission by that VLE.
    /// </summary>
    public class VleFeeGate : IVleFeeGate
    {
        private readonly ICscWalletService _wallet;
        private readonly ICurrentUserService _currentUser;
        private readonly IHttpContextAccessor _http;

        public VleFeeGate(ICscWalletService wallet, ICurrentUserService currentUser, IHttpContextAccessor http)
        {
            _wallet = wallet;
            _currentUser = currentUser;
            _http = http;
        }

        /// <summary>The signed-in person as a VLE; null when they have no CSC id or the fee is off.</summary>
        public CscVle? CurrentVle()
        {
            if (!_wallet.Enabled || string.IsNullOrWhiteSpace(_currentUser.CscId) || string.IsNullOrWhiteSpace(_currentUser.UserID))
                return null;
            return new CscVle
            {
                UserId = _currentUser.UserID!,
                CscId = _currentUser.CscId,
                Name = SsoClaims.Value(_http.HttpContext?.User, SsoClaims.Name)
            };
        }

        public async Task<CscGateDto?> GetAsync(string? applicationId, string? serviceCode = null, CancellationToken cancellationToken = default)
        {
            var vle = CurrentVle();
            if (vle == null)
                return null;

            if (string.IsNullOrWhiteSpace(applicationId))
            {
                var amount = _wallet.FeeFor(serviceCode, CscFeeKind.FirstSubmission);
                return amount <= 0 ? null : new CscGateDto { Required = true, Amount = amount, Label = "VLE service fee", CscId = vle.CscId };
            }

            CscFeeDto fee;
            try
            {
                fee = await _wallet.GetFeeAsync(applicationId.Trim(), vle, cancellationToken);
            }
            catch (CscException)
            {
                // Not saved yet: the fee of a first submission
                return await GetAsync(null, serviceCode, cancellationToken);
            }
            if (!fee.Required && fee.Paid == null)
                return null;
            return new CscGateDto
            {
                Required = fee.Required,
                Paid = fee.Paid != null,
                Amount = fee.Amount,
                Label = fee.Label ?? "VLE service fee",
                CscId = vle.CscId,
                PaidTxn = fee.Paid?.CscTxn ?? fee.Paid?.MerchantTxn,
                PendingPaymentId = fee.Pending?.Id
            };
        }

        public async Task<string?> CheckAsync(string? applicationId, CancellationToken cancellationToken = default)
        {
            var gate = await GetAsync(applicationId, null, cancellationToken);
            if (gate is not { Required: true } || gate.Paid)
                return null;
            return string.IsNullOrWhiteSpace(applicationId)
                ? "Save the application and pay the VLE service fee from your CSC wallet before submitting."
                : $"Pay the {gate.Label} of ₹{gate.Amount:0.00} from your CSC wallet first.";
        }
    }
}
