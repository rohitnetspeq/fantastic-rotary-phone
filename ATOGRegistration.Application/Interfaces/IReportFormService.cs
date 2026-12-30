using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Which forms are reports officers fill at a workflow step (inspection report, verification checklist, note…)
    /// and the roles mapped to fill them. Report forms are never offered to, opened by or submitted by applicants,
    /// whatever their status, and only officers see the saved reports. Admin → Workflows → Report forms.
    /// </summary>
    public interface IReportFormService
    {
        /// <summary>Every form that is not archived, with who uses it and the mapped roles.</summary>
        Task<IReadOnlyList<ReportFormDto>> ListAsync();

        /// <summary>Makes a form an applicant form or an officer report with its roles.</summary>
        Task<Result> SaveAsync(SaveReportFormDto request, string userId);

        /// <summary>How a form prints (its saved reports or its submissions); the defaults when not set.</summary>
        Task<FormPrintSettingsDto> GetPrintSettingsAsync(string formId);

        /// <summary>
        /// The form's print template (of the audience's version) filled in with the model; fails when the form does not
        /// print with a template or the template cannot be filled in.
        /// </summary>
        Task<Result<RenderedPrintTemplateDto>> RenderPrintTemplateAsync(RenderPrintTemplateDto request);

        /// <summary>A template not saved yet (the print dialog's preview) filled in with the model; fails when it cannot be.</summary>
        Task<Result<RenderedPrintTemplateDto>> PreviewPrintTemplateAsync(PreviewPrintTemplateDto request);

        /// <summary>The application with this number (or id), for a preview; null when there is none.</summary>
        Task<string?> FindApplicationAsync(string number);
    }
}
