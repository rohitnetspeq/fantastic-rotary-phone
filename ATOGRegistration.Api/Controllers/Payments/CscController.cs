using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Csc.Interfaces;
using ATOGRegistration.Csc.Models;
using ATOGRegistration.Infrastructure.Services.Csc;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Api.Controllers.Payments
{
    /// <summary>
    /// The VLE service fee paid from the CSC wallet: the signed-in VLE's fee and wallet payment, the wallet's answer
    /// (relayed by the Web app; anonymous, signed by CSC) and the register of CSC payments with every answer logged.
    /// </summary>
    [Route("api/csc")]
    [ApiController]
    [Authorize]
    public class CscController : ControllerBase
    {
        private readonly ICscWalletService _wallet;
        private readonly IVleFeeGate _gate;
        private readonly VleFeeDesk _desk;
        private readonly IAuthorizationService _authorization;

        public CscController(ICscWalletService wallet, IVleFeeGate gate, VleFeeDesk desk, IAuthorizationService authorization)
        {
            _wallet = wallet;
            _gate = gate;
            _desk = desk;
            _authorization = authorization;
        }

        private string UserId => SsoClaims.UserId(User) ?? string.Empty;

        /// <summary>Sees every CSC payment (register, logs): holders of Payment.Manage.</summary>
        private async Task<bool> IsAdminAsync() =>
            (await _authorization.AuthorizeAsync(User, ATOGRegistration.Infrastructure.Permissions.PaymentPermissionKeys.Manage)).Succeeded;

        /// <summary>The signed-in VLE's fee of the application (null data: nothing to pay here).</summary>
        [HttpGet("fee/{subjectId}")]
        public async Task<IActionResult> Fee(string subjectId, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<CscGateDto?>.Ok(await _gate.GetAsync(subjectId, null, cancellationToken)));

        /// <summary>Starts a wallet payment: the form the Web app posts to CSC's payment page.</summary>
        [HttpPost("start")]
        public async Task<IActionResult> Start([FromBody] CscStartRequest request, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(ApiResponseDto<CscCheckoutDto>.Ok(await _desk.StartAsync(request.SubjectId, request.ContinueUrl, request.ReturnUrl, cancellationToken)));
            }
            catch (CscException ex)
            {
                return BadRequest(ApiResponseDto<CscCheckoutDto>.Error(ex.Message));
            }
        }

        /// <summary>
        /// What the CSC wallet posted to the VLE's browser (bridgeResponseMessage), relayed by the Web app. Anonymous:
        /// CSC posts from its own site; the message is applied only when CSC's signature checks out.
        /// </summary>
        [AllowAnonymous]
        [HttpPost("callback")]
        public async Task<IActionResult> Callback([FromBody] CscCallbackRequest request, CancellationToken cancellationToken)
        {
            var payment = await _wallet.HandleCallbackAsync(request.Message ?? string.Empty, cancellationToken);
            return payment == null
                ? BadRequest(ApiResponseDto<CscCallbackResult>.Error("The CSC wallet's answer could not be read."))
                : Ok(ApiResponseDto<CscCallbackResult>.Ok(new CscCallbackResult
                {
                    PaymentId = payment.Id,
                    Status = payment.Status,
                    Amount = payment.Amount,
                    SubjectNumber = payment.SubjectNumber,
                    StatusMessage = payment.StatusMessage,
                    ContinueUrl = payment.ContinueUrl
                }));
        }

        /// <summary>A payment (the VLE's own, or any for administrators).</summary>
        [HttpGet("payments/{id:guid}")]
        public async Task<IActionResult> Payment(Guid id, CancellationToken cancellationToken)
        {
            var payment = await _wallet.GetPaymentAsync(id, cancellationToken);
            if (payment == null || (payment.VleUserId != UserId && !await IsAdminAsync()))
                return NotFound(ApiResponseDto<CscPaymentDto>.Error("Payment not found."));
            return Ok(ApiResponseDto<CscPaymentDto>.Ok(payment));
        }

        /// <summary>Asks CSC Bridge for a pending payment's status.</summary>
        [HttpPost("payments/{id:guid}/refresh")]
        public async Task<IActionResult> Refresh(Guid id, CancellationToken cancellationToken)
        {
            var payment = await _wallet.GetPaymentAsync(id, cancellationToken);
            if (payment == null || (payment.VleUserId != UserId && !await IsAdminAsync()))
                return NotFound(ApiResponseDto<CscPaymentDto>.Error("Payment not found."));
            return Ok(ApiResponseDto<CscPaymentDto?>.Ok(await _wallet.RefreshAsync(id, cancellationToken)));
        }

        /// <summary>The register of CSC payments (administrators), or the VLE's own.</summary>
        [HttpGet("payments")]
        public async Task<IActionResult> Payments([FromQuery] CscPaymentFilter filter, CancellationToken cancellationToken)
        {
            if (!await IsAdminAsync())
                filter.VleUserId = UserId;
            return Ok(ApiResponseDto<CscPagedResult<CscPaymentDto>>.Ok(await _wallet.SearchPaymentsAsync(filter, cancellationToken)));
        }

        /// <summary>Every answer CSC gave about a payment (administrators).</summary>
        [HttpGet("payments/{id:guid}/logs")]
        public async Task<IActionResult> Logs(Guid id, CancellationToken cancellationToken)
        {
            if (!await IsAdminAsync())
                return NotFound(ApiResponseDto<IReadOnlyList<CscPaymentLogDto>>.Error("Payment not found."));
            return Ok(ApiResponseDto<IReadOnlyList<CscPaymentLogDto>>.Ok(await _wallet.GetLogsAsync(id, cancellationToken)));
        }
    }

    public class CscStartRequest
    {
        public string SubjectId { get; set; } = string.Empty;

        /// <summary>The page of this site the VLE returns to after paying.</summary>
        public string? ContinueUrl { get; set; }

        /// <summary>This site's /Csc/Callback as the VLE reached it (used when Csc:ReturnUrl is empty).</summary>
        public string? ReturnUrl { get; set; }
    }

    public class CscCallbackRequest
    {
        public string? Message { get; set; }
    }

    public class CscCallbackResult
    {
        public Guid PaymentId { get; set; }
        public CscPaymentStatus Status { get; set; }
        public decimal Amount { get; set; }
        public string? SubjectNumber { get; set; }
        public string? StatusMessage { get; set; }
        public string? ContinueUrl { get; set; }
    }
}
