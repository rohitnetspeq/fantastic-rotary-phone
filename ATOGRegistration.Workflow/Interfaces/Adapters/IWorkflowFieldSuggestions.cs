using ATOGRegistration.Workflow.Models.Dtos.Graph;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional, implemented by the host: works out the suggested answers of an officer form (ReviewParams
    /// .StageFormSuggestions, ActionDefinition.Suggestions) from its formulas, with what the host knows about the
    /// application (its answers, earlier licences, renewal lateness, fees). Without it suggestions are not offered.
    /// </summary>
    public interface IWorkflowFieldSuggestions
    {
        /// <summary>
        /// The value per question (null or missing: no suggestion). A formula that cannot be worked out is left out
        /// (and logged by the host), never failing the page.
        /// </summary>
        Task<IReadOnlyDictionary<string, JsonNode?>> SuggestAsync(WorkflowSuggestionContext context, CancellationToken cancellationToken = default);
    }

    public class WorkflowSuggestionContext
    {
        public Guid InstanceId { get; init; }
        public string SubjectId { get; init; } = string.Empty;
        public string ServiceCode { get; init; } = string.Empty;

        /// <summary>The officer form the suggestions are for.</summary>
        public string FormId { get; init; } = string.Empty;
        public IReadOnlyList<FieldSuggestion> Suggestions { get; init; } = Array.Empty<FieldSuggestion>();

        /// <summary>The latest saved answers of each report form of the application, by form id.</summary>
        public IReadOnlyDictionary<string, JsonElement> Reports { get; init; } = new Dictionary<string, JsonElement>();

        /// <summary>The officer the form opens for.</summary>
        public string? UserId { get; init; }
    }
}
