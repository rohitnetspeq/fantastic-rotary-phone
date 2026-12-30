using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Csc.Interfaces;
using ATOGRegistration.Csc.Models;
using ATOGRegistration.Infrastructure.Data;

namespace ATOGRegistration.Infrastructure.Services.Csc
{
    /// <summary>
    /// The API's side of the VLE service fee: a VLE starts a wallet payment for an application that is theirs (filed by
    /// them, or handed to them with the applicant's consent); the CSC wallet's answers are applied whoever relays them
    /// (they are signed by CSC).
    /// </summary>
    public class VleFeeDesk
    {
        private readonly ICscWalletService _wallet;
        private readonly VleFeeGate _gate;
        private readonly ApplicationDbContext _db;

        public VleFeeDesk(ICscWalletService wallet, VleFeeGate gate, ApplicationDbContext db)
        {
            _wallet = wallet;
            _gate = gate;
            _db = db;
        }

        public async Task<CscCheckoutDto> StartAsync(string subjectId, string? continueUrl, string? returnUrl, CancellationToken cancellationToken = default)
        {
            var vle = _gate.CurrentVle() ?? throw new CscException("Only a VLE signed in through CSC Connect pays the VLE service fee.");
            if (string.IsNullOrWhiteSpace(subjectId) || !await CanActAsync(subjectId.Trim(), vle.UserId, cancellationToken))
                throw new CscException("You cannot pay for this application.");
            return await _wallet.StartAsync(subjectId.Trim(), vle, LocalPath(continueUrl), returnUrl, cancellationToken);
        }

        /// <summary>
        /// The application is this person's: they filed it, or it was handed to them with the applicant's consent
        /// (Applications → Take over with OTP), which makes them its applicant.
        /// </summary>
        public Task<bool> CanActAsync(string subjectId, string userId, CancellationToken cancellationToken = default) =>
            _db.utblFormBuilderApplications.AsNoTracking().AnyAsync(a => a.Id == subjectId && a.CreatedById == userId, cancellationToken);

        /// <summary>Only a path on this site ("/…", not "//…") is a place to send the VLE back to.</summary>
        public static string? LocalPath(string? url) =>
            !string.IsNullOrWhiteSpace(url) && url.StartsWith('/') && !url.StartsWith("//") && !url.StartsWith("/\\") ? url.Trim() : null;
    }
}
