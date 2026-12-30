using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Connects the existing SDMIS application screens to the workflow engine. Applications without a workflow
    /// instance keep the legacy behaviour, so the engine can be enabled per service without a big-bang switch.
    /// </summary>
    public interface IApplicationWorkflowBridge
    {
        /// <summary>
        /// Call after a final submit (new application or draft finalised, or a correction resubmitted).
        /// Starts the workflow when the service has the engine enabled, or resubmits a returned application.
        /// </summary>
        Task<Result> OnFinalSubmitAsync(string applicationId, string formDefinitionId, string userId);

        /// <summary>
        /// Routes Approve/Return/Convert/Reject through the engine when the application has a workflow.
        /// Returns null when the application is not workflow-managed (caller uses the legacy logic).
        /// </summary>
        Task<Result?> TryProcessActionAsync(ApplicationActionRequestDto request, string userId);

        /// <summary>
        /// Workflow status of the given applications and whether the user has a task on each, keyed by application id.
        /// Applications without a workflow are left out. With <paramref name="includeActions"/> the buttons the user may
        /// press are filled in too (one extra lookup per application with a task, so pass only the visible page).
        /// </summary>
        Task<IReadOnlyDictionary<string, ApplicationWorkflowInfoDto>> GetListInfoAsync(IReadOnlyCollection<string> applicationIds, string userId, bool includeActions);

        /// <summary>
        /// A host page opened by an "open page" workflow action (e.g. Convert Form B to Form A) finished its own work:
        /// record it in the workflow history. Does nothing for applications without a workflow.
        /// </summary>
        Task<Result> CompletePageActionAsync(string applicationId, string actionKey, string? remarks, string userId);

        /// <summary>
        /// Before a page opened by an after-end action saves the form: the action must still be offered to the user. For
        /// an "edit" action, the questions it may change (Data; null: the page may change any).
        /// </summary>
        Task<Result<PageActionScopeDto>> GetPageActionScopeAsync(string applicationId, string actionKey, string userId);

        /// <summary>
        /// The application form was saved: the answers that changed go into the workflow history ("Changed details"),
        /// e.g. a correction, information provided at a later step, or an officer's edits. Does nothing for
        /// applications without a workflow or when nothing changed.
        /// </summary>
        Task RecordChangesAsync(string applicationId, string formDefinitionId, string? oldDataJson, string newDataJson, string userId);

        /// <summary>
        /// What the workflow panel shows the user on a review page. Data is null when the application is not
        /// workflow-managed (the page keeps its legacy buttons). <paramref name="formId"/> resolves field titles.
        /// </summary>
        Task<Result<WorkflowPanelDto?>> GetPanelAsync(string applicationId, string? formId, string userId);

        /// <summary>
        /// The application is with this user (its applicant) to change nothing but the fee, e.g. upload another bank
        /// receipt: the form's answers stay as they are.
        /// </summary>
        Task<bool> IsPaymentOnlyReturnAsync(string applicationId, string userId);
    }
}
