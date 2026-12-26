using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Enums;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Services;
using ATOGRegistration.Shared.Models;
using System.Text.Json;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>
    /// Public verification (the QR code on licences, certificates, receipts and challans): anyone may check that a
    /// document is genuine and still valid. Only what the document itself shows is returned, names masked.
    /// </summary>
    [ApiController]
    [Route("api/public/verify")]
    [AllowAnonymous]
    public class PublicVerifyController : ControllerBase
    {
        private readonly ILicensingService _licensing;
        private readonly IDocumentIssuingService _documents;
        private readonly IPaymentService _payments;

        public PublicVerifyController(ILicensingService licensing, IDocumentIssuingService documents, IPaymentService payments)
        {
            _licensing = licensing;
            _documents = documents;
            _payments = payments;
        }

        public class LicenceProofDto
        {
            public string Name { get; set; } = string.Empty;
            public string LicenceNumber { get; set; } = string.Empty;
            public int Version { get; set; }
            public string? Holder { get; set; }
            public DateTime IssuedOn { get; set; }
            public DateTime ValidFrom { get; set; }
            public DateTime? ValidTo { get; set; }
            public string State { get; set; } = string.Empty;
            public bool IsValid { get; set; }
        }

        [HttpGet("licence")]
        public async Task<IActionResult> Licence([FromQuery] string? number, CancellationToken cancellationToken)
        {
            var licence = string.IsNullOrWhiteSpace(number) ? null : await _licensing.GetByNumberAsync(number, cancellationToken);
            if (licence == null)
            {
                // A document with a number of its own (ID card, permit…)
                var document = string.IsNullOrWhiteSpace(number) ? null : await _documents.GetByNumberAsync(number, cancellationToken);
                if (document == null)
                    return NotFound(ApiResponseDto<LicenceProofDto>.Error("No licence or certificate with this number exists. The document may not be genuine."));
                var documentExpired = document.ValidTo != null && document.ValidTo.Value.Date < DateTime.Today;
                return Ok(ApiResponseDto<LicenceProofDto>.Ok(new LicenceProofDto
                {
                    Name = document.Title,
                    LicenceNumber = document.Number!,
                    Version = 1,
                    Holder = PayerDetails.Mask(HolderName(await _documents.GetSnapshotAsync(document.Id, cancellationToken))),
                    IssuedOn = document.IssuedOn,
                    ValidFrom = document.ValidFrom,
                    ValidTo = document.ValidTo,
                    State = document.Status == LicenceStatus.Revoked ? "Revoked"
                        : documentExpired ? "Expired on " + document.ValidTo!.Value.ToString("dd MMM yyyy")
                        : document.IsValid ? "Valid" : "Not valid (its licence was revoked)",
                    IsValid = document.IsValid
                }));
            }

            var expired = licence.ValidTo != null && licence.ValidTo.Value.Date < DateTime.Today;
            var state = licence.Status switch
            {
                LicenceStatus.Active when expired => "Expired on " + licence.ValidTo!.Value.ToString("dd MMM yyyy"),
                LicenceStatus.Active => "Valid",
                LicenceStatus.Revoked => "Revoked",
                LicenceStatus.Renewed => "Replaced by its renewal",
                LicenceStatus.Superseded => "Replaced by a changed version",
                _ => licence.Status.ToString()
            };
            return Ok(ApiResponseDto<LicenceProofDto>.Ok(new LicenceProofDto
            {
                Name = licence.Name,
                LicenceNumber = licence.LicenceNumber,
                Version = licence.Version,
                Holder = PayerDetails.Mask(await HolderNameAsync(licence.Id, cancellationToken)),
                IssuedOn = licence.IssuedOn,
                ValidFrom = licence.ValidFrom,
                ValidTo = licence.ValidTo,
                State = state,
                IsValid = licence.Status == LicenceStatus.Active && !expired
            }));
        }

        [HttpGet("payment")]
        public async Task<IActionResult> Payment([FromQuery] string? reference, CancellationToken cancellationToken)
        {
            var proof = string.IsNullOrWhiteSpace(reference) ? null : await _payments.FindProofAsync(reference, cancellationToken);
            return proof == null
                ? NotFound(ApiResponseDto<PaymentProofDto>.Error("No payment or challan with this number exists. The document may not be genuine."))
                : Ok(ApiResponseDto<PaymentProofDto>.Ok(proof));
        }

        /// <summary>The applicant's name the licence was recorded with (its snapshot).</summary>
        private async Task<string?> HolderNameAsync(Guid licenceId, CancellationToken cancellationToken) =>
            HolderName(await _licensing.GetSnapshotAsync(licenceId, cancellationToken));

        private static string? HolderName(string? snapshot)
        {
            if (string.IsNullOrWhiteSpace(snapshot))
                return null;
            try
            {
                using var document = JsonDocument.Parse(snapshot);
                return document.RootElement.TryGetProperty("applicantName", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
