using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Documents an application type asks for (Admin → Configuration → Documents), for any service: rules per application
    /// type, and the upload questions they put in the form's "Document checklist" panel (or a Documents page) when the
    /// form is filled in, edited or viewed. The form shows and requires each document as the rules say.
    /// </summary>
    public interface IFormDocumentChecklist
    {
        Task<IReadOnlyList<FormDocumentRuleDto>> ListRulesAsync(string? serviceCode, CancellationToken cancellationToken = default);
        Task<Result<FormDocumentRuleDto>> SaveRuleAsync(FormDocumentRuleDto rule, string userId, CancellationToken cancellationToken = default);
        Task<Result> DeleteRuleAsync(int id, CancellationToken cancellationToken = default);

        /// <summary>The questions and calculated values an application type's form gets.</summary>
        Task<FormDocumentPreviewDto> PreviewAsync(string serviceCode, CancellationToken cancellationToken = default);

        /// <summary>
        /// The form's schema with its application type's documents: into the panel marked "Document checklist" (or a
        /// Documents page at the end), and the chosen items' yes/no fields as calculated values
        /// (&lt;question&gt;_&lt;field&gt;). Unchanged when the application type has no rules.
        /// </summary>
        Task<string?> InjectAsync(string? formDefinitionId, string? schemaJson, CancellationToken cancellationToken = default);
    }
}
