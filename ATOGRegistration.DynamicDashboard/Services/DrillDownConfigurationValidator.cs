using Microsoft.EntityFrameworkCore;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown.ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;


namespace ATOGRegistration.DynamicDashboard.Services
{
    internal sealed class DrillDownConfigurationValidator
    {
        private readonly DynamicDashboardDbContext _context;

        private const int MaxDepth = 32;
        private const int MaxActions = 500;

        private static readonly JsonSerializerOptions JsonOptions =
            new(JsonSerializerDefaults.Web);

        private static readonly HashSet<string> SupportedWidgetTypes =
            new(StringComparer.Ordinal)
            {
                "Metric",
                "Gauge",
                "List",
                "ProgressList",
                "BarChart",
                "PieChart",
                "DonutChart",
                "LineChart",
                "Table"
            };

        private static readonly HashSet<string> SupportedParameterSources =
            new(StringComparer.Ordinal)
            {
                "item",
                "response",
                "filter",
                "preset",
                "context",
                "static"
            };

        private static readonly HashSet<string> SupportedNavigationModes =
            new(StringComparer.Ordinal)
            {
                "sameTab",
                "newTab"
            };

        private static readonly HashSet<string> ReservedParameterKeys =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "__proto__",
                "constructor",
                "prototype"
            };

        public DrillDownConfigurationValidator(
            DynamicDashboardDbContext context)
        {
            _context = context;
        }

        public async Task<Result> ValidateAsync(
            string? configuration,
            string widgetType,
            long? sourceWidgetId = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(configuration))
                return Result.Succeed("No configuration supplied.");

