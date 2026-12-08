using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Sample of "your own code behind a workflow button": the land records update after RO presses "Database
    /// updated" (workflow samples 10, 13 and 14). Two ways to call it, see docs/workflow_custom_actions.md:
    /// <list type="bullet">
    /// <item>Simple: the button's own API endpoint (LandRecordsController) takes the action, then calls this.</item>
    /// <item>Cleaner: the button is a plain one; LandRecordsWorkflowHandler calls this when the
    /// workflow.actionTaken event for it is processed.</item>
    /// </list>
    /// </summary>
    public interface ILandRecordsService
    {
        /// <summary>
        /// Writes the registered property to the land records. Safe to call more than once for the same application
        /// (retries, repeated events): the second call does nothing.
        /// </summary>
        Task<Result> UpdateLandRecordsAsync(string applicationId, string? userId, string? userName, string via, CancellationToken cancellationToken = default);
    }
}
