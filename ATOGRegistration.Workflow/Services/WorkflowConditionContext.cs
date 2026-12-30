using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// What conditions can read: "data.*" (form data), "subject.*" (record fields and host properties),
    /// "instance.*", "vars.*", "events.*" (events the web application reported, e.g. events.payment) and "applicant.*"
    /// (the applicant's posting: unit, parentUnit, designation, designationLevel…), "jurisdiction.&lt;level code&gt;" (the
    /// application's value of each level, as the form holds it, and jurisdiction.&lt;code&gt;Name) and "reports.&lt;formId&gt;.*" (the latest
    /// answers of the report forms officers saved) and "actions.&lt;key&gt;" (buttons taken at the current step since it
    /// was entered). Shared by step conditions and action visibility so both see the same
    /// values.
    /// </summary>
    internal static class WorkflowConditionContext
    {
        public static JsonElement Build(utblWfInstance instance, WorkflowState state, WorkflowSubject? subject, JsonObject? applicant = null,
            JsonObject? jurisdiction = null)
        {
            JsonNode? data = null;
            if (!string.IsNullOrWhiteSpace(subject?.DataJson))
                data = JsonNode.Parse(subject.DataJson);

            var subjectNode = new JsonObject
            {
                ["id"] = instance.SubjectId,
                ["number"] = instance.SubjectNumber,
                ["districtId"] = instance.DistrictID,
                ["blockId"] = instance.BlockID,
                ["gpuId"] = instance.GPUID,
                ["applicantUserId"] = instance.ApplicantUserId
            };
            foreach (var property in subject?.Properties ?? new Dictionary<string, string?>())
                subjectNode.TryAdd(property.Key, property.Value);

            var context = new JsonObject
            {
                ["data"] = data ?? new JsonObject(),
                ["subject"] = subjectNode,
                ["instance"] = new JsonObject
                {
                    ["isApproved"] = instance.IsApproved,
                    ["status"] = instance.Status.ToString()
                },
                ["vars"] = JsonSerializer.SerializeToNode(state.Vars),
                ["events"] = Events(state),
                ["applicant"] = applicant?.DeepClone() ?? new JsonObject(),
                ["jurisdiction"] = jurisdiction?.DeepClone() ?? new JsonObject(),
                ["reports"] = JsonSerializer.SerializeToNode(state.Reports),
                ["actions"] = TakenActions(state)
            };
            return JsonSerializer.SerializeToElement(context);
        }

        /// <summary>No condition means the action is always offered.</summary>
        public static bool Allows(ConditionExpression? condition, Func<JsonElement> context) =>
            condition == null || IsEmpty(condition) || ConditionEvaluator.Evaluate(condition, context());

        public static bool IsEmpty(ConditionExpression? c) =>
            c == null || (c.All == null && c.Any == null && string.IsNullOrWhiteSpace(c.Field));

        /// <summary>actions.&lt;key&gt; = true for every button taken at the step the application is at (since it arrived).</summary>
        private static JsonObject TakenActions(WorkflowState state)
        {
            var actions = new JsonObject();
            foreach (var key in state.TakenActions.Keys)
                actions[key] = true;
            return actions;
        }

        /// <summary>events.&lt;key&gt; = true for every event reported on the application.</summary>
        private static JsonObject Events(WorkflowState state)
        {
            var events = new JsonObject();
            foreach (var key in state.Events.Keys)
                events[key] = true;
            return events;
        }
    }
}
