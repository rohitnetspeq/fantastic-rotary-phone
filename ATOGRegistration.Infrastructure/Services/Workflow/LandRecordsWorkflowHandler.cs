using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>
    /// Cleaner way to run your own code for a button (sample 10 and sample 14): the button stays a plain workflow
    /// button and this handler reacts to its workflow.actionTaken event in the background worker (API). A failure
    /// is retried with back-off and finally left as DeadLetter in utblWfOutbox, so the officer is never blocked.
    /// </summary>
    public class LandRecordsWorkflowHandler : IWorkflowEventHandler
    {
        /// <summary>The workflows (codes), step and button this handler reacts to.</summary>
        private static readonly HashSet<string> WorkflowCodes = new(StringComparer.OrdinalIgnoreCase)
        {
            "SAMPLE_10_LAND_REGISTRATION",
            "SAMPLE_14_OWN_CODE_EVENT"
        };
        private const string NodeId = "roDb";
        private const string ActionKey = "updated";

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly ILandRecordsService _landRecords;
        private readonly ILogger<LandRecordsWorkflowHandler> _logger;

        public LandRecordsWorkflowHandler(ILandRecordsService landRecords, ILogger<LandRecordsWorkflowHandler> logger)
        {
            _landRecords = landRecords;
            _logger = logger;
        }

        public bool Handles(string eventType) => eventType == OutboxEvents.ActionTaken;

        public async Task HandleAsync(WorkflowOutboxEvent workflowEvent, CancellationToken cancellationToken = default)
        {
            var taken = JsonSerializer.Deserialize<ActionTakenPayload>(workflowEvent.PayloadJson, Json);
            if (taken == null || !WorkflowCodes.Contains(taken.WorkflowCode) || taken.NodeId != NodeId || taken.ActionKey != ActionKey)
                return;

            var result = await _landRecords.UpdateLandRecordsAsync(taken.SubjectId, taken.ActorId, taken.ActorName, "workflow event", cancellationToken);
            if (!result.IsSuccess)
                throw new InvalidOperationException($"Land records of {taken.SubjectNumber ?? taken.SubjectId} were not updated: {result.Message}");

            _logger.LogInformation("Land records of {Subject} updated after '{Action}' (event {EventId})",
                taken.SubjectNumber ?? taken.SubjectId, taken.ActionLabel, workflowEvent.Id);
        }
    }
}
