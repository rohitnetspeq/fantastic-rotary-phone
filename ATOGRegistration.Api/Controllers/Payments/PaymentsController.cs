using ATOGRegistration.Application.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers.Payments
{
    /// <summary>
    /// Paying an application's fee: quote, start (the Web app sends the payer on to the gateway), the gateway's return
    /// (relayed by the Web app) and webhooks (straight from the gateway).
    /// </summary>
    [Route("api/payments")]
    [ApiController]
    [Authorize]
    public class PaymentsController : ControllerBase
    {
        private readonly IPaymentService _payments;
        private readonly IPaymentGateService _gate;
        private readonly IBankReceiptDeskService _desk;
        private readonly IFeeAssessmentDeskService _assessments;
        private readonly IAuthorizationService _authorization;
        private readonly IFormSubmissionService _submissions;
        private readonly IVleFeeGate _vleFee;

        public PaymentsController(IPaymentService payments, IPaymentGateService gate, IBankReceiptDeskService desk, IFeeAssessmentDeskService assessments,
            IAuthorizationService authorization, IFormSubmissionService submissions, IVleFeeGate vleFee)
        {
            _vleFee = vleFee;
            _payments = payments;
            _gate = gate;
            _desk = desk;
            _assessments = assessments;
            _authorization = authorization;
            _submissions = submissions;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        /// <summary>Sees any payment, not only their own: holders of Payment.Manage (the roles in Sso:SuperAdminRoles pass).</summary>
        private async Task<bool> IsAdminAsync() =>
            (await _authorization.AuthorizeAsync(User, ATOGRegistration.Infrastructure.Permissions.PaymentPermissionKeys.Manage)).Succeeded;

        [HttpGet("quote/{subjectId}")]
        public async Task<IActionResult> Quote(string subjectId, [FromQuery] string? purpose, [FromQuery] string? serviceCode, [FromQuery] string? stage, CancellationToken cancellationToken) =>
            ToResponse(await _payments.GetQuoteAsync(subjectId, purpose ?? "payment", UserId, serviceCode, stage, cancellationToken));

        /// <summary>
        /// The fee the applicant pays before submitting now (fee stages): for a form not saved yet (formId), a draft,
        /// or the applicant's workflow step; stage is given by pages with their own stages.
        /// </summary>
        [HttpGet("gate")]
        public async Task<IActionResult> Gate([FromQuery] string? formId, [FromQuery] string? subjectId, [FromQuery] string? stage)
        {
            var result = await _gate.GetGateAsync(formId, subjectId, stage, UserId);
            return result.IsSuccess
                ? Ok(ApiResponseDto<PaymentGateDto>.Ok(result.Data, result.Message))
                : BadRequest(ApiResponseDto<PaymentGateDto>.Error(result.Message ?? "The fee could not be loaded."));
        }

        [HttpPost("initiate")]
        public async Task<IActionResult> Initiate([FromBody] InitiatePaymentRequest request, CancellationToken cancellationToken) =>
            await VleFeeDueAsync(request.SubjectId, cancellationToken) is { } due ? due
                : ToResponse(await _payments.InitiateAsync(request, UserId, cancellationToken));

        /// <summary>
        /// The payer paid offline: records the uploaded bank receipt for an officer to verify. At a "Pay &amp; submit"
        /// fee stage the saved application is submitted now, as an online payment would: the receipt is verified at
        /// the workflow step marked "Verifies offline payments" (or the Bank Receipts desk), which needs it submitted.
        /// </summary>
        [HttpPost("offline")]
        public async Task<IActionResult> SubmitOffline([FromBody] SubmitOfflinePaymentRequest request, CancellationToken cancellationToken)
        {
            var result = await _payments.SubmitOfflineAsync(request, UserId, cancellationToken);
            if (!result.Success)
                return ToResponse(result);

            var receipt = result.Data!;
            var gate = (await _gate.GetGateAsync(null, receipt.SubjectId, null, UserId)).Data;
            if (gate is not { Active: true, AutoSubmit: true, OfflineAwaiting: true }
                || !string.Equals(gate.StageKey, receipt.StageKey, StringComparison.OrdinalIgnoreCase) || gate.Purpose != receipt.Purpose)
                return Ok(ApiResponseDto<object>.Ok(new { receipt, submitted = false },
                    "Your bank receipt has been sent for verification."));

            var submitted = await _submissions.SubmitSavedAsync(receipt.SubjectId, UserId);
            return Ok(ApiResponseDto<object>.Ok(new { receipt, submitted = submitted.IsSuccess },
                submitted.IsSuccess
                    ? "Your bank receipt has been sent for verification and the application is submitted."
                    : "Your bank receipt has been sent for verification, but the application could not be submitted: "
                        + (submitted.Message ?? "please open it and submit.")));
        }

        /// <summary>The challan to pay the fee at the bank (the payer's open one, or a new one).</summary>
        [HttpPost("challan")]
        public async Task<IActionResult> Challan([FromBody] GenerateChallanRequest request, CancellationToken cancellationToken) =>
            await VleFeeDueAsync(request.SubjectId, cancellationToken) is { } due ? due
                : ToResponse(await _payments.GenerateChallanAsync(request, UserId, cancellationToken));

        /// <summary>A VLE pays the VLE service fee (CSC wallet) before any fee of the department.</summary>
        private async Task<IActionResult?> VleFeeDueAsync(string? subjectId, CancellationToken cancellationToken) =>
            await _vleFee.CheckAsync(subjectId, cancellationToken) is { } message
                ? BadRequest(ApiResponseDto<object>.Error(message))
                : null;

        /// <summary>A challan to print (the payer's own, or any for administrators).</summary>
        [HttpGet("challans/{id:guid}")]
        public async Task<IActionResult> GetChallan(Guid id, CancellationToken cancellationToken) =>
            ToResponse(await _payments.GetChallanAsync(id, UserId, await IsAdminAsync(), cancellationToken));

        [HttpGet("transactions/{id:guid}")]
        public async Task<IActionResult> Transaction(Guid id, CancellationToken cancellationToken) =>
            ToResponse(await _payments.GetTransactionAsync(id, UserId, await IsAdminAsync(), cancellationToken));

        /// <summary>Asks the gateway again (the payer's own payment, or any for administrators).</summary>
        [HttpPost("transactions/{id:guid}/refresh")]
        public async Task<IActionResult> Refresh(Guid id, CancellationToken cancellationToken)
        {
            var visible = await _payments.GetTransactionAsync(id, UserId, await IsAdminAsync(), cancellationToken);
            return visible.Success
                ? ToResponse(await _payments.RefreshStatusAsync(id, cancellationToken))
                : ToResponse(visible);
        }

        /// <summary>Saves the fee assessment of the workflow step the officer acts at (as that step allows).</summary>
        [HttpPost("assessment")]
        public async Task<IActionResult> Assess([FromBody] FeeAssessmentSaveDto request, CancellationToken cancellationToken)
        {
            var result = await _assessments.SaveAsync(request, UserId, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<object>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<object>.Error(result.Message ?? "The fee assessment could not be saved."));
        }

        /// <summary>Bank Receipts: the receipts awaiting verification this officer may verify now.</summary>
        [HttpGet("receipts")]
        public async Task<IActionResult> Receipts(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<BankReceiptDeskItemDto>>.Ok(await _desk.ListAsync(UserId, cancellationToken)));

        /// <summary>Accepts or returns a receipt at Bank Receipts (where the application's Wait for Event step lets the officer).</summary>
        [HttpPost("receipts/{id:guid}/verify")]
        public async Task<IActionResult> VerifyReceipt(Guid id, [FromBody] BankReceiptVerifyDto request, CancellationToken cancellationToken)
        {
            var result = await _desk.VerifyAsync(id, request.Approve, request.Remarks, UserId, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<object>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<object>.Error(result.Message ?? "The bank receipt could not be verified."));
        }

        [HttpGet("subject/{subjectId}")]
        public async Task<IActionResult> ForSubject(string subjectId, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<TransactionDto>>.Ok(await _payments.GetForSubjectAsync(subjectId, cancellationToken)));

        /// <summary>
        /// What the gateway posted to the payer's browser, relayed by the Web app. Anonymous: gateways post from their
        /// own site, so the payer's session is not available; the message is verified (or the gateway is asked).
        /// </summary>
        [AllowAnonymous]
        [HttpPost("return/{id:guid}")]
        public async Task<IActionResult> Return(Guid id, [FromBody] GatewayMessage message, CancellationToken cancellationToken) =>
            ToResponse(await _payments.HandleReturnAsync(id, message, cancellationToken));

        /// <summary>Server-to-server notification; point the gateway's webhook here (shown on the merchant account).</summary>
        [AllowAnonymous]
        [HttpPost("webhook/{gateway}/{serviceCode}")]
        public async Task<IActionResult> Webhook(PayGateway gateway, string serviceCode, CancellationToken cancellationToken)
        {
            using var reader = new StreamReader(Request.Body);
            var message = new GatewayMessage { Body = await reader.ReadToEndAsync(cancellationToken) };
            foreach (var header in Request.Headers)
                message.Headers[header.Key] = header.Value.ToString();
            if (Request.HasFormContentType && message.Body.Length > 0)
            {
                foreach (var pair in Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(message.Body))
                    message.Fields[pair.Key] = pair.Value.ToString();
            }

            var result = await _payments.HandleWebhookAsync(gateway, serviceCode, message, cancellationToken);
            return result.Success ? Ok() : result.ErrorCode == PaymentErrorCode.Forbidden ? Unauthorized() : NotFound();
        }

        private IActionResult ToResponse<T>(PaymentResult<T> result)
        {
            if (result.Success)
                return Ok(ApiResponseDto<T>.Ok(result.Data, result.Message));

            var body = ApiResponseDto<T>.Error(result.Message ?? "The request could not be completed.");
            return result.ErrorCode switch
            {
                PaymentErrorCode.NotFound => NotFound(body),
                PaymentErrorCode.Conflict => Conflict(body),
                _ => BadRequest(body)
            };
        }
    }
}
