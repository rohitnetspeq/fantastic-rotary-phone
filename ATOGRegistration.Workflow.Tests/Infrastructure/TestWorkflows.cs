using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Tests.Infrastructure
{
    public static class TestWorkflows
    {
        public const string Inspector1 = "insp1";
        public const string Inspector2 = "insp2";
        public const string InspectorOtherBlock = "insp-other";
        public const string Swo = "swo1";
        public const string Hq1 = "hq1";
        public const string Hq2 = "hq2";
        public const string Applicant = "citizen1";

        /// <param name="rolePrefix">"ATOGRegistration " for the sample workflows (docs/workflow-samples), whose roles carry the
        /// prefixed names created on Sikkim GO; Citizen is never prefixed.</param>
        public static void AddStandardUsers(FakeDirectory directory, string rolePrefix = "")
        {
            directory
                .AddUser(Inspector1, rolePrefix + "Inspectors", WfZoneLevel.Block, 1)
                .AddUser(Inspector2, rolePrefix + "Inspectors", WfZoneLevel.Block, 1)
                .AddUser(InspectorOtherBlock, rolePrefix + "Inspectors", WfZoneLevel.Block, 2)
                .AddUser(Swo, rolePrefix + "SWO", WfZoneLevel.District, 10)
                .AddUser(Hq1, rolePrefix + "HQ Official", WfZoneLevel.State, 0, "Workflow.Task.Act")
                .AddUser(Hq2, rolePrefix + "HQ Official", WfZoneLevel.State, 0, "Workflow.Task.Act")
                .AddUser(Applicant, "Citizen");
        }

        /// <summary>
        /// Block verification → District verification → HQ approval → payment → licence generation → done.
        /// Exercises every routing style: wired, sender, applicant, chooseStep, consult, transfer, wired skip-back.
        /// </summary>
        public const string ThreeLevelLicence = """
        {
          "schemaVersion": 1,
          "code": "TEST_SERVICE_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "lvl1", "type": "review", "name": "Block Verification",
              "params": {
                "assign": { "by": "role", "roles": ["Inspectors"], "zoneLevel": "Block", "strategy": "pool" },
                "slaHours": 72,
                "actions": [
                  { "key": "fwd",   "kind": "wired",     "label": "Verify & Forward" },
                  { "key": "toApp", "kind": "applicant", "label": "Return to Applicant", "remarks": true, "pickFields": true },
                  { "key": "rej",   "kind": "wired",     "label": "Reject", "remarks": true }
                ] } },
            { "id": "lvl2", "type": "review", "name": "District Verification",
              "params": {
                "assign": { "by": "role", "roles": ["SWO"], "zoneLevel": "District", "strategy": "direct" },
                "actions": [
                  { "key": "fwd",     "kind": "wired",   "label": "Forward to HQ" },
                  { "key": "back",    "kind": "sender",  "label": "Return to Sender", "remarks": true },
                  { "key": "toApp",   "kind": "applicant", "label": "Return to Applicant", "remarks": true },
                  { "key": "consult", "kind": "consult", "label": "Mark to Officer", "allowedRoles": ["HQ Official"] }
                ] } },
            { "id": "lvl3", "type": "review", "name": "HQ Final Approval",
              "params": {
                "assign": { "by": "permission", "permission": "Workflow.Task.Act", "roles": ["HQ Official"], "zoneLevel": "State", "strategy": "pool" },
                "actions": [
                  { "key": "approve",  "kind": "wired",      "label": "Approve", "finalApproval": true },
                  { "key": "toLvl1",   "kind": "wired",      "label": "Return to Block Inspector", "remarks": true },
                  { "key": "choose",   "kind": "chooseStep", "label": "Send to step...", "allowed": "visited" },
                  { "key": "transfer", "kind": "transfer",   "label": "Transfer" },
                  { "key": "rej",      "kind": "wired",      "label": "Reject", "remarks": true }
                ] } },
            { "id": "pay", "type": "waitForEvent", "name": "Payment Pending",
              "params": { "eventKey": "payment", "label": "Licence fee", "waitStatus": "ApprovedPaymentPending", "instructions": "Pay the fee." } },
            { "id": "gen", "type": "generateDocument", "name": "Generate Licence",
              "params": { "documentLabel": "Licence", "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" } } },
            { "id": "done", "type": "end", "name": "Completed", "params": { "outcome": "Completed" } },
            { "id": "rejected", "type": "end", "name": "Rejected", "params": { "outcome": "Rejected" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next",      "to": "lvl1" },
            { "from": "lvl1",    "output": "fwd",       "to": "lvl2" },
            { "from": "lvl1",    "output": "rej",       "to": "rejected" },
            { "from": "lvl2",    "output": "fwd",       "to": "lvl3" },
            { "from": "lvl3",    "output": "approve",   "to": "pay" },
            { "from": "lvl3",    "output": "toLvl1",    "to": "lvl1" },
            { "from": "lvl3",    "output": "rej",       "to": "rejected" },
            { "from": "pay",     "output": "done",      "to": "gen" },
            { "from": "gen",     "output": "generated", "to": "done" }
          ]
        }
        """;

        /// <summary>Condition routing: amount > 1000 goes to HQ review, otherwise straight to approved.</summary>
        public const string ConditionRouting = """
        {
          "code": "COND_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
            { "id": "check", "type": "condition", "name": "Large amount?",
              "params": { "cases": [ { "key": "large", "when": { "all": [ { "field": "data.amount", "op": "gt", "value": 1000 } ] } } ] } },
            { "id": "hq", "type": "review", "name": "HQ Review",
              "params": {
                "assign": { "by": "role", "roles": ["HQ Official"] },
                "actions": [ { "key": "ok", "kind": "wired", "label": "Approve", "finalApproval": true } ] } },
            { "id": "approved", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next",    "to": "check" },
            { "from": "check",   "output": "large",   "to": "hq" },
            { "from": "check",   "output": "default", "to": "approved" },
            { "from": "hq",      "output": "ok",      "to": "approved" }
          ]
        }
        """;
    }
}