            try
            {
                using var document = JsonDocument.Parse(
                    configuration,
                    new JsonDocumentOptions
                    {
                        MaxDepth = 256
                    });

                var visitedWidgets = new HashSet<long>();

                if (sourceWidgetId.HasValue &&
                    sourceWidgetId.Value > 0)
                {
                    visitedWidgets.Add(sourceWidgetId.Value);
                }

                var state = new ValidationState();

                await ValidateConfigurationAsync(
                    document.RootElement,
                    widgetType,
                    visitedWidgets,
                    state,
                    depth: 0,
                    cancellationToken);

                return Result.Succeed("Widget configuration is valid.");
            }
            catch (JsonException)
            {
                return Result.Fail(
                    "Invalid widget configuration JSON or drill-down structure.");
            }
            catch (DrillDownValidationException ex)
            {
                return Result.Fail(ex.Message);
            }
        }

        private async Task ValidateConfigurationAsync(
            JsonElement configuration,
            string widgetType,
            HashSet<long> visitedWidgets,
            ValidationState state,
            int depth,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (depth > MaxDepth)
            {
                throw new DrillDownValidationException(
                    $"Drill-down exceeds the maximum validation depth of {MaxDepth}.");
            }

            if (configuration.ValueKind != JsonValueKind.Object)
            {
                throw new DrillDownValidationException(
                    "Widget configuration must be a JSON object.");
            }

            if (!configuration.TryGetProperty(
                    "drillDown", out var drillDownElement))
            {
                // Existing widgets without drill-down remain valid.
                return;
            }

            if (drillDownElement.ValueKind != JsonValueKind.Object)
            {
                throw new DrillDownValidationException(
                    "Drill-down configuration must be a JSON object.");
            }

            var drillDown =
                drillDownElement.Deserialize<DrillDownConfigDto>(
                    JsonOptions);

            if (drillDown is null)
            {
                throw new DrillDownValidationException(
                    "Invalid drill-down configuration.");
            }

            if (!drillDown.Enabled)
                return;

            if (drillDown.Actions is null ||
                drillDown.Actions.Count == 0)
            {
                throw new DrillDownValidationException(
                    "Enabled drill-down must contain at least one action.");
            }

            var actionIds = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var action in drillDown.Actions)
            {
                cancellationToken.ThrowIfCancellationRequested();

                state.ActionCount++;

                if (state.ActionCount > MaxActions)
                {
                    throw new DrillDownValidationException(
                        "Drill-down configuration contains too many actions.");
                }

                if (action is null)
                {
                    throw new DrillDownValidationException(
                        "Invalid drill-down action.");
                }

                if (string.IsNullOrWhiteSpace(action.Id))
                {
                    throw new DrillDownValidationException(
                        "Drill-down action ID is required.");
                }

                if (!actionIds.Add(action.Id.Trim()))
                {
                    throw new DrillDownValidationException(
                        $"Duplicate drill-down action ID '{action.Id}'.");
                }

                if (!action.Enabled)
                    continue;

                ValidateTrigger(action, widgetType);
                ValidateParameters(action);

                await ValidateTargetAsync(
                    action,
                    visitedWidgets,
                    state,
                    depth,
                    cancellationToken);
            }
        }

        private static void ValidateTrigger(
            DrillDownActionDto action,
            string widgetType)
        {
            if (action.Trigger is null ||
                string.IsNullOrWhiteSpace(action.Trigger.Type))
            {
                throw ActionError(
                    action,
                    "A trigger type is required.");
            }

            var isValid = action.Trigger.Type switch
            {
                "widget" => true,

                "actionButton" => true,

                "metric" => widgetType == "Metric",

                "gauge" => widgetType == "Gauge",

                "item" => widgetType is
                    "List" or "ProgressList",

                "chartPoint" => widgetType is
                    "BarChart" or
                    "PieChart" or
                    "DonutChart" or
                    "LineChart",

                "tableRow" => widgetType == "Table",

                "tableCell" => widgetType == "Table",

                _ => false
            };

            if (!isValid)
            {
                throw ActionError(
                    action,
                    $"Trigger '{action.Trigger.Type}' is not supported " +
                    $"for widget type '{widgetType}'.");
            }

            if (action.Trigger.Type == "tableCell" &&
                string.IsNullOrWhiteSpace(action.Trigger.Key))
            {
                throw ActionError(
                    action,
                    "A column key is required for a table cell trigger.");
            }
        }

        private static void ValidateParameters(
            DrillDownActionDto action)
        {
            if (action.Parameters is null)
            {
                throw ActionError(
                    action,
                    "Invalid parameter configuration.");
            }

            var parameterKeys = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var parameter in action.Parameters)
            {
                if (parameter is null ||
                    string.IsNullOrWhiteSpace(parameter.Key))
                {
                    throw ActionError(
                        action,
                        "Parameter key is required.");
                }

                if (ReservedParameterKeys.Contains(
                        parameter.Key.Trim()))
                {
                    throw ActionError(
                        action,
                        $"Parameter key '{parameter.Key}' is reserved.");
                }

                if (!parameterKeys.Add(parameter.Key.Trim()))
                {
                    throw ActionError(
                        action,
                        $"Duplicate parameter key '{parameter.Key}'.");
                }

                if (string.IsNullOrWhiteSpace(parameter.Source) ||
                    !SupportedParameterSources.Contains(
                        parameter.Source))
                {
                    throw ActionError(
                        action,
                        $"Invalid parameter source for '{parameter.Key}'.");
                }

                if (parameter.Source == "static")
                {
                    if (!parameter.Value.HasValue ||
                        parameter.Value.Value.ValueKind is
                            JsonValueKind.Null or
                            JsonValueKind.Undefined)
                    {
                        throw ActionError(
                            action,
                            $"Static parameter '{parameter.Key}' requires a value.");
                    }

                    var valueKind = parameter.Value.Value.ValueKind;

                    if (valueKind is not (
                        JsonValueKind.String or
                        JsonValueKind.Number or
                        JsonValueKind.True or
                        JsonValueKind.False))
                    {
                        throw ActionError(
                            action,
                            $"Static parameter '{parameter.Key}' " +
                            "must contain a string, number or boolean.");
                    }
                }
                else if (string.IsNullOrWhiteSpace(parameter.Path))
                {
                    throw ActionError(
                        action,
                        $"Parameter '{parameter.Key}' requires a source path.");
                }
            }
        }

        private async Task ValidateTargetAsync(
            DrillDownActionDto action,
            HashSet<long> visitedWidgets,
            ValidationState state,
            int depth,
            CancellationToken cancellationToken)
        {
            if (action.Target is null ||
                string.IsNullOrWhiteSpace(action.Target.Type))
            {
                throw ActionError(
                    action,
                    "A drill-down target is required.");
            }

            switch (action.Target.Type)
            {
                case "inline":

                    await ValidateInlineTargetAsync(
                        action,
                        visitedWidgets,
                        state,
                        depth,
                        cancellationToken);

                    break;

                case "widget":

                    await ValidateWidgetTargetAsync(
                        action,
                        visitedWidgets,
                        state,
                        depth,
                        cancellationToken);

                    break;

                case "page":

                    ValidatePageTarget(action);

                    break;

                case "dashboard":

                    await ValidateDashboardTargetAsync(
                        action,
                        cancellationToken);

                    break;

                default:

                    throw ActionError(
                        action,
                        $"Unsupported target type '{action.Target.Type}'.");
            }
        }

        private async Task ValidateInlineTargetAsync(
            DrillDownActionDto action,
            HashSet<long> visitedWidgets,
            ValidationState state,
            int depth,
            CancellationToken cancellationToken)
        {
            var target = action.Target;

            if (string.IsNullOrWhiteSpace(target.WidgetType) ||
                !SupportedWidgetTypes.Contains(target.WidgetType))
            {
                throw ActionError(
                    action,
                    "A valid target visualization type is required.");
            }

            if (string.IsNullOrWhiteSpace(target.DataProviderKey))
            {
                throw ActionError(
                    action,
                    "A target data provider is required.");
            }

            if (!target.Config.HasValue ||
                target.Config.Value.ValueKind != JsonValueKind.Object)
            {
                throw ActionError(
                    action,
                    "Inline target configuration is required.");
            }

            var provider = await _context.DataProviders
                .AsNoTracking()
                .Where(x =>
                    x.DataProviderKey == target.DataProviderKey &&
                    x.IsActive)
                .Select(x => new
                {
                    x.DataProviderKey,
                    x.SupportedFilters
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (provider is null)
            {
                throw ActionError(
                    action,
                    $"Data provider '{target.DataProviderKey}' " +
                    "does not exist or is inactive.");
            }

            ValidateSupportedParameters(
                action,
                provider.SupportedFilters);

            await ValidateConfigurationAsync(
                target.Config.Value,
                target.WidgetType,
                visitedWidgets,
                state,
                depth + 1,
                cancellationToken);
        }

        private async Task ValidateWidgetTargetAsync(
            DrillDownActionDto action,
            HashSet<long> visitedWidgets,
            ValidationState state,
            int depth,
            CancellationToken cancellationToken)
        {
            var target = action.Target;

            if (!target.WidgetId.HasValue ||
                target.WidgetId.Value <= 0)
            {
                throw ActionError(
                    action,
                    "A target widget is required.");
            }

            var widgetId = target.WidgetId.Value;

            if (!visitedWidgets.Add(widgetId))
            {
                throw ActionError(
                    action,
                    $"Circular drill-down reference detected " +
                    $"for WidgetID {widgetId}.");
            }

            try
            {
                var widget = await _context.Widgets
                    .AsNoTracking()
                    .Where(x =>
                        x.WidgetID == widgetId &&
                        x.IsActive &&
                        x.DataProvider.IsActive)
                    .Select(x => new
                    {
                        x.WidgetID,
                        x.WidgetType,
                        x.DefaultConfig,
                        SupportedFilters =
                            x.DataProvider.SupportedFilters
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                if (widget is null)
                {
                    throw ActionError(
                        action,
                        $"Target widget {widgetId} does not exist, " +
                        "is inactive or has an inactive data provider.");
                }

                if (!SupportedWidgetTypes.Contains(widget.WidgetType))
                {
                    throw ActionError(
                        action,
                        $"Target widget type '{widget.WidgetType}' " +
                        "is not supported.");
                }

                ValidateSupportedParameters(
                    action,
                    widget.SupportedFilters);

                if (!string.IsNullOrWhiteSpace(widget.DefaultConfig))
                {
                    using var document = JsonDocument.Parse(
                        widget.DefaultConfig,
                        new JsonDocumentOptions
                        {
                            MaxDepth = 256
                        });

                    await ValidateConfigurationAsync(
                        document.RootElement,
                        widget.WidgetType,
                        visitedWidgets,
                        state,
                        depth + 1,
                        cancellationToken);
                }
            }
            finally
            {
                visitedWidgets.Remove(widgetId);
            }
        }

        private static void ValidatePageTarget(
            DrillDownActionDto action)
        {
            var url = action.Target.Url;

            if (string.IsNullOrWhiteSpace(url))
            {
                throw ActionError(
                    action,
                    "A destination URL is required.");
            }

            // Only application-relative paths are permitted.
            // Query parameters are supplied through parameter mappings.
            if (!Regex.IsMatch(
                    url,
                    @"\A/(?:[A-Za-z0-9_-]+/)*[A-Za-z0-9_-]+\z"))
            {
                throw ActionError(
                    action,
                    "Only local application page paths are allowed.");
            }

            ValidateNavigationMode(action);
        }

        private async Task ValidateDashboardTargetAsync(
            DrillDownActionDto action,
            CancellationToken cancellationToken)
        {
            var dashboardId = action.Target.DashboardId;

            if (!dashboardId.HasValue ||
                dashboardId.Value <= 0)
            {
                throw ActionError(
                    action,
                    "A target dashboard is required.");
            }

            var exists = await _context.Dashboards
                .AsNoTracking()
                .AnyAsync(
                    x => x.DashboardID == dashboardId.Value &&
                         x.IsActive,
                    cancellationToken);

            if (!exists)
            {
                throw ActionError(
                    action,
                    $"Dashboard {dashboardId.Value} " +
                    "does not exist or is inactive.");
            }

            if (action.Parameters.Any(x =>
                    string.Equals(
                        x.Key.Trim(),
                        "id",
                        StringComparison.OrdinalIgnoreCase)))
            {
                throw ActionError(
                    action,
                    "The parameter 'id' is reserved for dashboard navigation.");
            }

            ValidateNavigationMode(action);
        }

        private static void ValidateNavigationMode(
            DrillDownActionDto action)
        {
            if (string.IsNullOrWhiteSpace(action.Target.OpenIn) ||
                !SupportedNavigationModes.Contains(
                    action.Target.OpenIn))
            {
                throw ActionError(
                    action,
                    "Invalid navigation mode.");
            }
        }

        private static void ValidateSupportedParameters(
            DrillDownActionDto action,
            IEnumerable<string>? supportedFilters)
        {
            var supported = (supportedFilters ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var parameter in action.Parameters)
            {
                if (!supported.Contains(parameter.Key.Trim()))
                {
                    throw ActionError(
                        action,
                        $"Parameter '{parameter.Key}' is not supported " +
                        "by the target data provider.");
                }
            }
        }

        private static DrillDownValidationException ActionError(
            DrillDownActionDto action,
            string message)
        {
            var name = string.IsNullOrWhiteSpace(action.Label)
                ? action.Id
                : action.Label;

            return new DrillDownValidationException(
                $"Drill-down action '{name}': {message}");
        }

        private sealed class ValidationState
        {
            public int ActionCount { get; set; }
        }

        private sealed class DrillDownValidationException : Exception
        {
            public DrillDownValidationException(string message)
                : base(message)
            {
            }
        }
    }
}
