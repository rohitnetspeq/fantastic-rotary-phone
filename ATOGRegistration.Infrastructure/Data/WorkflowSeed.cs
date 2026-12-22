using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Data
{
    /// <summary>
    /// Seeds SDMIS's current application flow as workflow v1 and binds it to the SDMIS service with the engine
    /// switched OFF (utblWfServices.UseWorkflowEngine = 0), so behaviour only changes when an admin enables it.
    /// Idempotent: does nothing once the workflow/service exist.
    /// </summary>
    public static class WorkflowSeed
    {
        public const string ServiceCode = "SDMIS_APPLICATION";
        public const string WorkflowCode = "SDMIS_APPLICATION_WF";

        // Action keys used by the legacy "process workflow action" endpoint (Return / Approve / Convert / Reject)
        public const string ReturnActionKey = "return";
        public const string ApproveActionKey = "approve";
        public const string ConvertActionKey = "convert";
        public const string RejectActionKey = "reject";

        /// <summary>
        /// Inspector submits → SWO (same block) reviews: Approve, Return to Inspector for correction, or Reject.
        /// Remarks are required, as in the current screen. On an approved Form B, Inspectors get "Convert Form B to
        /// Form A": it opens the existing convert page, which takes over; saving there records the action and the
        /// application stays approved.
        /// </summary>
        private const string DefinitionJson = """
        {
          "schemaVersion": 1,
          "code": "SDMIS_APPLICATION_WF",
          "nodes": [
            { "id": "submitted", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "swo_review", "type": "review", "name": "SWO Review",
              "params": {
                "assign": { "by": "role", "roles": ["SWO"], "zoneLevel": "Block", "strategy": "pool" },
                "formAccess": "readOnly",
                "actions": [
                  { "key": "approve", "kind": "wired",     "label": "Approve", "style": "primary", "remarks": true, "finalApproval": true },
                  { "key": "return",  "kind": "applicant", "label": "Return for Correction", "style": "warning", "remarks": true },
                  { "key": "reject",  "kind": "wired",     "label": "Reject", "style": "danger", "remarks": true }
                ] } },
            { "id": "approved", "type": "end", "name": "Approved", "params": {
                "outcome": "Approved",
                "afterEndActions": [
                  { "key": "convert", "label": "Convert Form B to Form A", "behaviour": "openPage", "style": "warning",
                    "pageUrl": "/Forms/ConvertFormBToA?applicationId={subjectId}&formid={formId}",
                    "roles": ["Inspectors"],
                    "condition": { "all": [
                      { "field": "subject.formName", "op": "eq", "value": "Form B" },
                      { "field": "subject.isConverted", "op": "eq", "value": "false" } ] } }
                ] } },
            { "id": "rejected", "type": "end", "name": "Rejected", "params": { "outcome": "Rejected" } }
          ],
          "connections": [
            { "from": "submitted",  "output": "next",    "to": "swo_review" },
            { "from": "swo_review", "output": "approve", "to": "approved" },
            { "from": "swo_review", "output": "reject",  "to": "rejected" }
          ]
        }
        """;

        public static async Task InitializeAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(WorkflowSeed));
            var db = scope.ServiceProvider.GetRequiredService<WorkflowDbContext>();
            var definitions = scope.ServiceProvider.GetRequiredService<IWorkflowDefinitionService>();
            var services = scope.ServiceProvider.GetRequiredService<IWorkflowServiceCatalog>();
            var system = WorkflowActor.System;

            try
            {
                if (!await db.utblWfDefinitions.AnyAsync(d => d.Code == WorkflowCode))
                {
                    var created = await definitions.CreateAsync(new CreateDefinitionRequest
                    {
                        Code = WorkflowCode,
                        Name = "SDMIS Application",
                        Description = "Inspector submits; SWO of the same block approves, returns for correction, converts Form B to Form A, or rejects.",
                        DefinitionJson = DefinitionJson
                    }, system);

                    var published = created.Success ? await definitions.PublishAsync(created.Data!.Id, system) : created;
                    if (!published.Success)
                    {
                        logger.LogError("SDMIS workflow seed failed: {Message}", published.Message);
                        return;
                    }
                }

                if (!await db.utblWfServices.AnyAsync(s => s.Code == ServiceCode))
                {
                    var service = await services.CreateAsync(new SaveServiceRequest
                    {
                        Code = ServiceCode,
                        Name = "SDMIS Application",
                        Description = "All SDMIS form-builder applications (no form binding = default service).",
                        WorkflowCode = WorkflowCode,
                        ApplicantType = WfApplicantType.Official,
                        UseWorkflowEngine = false,
                        IsActive = true
                    }, system);

                    if (!service.Success)
                        logger.LogError("SDMIS workflow service seed failed: {Message}", service.Message);
                }
            }
            catch (Exception ex)
            {
                // Never block API startup because of the seed
                logger.LogError(ex, "SDMIS workflow seed failed");
            }
        }
    }
}
