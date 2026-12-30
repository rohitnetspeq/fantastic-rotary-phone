using ATOGRegistration.Workflow.Models.Dtos.Adapters;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>Implemented by the host: exposes its forms so the designer can bind services and build conditions.</summary>
    public interface IWorkflowFormCatalog
    {
        Task<IReadOnlyList<LookupItem>> GetFormsAsync(CancellationToken cancellationToken = default);

        Task<IReadOnlyList<FormFieldInfo>> GetFieldsAsync(string formId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Report forms officers fill at a step (e.g. inspection report), for the step's form picker. Text may name who
        /// fills it. Default: every form.
        /// </summary>
        Task<IReadOnlyList<LookupItem>> GetStageFormsAsync(CancellationToken cancellationToken = default) => GetFormsAsync(cancellationToken);

        /// <summary>
        /// Roles that may fill a report form; a user needs one of them (as well as being the step's officer). Empty = any
        /// officer of the step. Null = not a report form (it is never filled at a step).
        /// </summary>
        Task<IReadOnlyList<string>?> GetStageFormRolesAsync(string formId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>?>(Array.Empty<string>());

        /// <summary>The applicant may see saved reports of this report form (e.g. an objection they must answer). Default: no.</summary>
        Task<bool> IsVisibleToApplicantAsync(string formId, CancellationToken cancellationToken = default) => Task.FromResult(false);

        /// <summary>
        /// The form's name and definition (e.g. SurveyJS JSON) to render a step's form; null when unknown.
        /// <paramref name="version"/> null = the latest published version (or the working copy of a form never published);
        /// a number = that published version, so a saved report always opens with the questions it was filled with.
        /// </summary>
        Task<FormSchema?> GetSchemaAsync(string formId, int? version = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<FormSchema?>(null);
    }
}
