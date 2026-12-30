using ATOGRegistration.Application.DTOs;
using System.Text.Json;

namespace ATOGRegistration.Web.HtmlHelpers
{
    /// <summary>Rendering helpers for workflow buttons in the applications list and the workflow panel.</summary>
    public static class WorkflowHtml
    {
        /// <summary>Task types, as numbered by <see cref="ApplicationWorkflowInfoDto.TaskType"/>.</summary>
        public const int OfficialTask = 1, ApplicantTask = 2, ExternalTask = 3, GenerateTask = 4;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        /// <summary>The action as camelCase JSON for a data-action attribute (Razor HTML-encodes it).</summary>
        public static string ActionJson(object action) => JsonSerializer.Serialize(action, JsonOptions);

        /// <summary>The "mark document generated" button of a generation step, shaped like a workflow action.</summary>
        public static ApplicationWorkflowActionDto GenerateAction(string? documentLabel, WorkflowCustomHandlingDto? custom = null) => new()
        {
            Key = "generated",
            Kind = "generate",
            Label = $"Mark {(string.IsNullOrWhiteSpace(documentLabel) ? "certificate" : documentLabel)} generated",
            Custom = custom
        };

        public static string ButtonCss(ApplicationWorkflowActionDto action) => action.Style switch
        {
            "primary" => "btn-primary-purple",
            "secondary" => "btn-outline-secondary",
            "warning" => "btn-outline-warning",
            "danger" => "btn-outline-danger",
            _ => action.FinalApproval ? "btn-success" : "btn-outline-primary"
        };

        /// <summary>Text colour for the same action as a dropdown item.</summary>
        public static string ItemCss(ApplicationWorkflowActionDto action) =>
            action.Style == "danger" ? "text-danger" : action.FinalApproval ? "text-success" : string.Empty;

        /// <summary>Applicant correction tasks offer "Resubmit without changes" next to the edit link.</summary>
        public static string Label(ApplicationWorkflowActionDto action, int? taskType, bool hasEditLink) =>
            taskType == ApplicantTask && action.Kind == "resubmit" && hasEditLink ? "Resubmit without changes" : action.Label;
    }
}
