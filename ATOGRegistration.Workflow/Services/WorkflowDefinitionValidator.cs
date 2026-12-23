using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using System.Text.Json;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>Structural and per-step validation of a workflow graph. Errors block publishing.</summary>
    public class WorkflowDefinitionValidator
    {
        private static readonly HashSet<string> AutomaticTypes = new()
        {
            NodeTypes.ApplicationSubmitted, NodeTypes.Condition, NodeTypes.Notify
        };

        private readonly WorkflowNodeHandlerRegistry _handlers;

        public WorkflowDefinitionValidator(WorkflowNodeHandlerRegistry handlers)
        {
            _handlers = handlers;
        }

        public ValidationResultDto Validate(string definitionJson)
        {
            WorkflowGraph? graph;
            try
            {
                graph = WorkflowJson.Deserialize<WorkflowGraph>(definitionJson);
            }
            catch (JsonException ex)
            {
                return new ValidationResultDto { Issues = { ValidationIssue.Error($"The workflow JSON is invalid: {ex.Message}") } };
            }

            if (graph == null)
                return new ValidationResultDto { Issues = { ValidationIssue.Error("The workflow is empty.") } };

            return Validate(new CompiledWorkflow(Guid.Empty, graph.Code, 0, graph));
        }

        public ValidationResultDto Validate(CompiledWorkflow workflow)
        {
            var result = new ValidationResultDto();
            var issues = result.Issues;
            var graph = workflow.Graph;

            foreach (var node in graph.Nodes.Where(n => string.IsNullOrWhiteSpace(n.Id)))
                issues.Add(ValidationIssue.Error($"Step '{node.Name}' has no id."));

            foreach (var duplicate in graph.Nodes.GroupBy(n => n.Id).Where(g => g.Count() > 1))
                issues.Add(ValidationIssue.Error($"Step id '{duplicate.Key}' is used by more than one step.", duplicate.Key));

            var triggers = graph.Nodes.Count(n => n.Type == NodeTypes.ApplicationSubmitted);
            if (triggers != 1)
                issues.Add(ValidationIssue.Error($"The workflow must have exactly one 'Application Submitted' step (found {triggers})."));

            if (!graph.Nodes.Any(n => n.Type == NodeTypes.End))
                issues.Add(ValidationIssue.Error("The workflow needs at least one End step."));

            var sideSteps = SideEffectSteps(workflow);

            foreach (var node in workflow.Nodes)
            {
                if (string.IsNullOrWhiteSpace(node.Name))
                    issues.Add(ValidationIssue.Warning("A step has no name.", node.Id));

                var handler = _handlers.Find(node.Type);
                if (handler == null)
                {
                    issues.Add(ValidationIssue.Error($"'{node.Name}' has unknown step type '{node.Type}'.", node.Id));
                    continue;
                }

                try
                {
                    issues.AddRange(handler.Validate(node, workflow));
                    ValidateButtonOrder(node, node.Type == NodeTypes.WaitForEvent
                        ? WorkflowJson.ReadParams<WaitForEventParams>(node.Params).OfficerActions : handler.GetActions(node), issues);
                }
                catch (JsonException ex)
                {
                    issues.Add(ValidationIssue.Error($"'{node.Name}': settings are invalid ({ex.Message}).", node.Id));
                    continue;
                }

                // Every required output must be connected; a Notify / Update Fields step that only runs as a side
                // effect may end its chain there
                foreach (var output in handler.GetOutputs(node).Distinct())
                {
                    if (sideSteps.Contains(node.Id) && output == OutputKeys.Next)
                        continue;
                    if (workflow.FindTarget(node.Id, output) == null)
                        issues.Add(ValidationIssue.Error($"'{node.Name}': output '{output}' is not connected to a step.", node.Id));
                }
            }

            ValidateConnections(workflow, issues);
            ValidateSideEffects(workflow, sideSteps, issues);
            ValidateNotifications(workflow, issues);

            if (issues.Any(i => i.Severity == ValidationSeverity.Error))
                return result; // graph analysis below assumes a structurally sound graph

            ValidateReachability(workflow, sideSteps, issues);
            ValidateAutomaticLoops(workflow, issues);
            ValidateApprovalGates(workflow, issues);

            return result;
        }

        /// <summary>The workflow's own notifications on events (WorkflowGraph.Notifications).</summary>
        private static void ValidateNotifications(CompiledWorkflow workflow, List<ValidationIssue> issues)
        {
            var rules = workflow.Graph.Notifications ?? new List<WorkflowEventNotification>();
            for (var i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                var name = "Workflow notification " + (string.IsNullOrWhiteSpace(rule.Name) ? (i + 1).ToString() : $"'{rule.Name.Trim()}'");
                if (rule.Events.Count == 0)
                    issues.Add(ValidationIssue.Error($"{name}: choose when it is sent."));
                foreach (var unknown in rule.Events.Where(e => !WorkflowEvents.All.Contains(e)))
                    issues.Add(ValidationIssue.Error($"{name}: unknown event '{unknown}'."));
                foreach (var missing in rule.NodeIds.Where(id => workflow.FindNode(id) == null))
                    issues.Add(ValidationIssue.Error($"{name}: step '{missing}' no longer exists."));
                if (rule.Messages.Count == 0)
                    issues.Add(ValidationIssue.Error($"{name}: add a message."));
                for (var m = 0; m < rule.Messages.Count; m++)
                    issues.AddRange(Handlers.NotifyHandler.ValidateMessage(rule.Messages[m],
                        rule.Messages.Count == 1 ? name.Replace("'", "") : $"{name.Replace("'", "")} → message {m + 1}", null, workflow, forEvents: true));
            }
        }

        private void ValidateConnections(CompiledWorkflow workflow, List<ValidationIssue> issues)
        {
            foreach (var connection in workflow.Graph.Connections)
            {
                var from = workflow.FindNode(connection.From);
                if (from == null)
                {
                    issues.Add(ValidationIssue.Error($"A connection starts from missing step '{connection.From}'."));
                    continue;
                }

                if (workflow.FindNode(connection.To) == null)
                    issues.Add(ValidationIssue.Error($"'{from.Name}': connection '{connection.Output}' points to missing step '{connection.To}'.", from.Id));

                var handler = _handlers.Find(from.Type);
                if (handler != null)
                {
                    var outputs = handler.GetOutputs(from).Concat(handler.GetOptionalOutputs(from)).Concat(handler.Describe().StaticOutputs);
                    if (!outputs.Contains(connection.Output))
                        issues.Add(ValidationIssue.Error($"'{from.Name}' has no output named '{connection.Output}'.", from.Id));
                }
            }

            foreach (var duplicate in workflow.Graph.Connections.GroupBy(c => (c.From, c.Output)).Where(g => g.Count() > 1))
                issues.Add(ValidationIssue.Error($"Output '{duplicate.Key.Output}' of step '{duplicate.Key.From}' has more than one connection.", duplicate.Key.From));
        }

        /// <summary>Steps reached through optional outputs (side effects), following their "next" connections.</summary>
        private HashSet<string> SideEffectSteps(CompiledWorkflow workflow)
        {
            var steps = new HashSet<string>();
            var queue = new Queue<string>();
            foreach (var node in workflow.Nodes)
            {
                var handler = _handlers.Find(node.Type);
                if (handler == null)
                    continue;
                foreach (var output in handler.GetOptionalOutputs(node))
                {
                    var target = workflow.FindTarget(node.Id, output);
                    if (target != null && steps.Add(target))
                        queue.Enqueue(target);
                }
            }
            while (queue.Count > 0)
            {
                var id = queue.Dequeue();
                if (workflow.FindNode(id)?.Type is not (NodeTypes.Notify or NodeTypes.UpdateFields))
                    continue;
                var next = workflow.FindTarget(id, OutputKeys.Next);
                if (next != null && steps.Add(next))
                    queue.Enqueue(next);
            }
            return steps;
        }

        /// <summary>Side-effect arrows may only lead to Notify / Update Fields steps that are not on the main path.</summary>
        private void ValidateSideEffects(CompiledWorkflow workflow, HashSet<string> sideSteps, List<ValidationIssue> issues)
        {
            foreach (var id in sideSteps)
            {
                var node = workflow.FindNode(id);
                if (node == null)
                    continue;
                if (node.Type is not (NodeTypes.Notify or NodeTypes.UpdateFields))
                {
                    issues.Add(ValidationIssue.Error($"'{node.Name}': an \"also do\" arrow (from an action that is not wired, or from an End) can only lead to Notify or Update Fields steps.", node.Id));
                    continue;
                }

                // Also entered from the main path (a required output or a wired action) would mix the two
                var fromMainPath = workflow.Graph.Connections.Any(c => c.To == id && !sideSteps.Contains(c.From) && !IsOptionalOutput(workflow, c.From, c.Output));
                if (fromMainPath)
                    issues.Add(ValidationIssue.Error($"'{node.Name}': runs as an \"also do\" step, so it cannot also be on the main path. Use a separate Notify step.", node.Id));
            }
        }

        private bool IsOptionalOutput(CompiledWorkflow workflow, string nodeId, string output)
        {
            var node = workflow.FindNode(nodeId);
            var handler = node == null ? null : _handlers.Find(node.Type);
            return handler != null && handler.GetOptionalOutputs(node!).Contains(output);
        }

        /// <summary>Unreachable steps are warnings; steps that can never reach an End are errors.</summary>
        private void ValidateReachability(CompiledWorkflow workflow, HashSet<string> sideSteps, List<ValidationIssue> issues)
        {
            if (workflow.Trigger == null)
                return;

            var edges = BuildEdges(workflow, includeFinalApproval: true);
            var reachable = Traverse(workflow.Trigger.Id, edges);

            foreach (var node in workflow.Nodes.Where(n => !reachable.Contains(n.Id)))
                issues.Add(ValidationIssue.Warning($"'{node.Name}' can never be reached.", node.Id));

            var ends = workflow.Nodes.Where(n => n.Type == NodeTypes.End).Select(n => n.Id).ToHashSet();
            foreach (var node in workflow.Nodes.Where(n => reachable.Contains(n.Id) && !ends.Contains(n.Id) && !sideSteps.Contains(n.Id)))
            {
                if (!Traverse(node.Id, edges).Overlaps(ends))
                    issues.Add(ValidationIssue.Error($"'{node.Name}' has no path to an End step.", node.Id));
            }
        }

        /// <summary>A loop made only of automatic steps would spin forever.</summary>
        /// <summary>
        /// Buttons that wait for other buttons of the step (actions.&lt;key&gt; in "Show only when" / "Enabled only when"):
        /// a button that is not on the step is never taken, and buttons waiting for each other are never offered.
        /// </summary>
        private static void ValidateButtonOrder(WorkflowNode node, IReadOnlyList<ActionDefinition> actions, List<ValidationIssue> issues)
        {
            if (actions.Count == 0)
                return;
            var keys = actions.Select(a => a.Key).Where(k => !string.IsNullOrWhiteSpace(k)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var waits = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var action in actions.Where(a => !string.IsNullOrWhiteSpace(a.Key)))
            {
                var required = new List<string>();
                var referenced = new List<string>();
                foreach (var condition in new[] { action.Condition, action.EnabledWhen })
                    CollectButtonWaits(condition, true, required, referenced);

                foreach (var missing in referenced.Where(k => !keys.Contains(k)).Distinct(StringComparer.OrdinalIgnoreCase))
                    issues.Add(ValidationIssue.Warning($"'{node.Name}': '{action.Label}' checks button '{missing}', which is not on this step "
                        + "(removed or renamed?); it is never taken here.", node.Id));
                waits[action.Key] = required.Where(keys.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }

            // A button waiting (directly or through others) for itself is never offered
            var stuck = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var start in waits.Keys)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var pending = new Stack<string>(waits[start]);
                while (pending.Count > 0)
                {
                    var key = pending.Pop();
                    if (string.Equals(key, start, StringComparison.OrdinalIgnoreCase))
                    {
                        stuck.Add(start);
                        break;
                    }
                    if (seen.Add(key) && waits.TryGetValue(key, out var next))
                        foreach (var k in next)
                            pending.Push(k);
                }
            }
            if (stuck.Count > 0)
                issues.Add(ValidationIssue.Error($"'{node.Name}': these buttons wait for each other, so none of them is ever offered: "
                    + string.Join(", ", actions.Where(a => stuck.Contains(a.Key)).Select(a => a.Label)) + ".", node.Id));
        }

        /// <summary>
        /// Buttons a condition checks (actions.&lt;key&gt;); <paramref name="required"/>: those it cannot hold without
        /// ("has a value" / = true, not inside an "any" group).
        /// </summary>
        private static void CollectButtonWaits(ConditionExpression? condition, bool mandatory, List<string> required, List<string> referenced)
        {
            if (condition == null)
                return;
            foreach (var child in condition.All ?? new())
                CollectButtonWaits(child, mandatory, required, referenced);
            foreach (var child in condition.Any ?? new())
                CollectButtonWaits(child, mandatory && condition.Any!.Count == 1, required, referenced);

            const string prefix = "actions.";
            if (condition.Field?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) != true || condition.Field.Length == prefix.Length)
                return;
            var key = condition.Field[prefix.Length..];
            referenced.Add(key);
            var op = (condition.Op ?? "eq").Trim();
            var taken = op == "notEmpty" || (op == "eq" && condition.Value is { } v
                && (v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.String && string.Equals(v.GetString(), "true", StringComparison.OrdinalIgnoreCase))));
            if (mandatory && taken)
                required.Add(key);
        }

        private static void ValidateAutomaticLoops(CompiledWorkflow workflow, List<ValidationIssue> issues)
        {
            var automatic = workflow.Nodes.Where(n => AutomaticTypes.Contains(n.Type)).Select(n => n.Id).ToHashSet();
            var state = new Dictionary<string, int>(); // 0 = unvisited, 1 = in progress, 2 = done

            bool HasCycle(string id)
            {
                state[id] = 1;
                foreach (var next in workflow.Outgoing(id).Select(c => c.To).Where(automatic.Contains))
                {
                    var s = state.GetValueOrDefault(next);
                    if (s == 1 || (s == 0 && HasCycle(next)))
                        return true;
                }
                state[id] = 2;
                return false;
            }

            foreach (var id in automatic.Where(id => state.GetValueOrDefault(id) == 0))
            {
                if (HasCycle(id))
                {
                    issues.Add(ValidationIssue.Error("Automatic steps (conditions/notifications) form a loop with no officer or applicant step.", id));
                    return;
                }
            }
        }

        /// <summary>Certificate generation must only be reachable after a Final Approval action.</summary>
        private void ValidateApprovalGates(CompiledWorkflow workflow, List<ValidationIssue> issues)
        {
            if (workflow.Trigger == null)
                return;

            var reachableWithoutApproval = Traverse(workflow.Trigger.Id, BuildEdges(workflow, includeFinalApproval: false));

            foreach (var node in workflow.Nodes.Where(n =>
                n.Type == NodeTypes.GenerateDocument && reachableWithoutApproval.Contains(n.Id)))
            {
                issues.Add(ValidationIssue.Error($"'{node.Name}' can be reached without a Final Approval action. Mark the approving action as final approval.", node.Id));
            }
        }

        /// <summary>Edges = drawn connections plus dynamic routes (chooseStep targets, resubmit overrides).</summary>
        private Dictionary<string, HashSet<string>> BuildEdges(CompiledWorkflow workflow, bool includeFinalApproval)
        {
            var edges = workflow.Nodes.ToDictionary(n => n.Id, _ => new HashSet<string>());

            foreach (var node in workflow.Nodes)
            {
                var handler = _handlers.Find(node.Type);
                var actions = handler?.GetActions(node) ?? Array.Empty<ActionDefinition>();
                var finalApprovalKeys = actions.Where(a => a.FinalApproval).Select(a => a.Key).ToHashSet();

                foreach (var connection in workflow.Outgoing(node.Id))
                {
                    if (!includeFinalApproval && finalApprovalKeys.Contains(connection.Output))
                        continue;
                    if (edges.ContainsKey(connection.To))
                        edges[node.Id].Add(connection.To);
                }

                foreach (var action in actions)
                {
                    if (action.Kind == ActionKinds.ChooseStep && action.Allowed == "list")
                        edges[node.Id].UnionWith(action.Targets.Where(edges.ContainsKey));
                    // "visited" targets are only known at runtime; approximate with every officer step
                    if (action.Kind == ActionKinds.ChooseStep && action.Allowed != "list")
                        edges[node.Id].UnionWith(workflow.Nodes.Where(n => n.Type == NodeTypes.Review && n.Id != node.Id).Select(n => n.Id));
                    if (action.Kind is ActionKinds.Applicant or ActionKinds.Hold && action.ResubmitTo != null && edges.ContainsKey(action.ResubmitTo))
                        edges[node.Id].Add(action.ResubmitTo);
                }
            }

            return edges;
        }

        private static HashSet<string> Traverse(string start, Dictionary<string, HashSet<string>> edges)
        {
            var seen = new HashSet<string> { start };
            var queue = new Queue<string>(new[] { start });
            while (queue.Count > 0)
            {
                foreach (var next in edges.GetValueOrDefault(queue.Dequeue()) ?? new HashSet<string>())
                {
                    if (seen.Add(next))
                        queue.Enqueue(next);
                }
            }
            return seen;
        }
    }
}
