using ATOGRegistration.Licensing.Models.Dtos;

namespace ATOGRegistration.Licensing.Interfaces
{
    /// <summary>
    /// The documents services issue besides (or without) a licence: their types per service (moment, number, validity,
    /// template, condition, variants), the documents issued, and the designed templates licences and documents print
    /// with. Rendering: <see cref="Services.DocumentTemplateEngine"/>; the PDF stays with the host.
    /// </summary>
    public interface IDocumentIssuingService
    {
        // ------------------------------------------------------------------ templates

        Task<IReadOnlyList<DocumentTemplateDto>> ListTemplatesAsync(CancellationToken cancellationToken = default);

        /// <summary>The template with this code (active or not); null when unknown.</summary>
        Task<DocumentTemplateDto?> GetTemplateAsync(string code, CancellationToken cancellationToken = default);

        /// <summary>Adds or updates a template; its body must parse (placeholders and tags closed) and hold no scripts.</summary>
        Task<LicensingResult<DocumentTemplateDto>> SaveTemplateAsync(DocumentTemplateDto request, string userId, CancellationToken cancellationToken = default);

        // ------------------------------------------------------------------ document types

        /// <summary>The document types of a service (all services when null), in their order.</summary>
        Task<IReadOnlyList<DocumentTypeDto>> ListDocumentTypesAsync(string? serviceCode = null, CancellationToken cancellationToken = default);

        Task<LicensingResult<DocumentTypeDto>> SaveDocumentTypeAsync(DocumentTypeDto request, string userId, CancellationToken cancellationToken = default);

        // ------------------------------------------------------------------ issuing

        /// <summary>
        /// Issues the application's documents due at the request's moments whose condition holds, once each; returns
        /// the ones issued now. A document that uses the licence's number or validity is issued with the licence only.
        /// </summary>
        Task<LicensingResult<IReadOnlyList<IssuedDocumentDto>>> IssueDueAsync(IssueDocumentsRequest request, string? actorId, CancellationToken cancellationToken = default);

        Task<IssuedDocumentDto?> GetDocumentAsync(Guid documentId, CancellationToken cancellationToken = default);

        /// <summary>What the document prints, as recorded when issued.</summary>
        Task<string?> GetSnapshotAsync(Guid documentId, CancellationToken cancellationToken = default);

        /// <summary>The documents issued for these applications, in their types' order.</summary>
        Task<IReadOnlyList<IssuedDocumentDto>> ListForSubjectsAsync(IReadOnlyCollection<string> subjectIds, CancellationToken cancellationToken = default);

        /// <summary>The document with this number of its own (public verification), or null.</summary>
        Task<IssuedDocumentDto?> GetByNumberAsync(string number, CancellationToken cancellationToken = default);

        Task<DocumentPage> ListAsync(DocumentQuery query, CancellationToken cancellationToken = default);

        Task<LicensingResult<IssuedDocumentDto>> RevokeAsync(Guid documentId, string reason, string userId, CancellationToken cancellationToken = default);
    }
}
