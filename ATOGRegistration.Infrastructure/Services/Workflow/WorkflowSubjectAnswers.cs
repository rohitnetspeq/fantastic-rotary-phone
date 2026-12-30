using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>
    /// Sets answers in the application's latest form submission through udspFormSubmissionUpdate, like any other edit
    /// of the form, so the application's copied columns (name, district, block, GPU, age, gender, disability type) and
    /// the audit log follow. Runs inside the engine's transaction.
    /// </summary>
    public class WorkflowSubjectAnswers : IWorkflowSubjectAnswers
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly IIPAddressService _ipService;

        public WorkflowSubjectAnswers(ApplicationDbContext dbContext, IIPAddressService ipService)
        {
            _dbContext = dbContext;
            _ipService = ipService;
        }

        public async Task ApplyAnswersAsync(string subjectId, IReadOnlyList<SubjectFieldValue> values, WorkflowActor actor, DbTransaction? transaction,
            CancellationToken cancellationToken = default)
        {
            if (values.Count == 0)
                return;

            if (transaction == null)
            {
                await ApplyAsync(_dbContext, subjectId, values, actor, cancellationToken);
                return;
            }

            // Write through the engine's connection/transaction so both commit or roll back together
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(transaction.Connection!)
                .Options;

            await using var transactionalContext = new ApplicationDbContext(options);
            await transactionalContext.Database.UseTransactionAsync(transaction, cancellationToken);
            await ApplyAsync(transactionalContext, subjectId, values, actor, cancellationToken);
        }

        private async Task ApplyAsync(ApplicationDbContext dbContext, string subjectId, IReadOnlyList<SubjectFieldValue> values, WorkflowActor actor,
            CancellationToken cancellationToken)
        {
            // Read inside the transaction: the status the workflow has just set is the one passed back to the procedure
            var application = await dbContext.utblFormBuilderApplications
                .AsNoTracking()
                .Where(a => a.Id == subjectId)
                .Select(a => new { a.ApplicationType, a.Status, a.SurveyID, a.IsConverted, a.CreatedById, a.LastModifiedById })
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "The application to set form answers on was not found.");
            var submission = await dbContext.utblFormBuilderFormSubmissions
                .AsNoTracking()
                .Where(s => s.ApplicationId == subjectId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => new { s.Id, s.FormDefinitionId, s.DataJson, s.SubmittedById, s.SubmittedOn })
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, "The application has no form data to set answers in.");

            var data = (string.IsNullOrWhiteSpace(submission.DataJson) ? null : JsonNode.Parse(submission.DataJson) as JsonObject)
                ?? new JsonObject();
            foreach (var value in values)
            {
                var node = ToNode(value.Value);
                if (node == null)
                    data.Remove(value.Field);
                else
                    data[value.Field] = node;
            }

            // System steps (waiting periods, deadlines) have no actor: the last person who changed the application
            var userId = actor.UserId ?? application.LastModifiedById ?? application.CreatedById;
            var ipAddress = actor.IPAddress;
            if (string.IsNullOrEmpty(ipAddress))
            {
                var ip = await _ipService.GetIPAddress();
                ipAddress = ip.IsSuccess && !string.IsNullOrEmpty(ip.Data) ? ip.Data : "0.0.0.0";
            }

            var result = await dbContext.SPMessages.FromSqlRaw(
                "udspFormSubmissionUpdate @SubmissionID, @AppID, @AppType, @FormDefinitionId, @Status, @SurveyID, @IsConverted, @FormJson, @UserID, @IPAddress",
                new SqlParameter("@SubmissionID", submission.Id),
                new SqlParameter("@AppID", subjectId),
                new SqlParameter("@AppType", application.ApplicationType),
                new SqlParameter("@FormDefinitionId", submission.FormDefinitionId),
                new SqlParameter("@Status", application.Status),
                new SqlParameter("@SurveyID", (object?)application.SurveyID ?? DBNull.Value),
                new SqlParameter("@IsConverted", application.IsConverted),
                new SqlParameter("@FormJson", data.ToJsonString()),
                new SqlParameter("@UserID", userId),
                new SqlParameter("@IPAddress", ipAddress)).ToListAsync(cancellationToken);

            var message = result.FirstOrDefault();
            if (message == null || message.Code != 0 || message.Message?.StartsWith("Success", StringComparison.OrdinalIgnoreCase) != true)
                throw new WorkflowException(WorkflowErrorCode.InvalidState, "The form answers could not be saved: " + (message?.Message ?? "no reply from the database."));

            // The procedure also stamps the editor as submitter; the workflow only changed answers, so the original
            // submission is put back (who changed it is in LastModifiedById / LastModifiedOn)
            await dbContext.utblFormBuilderFormSubmissions
                .Where(s => s.Id == submission.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.SubmittedById, submission.SubmittedById)
                    .SetProperty(x => x.SubmittedOn, submission.SubmittedOn), cancellationToken);
        }

        /// <summary>Form answers as the form builder stores them: dates as yyyy-MM-dd, date-times as local yyyy-MM-ddTHH:mm.</summary>
        private static JsonNode? ToNode(object? value) => value switch
        {
            null => null,
            JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
            JsonElement element => JsonNode.Parse(element.GetRawText()),
            DateTime date when date.TimeOfDay == TimeSpan.Zero && date.Kind != DateTimeKind.Utc
                => JsonValue.Create(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            DateTime date => JsonValue.Create((date.Kind == DateTimeKind.Utc ? date.ToLocalTime() : date)
                .ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture)),
            string text => JsonValue.Create(text),
            _ => JsonSerializer.SerializeToNode(value)
        };
    }
}
