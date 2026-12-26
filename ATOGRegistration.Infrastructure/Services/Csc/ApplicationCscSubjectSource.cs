using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Csc.Interfaces;
using ATOGRegistration.Csc.Models;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Payment.Interfaces.Adapters;

namespace ATOGRegistration.Infrastructure.Services.Csc
{
    /// <summary>
    /// Applications for the VLE service fee: the service (and so the fee) as payments resolve it, and whether the
    /// application was submitted before (then a VLE new to it pays the "new VLE" fee).
    /// </summary>
    public class ApplicationCscSubjectSource : ICscSubjectSource
    {
        private readonly ApplicationDbContext _db;
        private readonly IPaymentSubjectProvider _payments;

        public ApplicationCscSubjectSource(ApplicationDbContext db, IPaymentSubjectProvider payments)
        {
            _db = db;
            _payments = payments;
        }

        public async Task<CscSubject?> FindAsync(string subjectId, CancellationToken cancellationToken = default)
        {
            var application = await _db.utblFormBuilderApplications.AsNoTracking()
                .Where(a => a.Id == subjectId)
                .Select(a => new { a.Id, a.ApplicationNumber, a.SubmittedOn })
                .FirstOrDefaultAsync(cancellationToken);
            if (application == null)
                return null;

            var subject = await _payments.GetSubjectAsync(subjectId, null, cancellationToken);
            return new CscSubject
            {
                SubjectId = application.Id,
                SubjectNumber = application.ApplicationNumber ?? subject?.SubjectNumber,
                ServiceCode = subject?.ServiceCode,
                SubmittedBefore = application.SubmittedOn != null
            };
        }
    }
}
