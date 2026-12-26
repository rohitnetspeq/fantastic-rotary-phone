using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Infrastructure.Services.Licensing;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;
using System.Text.Json;

namespace ATOGRegistration.Api.Controllers.Payments
{
    /// <summary>Merchant accounts per service, fee lines and the transaction register (Payment.Manage).</summary>
    [Route("api/payments/admin")]
    [ApiController]
    [Authorize]
    public class PaymentAdminController : ControllerBase
    {
        private readonly IPaymentAdminService _admin;
        private readonly IPaymentService _payments;
        private readonly ILicensingService _licensing;

        public PaymentAdminController(IPaymentAdminService admin, IPaymentService payments, ILicensingService licensing)
        {
            _payments = payments;
            _admin = admin;
            _licensing = licensing;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        [HttpGet("merchants")]
        public async Task<IActionResult> Merchants(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<MerchantDto>>.Ok(await _admin.ListMerchantsAsync(cancellationToken)));

        /// <summary>The standard gateway URLs per gateway and mode (the account dialog's placeholders).</summary>
        [HttpGet("gateway-urls")]
        public IActionResult GatewayUrls() =>
            Ok(ApiResponseDto<IReadOnlyList<GatewayUrlsDto>>.Ok(_admin.GatewayUrlDefaults()));

        [HttpPost("merchants/save")]
        public async Task<IActionResult> SaveMerchant([FromQuery] int? id, [FromBody] SaveMerchantRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _admin.SaveMerchantAsync(id, request, UserId, cancellationToken));

        [HttpPost("merchants/{id:int}/delete")]
        public async Task<IActionResult> DeleteMerchant(int id, CancellationToken cancellationToken) =>
            ToResponse(await _admin.DeleteMerchantAsync(id, cancellationToken));

        [HttpGet("fees")]
        public async Task<IActionResult> Fees([FromQuery] string? serviceCode, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<FeeRuleDto>>.Ok(await _admin.ListFeeRulesAsync(serviceCode, cancellationToken)));

        [HttpPost("fees/save")]
        public async Task<IActionResult> SaveFee([FromQuery] int? id, [FromBody] SaveFeeRuleRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _admin.SaveFeeRuleAsync(id, request, UserId, cancellationToken));

        [HttpPost("fees/{id:int}/delete")]
        public async Task<IActionResult> DeleteFee(int id, CancellationToken cancellationToken) =>
            ToResponse(await _admin.DeleteFeeRuleAsync(id, cancellationToken));

        /// <summary>
        /// Works out a fee for sample form data. <paramref name="renewalDaysLate"/>: as a renewal that many days after
        /// expiry (the renewal.* values, with the grace period of the service's licence rules).
        /// </summary>
        [HttpPost("fees/preview")]
        public async Task<IActionResult> PreviewFee([FromBody] FeePreviewRequest request, [FromQuery] int? renewalDaysLate, CancellationToken cancellationToken)
        {
            if (renewalDaysLate != null)
            {
                var settings = await _licensing.GetSettingsAsync(request.ServiceCode, cancellationToken);
                request.IsRenewal = true;
                request.VariablesJson = JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    [RenewalFeeVariables.Name] = RenewalFeeVariables.Build(renewalDaysLate.Value, settings?.GraceDays ?? 0,
                        DateTime.Today.AddDays(-Math.Max(0, renewalDaysLate.Value)), "SAMPLE/0001")
                });
            }
            return ToResponse(await _admin.PreviewFeeAsync(request, cancellationToken));
        }

        /// <summary>The form questions holding the payer's name, email and mobile for an application type.</summary>
        [HttpGet("payer-fields")]
        public async Task<IActionResult> PayerFields([FromQuery] string serviceCode, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<PayerFieldsDto>.Ok(await _admin.GetPayerFieldsAsync(serviceCode ?? string.Empty, cancellationToken)));

        [HttpPost("payer-fields/save")]
        public async Task<IActionResult> SavePayerFields([FromBody] PayerFieldsDto request, CancellationToken cancellationToken) =>
            ToResponse(await _admin.SavePayerFieldsAsync(request, UserId, cancellationToken));

        [HttpGet("stages")]
        public async Task<IActionResult> Stages([FromQuery] string? serviceCode, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<CollectPointDto>>.Ok(await _admin.ListCollectPointsAsync(serviceCode, cancellationToken)));

        [HttpPost("stages/save")]
        public async Task<IActionResult> SaveStage([FromQuery] int? id, [FromBody] SaveCollectPointRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _admin.SaveCollectPointAsync(id, request, UserId, cancellationToken));

        [HttpPost("stages/{id:int}/delete")]
        public async Task<IActionResult> DeleteStage(int id, CancellationToken cancellationToken) =>
            ToResponse(await _admin.DeleteCollectPointAsync(id, cancellationToken));

        [HttpPost("transactions")]
        public async Task<IActionResult> Transactions([FromBody] TransactionQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<TransactionPage>.Ok(await _admin.ListTransactionsAsync(query, cancellationToken)));

        /// <summary>
        /// Accepts or rejects an uploaded bank receipt from the payment register (for receipts no workflow step
        /// verifies, e.g. a page's own fee).
        /// </summary>
        [HttpPost("transactions/{id:guid}/verify")]
        public async Task<IActionResult> VerifyOffline(Guid id, [FromBody] VerifyOfflinePaymentRequest request, CancellationToken cancellationToken)
        {
            request.TransactionId = id;
            return ToResponse(await _payments.VerifyOfflineAsync(request, UserId, cancellationToken));
        }

        /// <summary>Collections by fee line over a period (and the charges waived).</summary>
        [HttpPost("collections")]
        public async Task<IActionResult> Collections([FromBody] CollectionsQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<CollectionsReportDto>.Ok(await _admin.GetCollectionsAsync(query, cancellationToken)));

        [HttpPost("transactions/{id:guid}/notify")]
        public async Task<IActionResult> RetryNotify(Guid id, CancellationToken cancellationToken) =>
            ToResponse(await _admin.RetryNotifyAsync(id, cancellationToken));

        private IActionResult ToResponse<T>(PaymentResult<T> result) =>
            result.Success
                ? Ok(ApiResponseDto<T>.Ok(result.Data, result.Message))
                : result.ErrorCode == PaymentErrorCode.NotFound
                    ? NotFound(ApiResponseDto<T>.Error(result.Message ?? "Not found."))
                    : BadRequest(ApiResponseDto<T>.Error(result.Message ?? "The request could not be completed."));

        private IActionResult ToResponse(PaymentResult result) =>
            result.Success
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : result.ErrorCode == PaymentErrorCode.NotFound
                    ? NotFound(ApiResponseDto<string>.Error(result.Message ?? "Not found."))
                    : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "The request could not be completed."));
    }
}
