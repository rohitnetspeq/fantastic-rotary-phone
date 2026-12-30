using Microsoft.Extensions.Logging;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Licensing.Models.Enums;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// Issues an application's documents (Admin → Licences → Documents) due at a moment: from the workflow
    /// (LicenceWorkflowHandler: approval, generation, completion, a button), a fee paid (LicenceFeePaidHandler) and right
    /// after the licence is recorded. The snapshot is built only when a document of the service is due then. Idempotent.
    /// </summary>
    public class LicenceDocumentIssuer
    {
        private readonly IDocumentIssuingService _documents;
        private readonly LicenceSnapshotBuilder _snapshots;
        private readonly ILogger<LicenceDocumentIssuer> _logger;

        public LicenceDocumentIssuer(IDocumentIssuingService documents, LicenceSnapshotBuilder snapshots, ILogger<LicenceDocumentIssuer> logger)
        {
            _documents = documents;
            _snapshots = snapshots;
            _logger = logger;
        }

        public async Task IssueAsync(string serviceCode, string subjectId, string? subjectNumber, string? holderUserId, IReadOnlyList<LicenceIssueOn> moments,
            string? actorId, string? actionKey = null, string? feePurpose = null, string? snapshotJson = null, CancellationToken cancellationToken = default)
        {
            if (moments.Count == 0 || string.IsNullOrWhiteSpace(holderUserId))
                return;
            var types = await _documents.ListDocumentTypesAsync(serviceCode, cancellationToken);
            if (!types.Any(t => t.IsActive && moments.Contains(t.IssueOn)))
                return;

            var issued = await _documents.IssueDueAsync(new IssueDocumentsRequest
            {
                ServiceCode = serviceCode,
                SubjectId = subjectId,
                SubjectNumber = subjectNumber,
                HolderUserId = holderUserId,
                Moments = moments.ToList(),
                ActionKey = actionKey,
                FeePurpose = feePurpose,
                SnapshotJson = snapshotJson ?? await _snapshots.BuildAsync(subjectId, cancellationToken)
            }, actorId, cancellationToken);
            if (!issued.Success)
                throw new InvalidOperationException($"The documents of {subjectNumber ?? subjectId} were not issued: {issued.Message}");
            foreach (var document in issued.Data!)
                _logger.LogInformation("{Title} {Number} issued for {Subject}", document.Title, document.Number ?? "(no number)", subjectNumber ?? subjectId);
        }
    }
}
