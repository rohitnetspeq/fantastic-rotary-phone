using Microsoft.EntityFrameworkCore;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown.ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Services
{
    internal sealed class DrillDownResolver
    {
        private readonly DynamicDashboardDbContext _context;

        private const int MaxDepth = 32;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            MaxDepth = 256
        };

        public DrillDownResolver(DynamicDashboardDbContext context)
        {
            _context = context;
        }

        public async Task<Result<WidgetDefinitionDto>> ResolveAsync(
            DrillDownRequestDto model,
            CancellationToken cancellationToken = default)
        {
            var validation = ValidateRequest(model);

            if (!validation.IsSuccess)
                return Result<WidgetDefinitionDto>.Fail(validation.Message!);

            try
            {
                var currentWidget = await GetSourceWidgetAsync(
                    model.DashboardID, model.DashboardWidgetID, cancellationToken);

                if (currentWidget is null)
                    return Result<WidgetDefinitionDto>.Fail("Source dashboard widget was not found or is inactive.");

                var visitedWidgets = new HashSet<long> { currentWidget.WidgetID };

                foreach (var actionId in model.ActionPath)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var action = FindAction(currentWidget.DefaultConfig, actionId);

                    if (action?.Target is null)
                        return Result<WidgetDefinitionDto>.Fail("The requested drill-down action is unavailable.");

                    var result = await ResolveTargetAsync(
                        action.Target, currentWidget.WidgetName, visitedWidgets, cancellationToken);

                    if (!result.IsSuccess)
                        return result;

                    if (result.Data is null)
                        return Result<WidgetDefinitionDto>.Fail("Target widget definition is unavailable.");

                    currentWidget = result.Data;
                }

                return Result<WidgetDefinitionDto>.Succeed(currentWidget);
            }
            catch (JsonException)
            {
                return Result<WidgetDefinitionDto>.Fail("Invalid stored drill-down configuration.");
            }
        }

        private static Result ValidateRequest(DrillDownRequestDto model)
        {
            if (model is null || model.DashboardID <= 0 || model.DashboardWidgetID <= 0)
                return Result.Fail("Invalid drill-down request.");

            if (model.ActionPath is null || model.ActionPath.Count == 0)
                return Result.Fail("Drill-down action path is required.");

            if (model.ActionPath.Count > MaxDepth)
                return Result.Fail($"Drill-down exceeds the maximum depth of {MaxDepth}.");

            if (model.ActionPath.Any(string.IsNullOrWhiteSpace))
                return Result.Fail("Invalid drill-down action path.");

            return Result.Succeed();
        }

        private Task<WidgetDefinitionDto?> GetSourceWidgetAsync(
            long dashboardId,
            long dashboardWidgetId,
            CancellationToken cancellationToken)
        {
            return _context.WidgetInstances
                .AsNoTracking()
                .Where(x => x.DashboardID == dashboardId &&
                            x.DashboardWidgetID == dashboardWidgetId &&
                            x.Widget.IsActive &&
                            x.Widget.DataProvider.IsActive)
                .Select(x => new WidgetDefinitionDto
                {
                    WidgetID = x.WidgetID,
                    WidgetName = x.Widget.WidgetName,
                    WidgetType = x.Widget.WidgetType,
                    DataProviderKey = x.Widget.DataProvider.DataProviderKey,
                    DefaultConfig = x.OverrideConfig ?? x.Widget.DefaultConfig
                })
                .FirstOrDefaultAsync(cancellationToken);
        }

        private static DrillDownActionDto? FindAction(string? configuration, string actionId)
        {
            if (string.IsNullOrWhiteSpace(configuration))
                return null;

            using var document = JsonDocument.Parse(configuration, new JsonDocumentOptions
            {
                MaxDepth = JsonOptions.MaxDepth
            });

            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("drillDown", out var element) ||
                element.ValueKind != JsonValueKind.Object)
                return null;

            var drillDown = element.Deserialize<DrillDownConfigDto>(JsonOptions);

            if (drillDown?.Enabled != true || drillDown.Actions is null)
                return null;

            var matches = drillDown.Actions
                .Where(x => x is not null &&
                            string.Equals(x.Id?.Trim(), actionId.Trim(), StringComparison.OrdinalIgnoreCase))
                .Take(2)
                .ToList();

            return matches.Count == 1 && matches[0].Enabled
                ? matches[0]
                : null;
        }

        private Task<Result<WidgetDefinitionDto>> ResolveTargetAsync(
            DrillDownTargetDto target,
            string sourceWidgetName,
            HashSet<long> visitedWidgets,
            CancellationToken cancellationToken)
        {
            return target.Type switch
            {
                "inline" => ResolveInlineTargetAsync(target, sourceWidgetName, cancellationToken),

                "widget" => ResolveWidgetTargetAsync(target, visitedWidgets, cancellationToken),

                _ => Task.FromResult(Result<WidgetDefinitionDto>.Fail(
                    "The requested action does not resolve to a widget visualization."))
            };
        }

        private async Task<Result<WidgetDefinitionDto>> ResolveInlineTargetAsync(
            DrillDownTargetDto target,
            string sourceWidgetName,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(target.WidgetType))
                return Result<WidgetDefinitionDto>.Fail("Inline target widget type is required.");

            if (string.IsNullOrWhiteSpace(target.DataProviderKey))
                return Result<WidgetDefinitionDto>.Fail("Inline target data provider is required.");

            if (target.Config is not { ValueKind: JsonValueKind.Object } config)
                return Result<WidgetDefinitionDto>.Fail("Inline target configuration is required.");

            var providerKey = await _context.DataProviders
                .AsNoTracking()
                .Where(x => x.DataProviderKey == target.DataProviderKey && x.IsActive)
                .Select(x => x.DataProviderKey)
                .FirstOrDefaultAsync(cancellationToken);

            if (providerKey is null)
                return Result<WidgetDefinitionDto>.Fail("Target data provider was not found or is inactive.");

            var definition = new WidgetDefinitionDto
            {
                WidgetID = 0,
                WidgetName = string.IsNullOrWhiteSpace(target.Title) ? sourceWidgetName : target.Title,
                WidgetType = target.WidgetType,
                DataProviderKey = providerKey,
                DefaultConfig = config.GetRawText()
            };

            return Result<WidgetDefinitionDto>.Succeed(definition);
        }

        private async Task<Result<WidgetDefinitionDto>> ResolveWidgetTargetAsync(
            DrillDownTargetDto target,
            HashSet<long> visitedWidgets,
            CancellationToken cancellationToken)
        {
            if (target.WidgetId is not long widgetId || widgetId <= 0)
                return Result<WidgetDefinitionDto>.Fail("Invalid target widget.");

            if (!visitedWidgets.Add(widgetId))
                return Result<WidgetDefinitionDto>.Fail("Circular drill-down reference detected.");

            var widget = await _context.Widgets
                .AsNoTracking()
                .Where(x => x.WidgetID == widgetId &&
                            x.IsActive &&
                            x.DataProvider.IsActive)
                .Select(x => new WidgetDefinitionDto
                {
                    WidgetID = x.WidgetID,
                    WidgetName = x.WidgetName,
                    WidgetType = x.WidgetType,
                    DataProviderKey = x.DataProvider.DataProviderKey,
                    DefaultConfig = x.DefaultConfig
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (widget is null)
                return Result<WidgetDefinitionDto>.Fail("Target widget was not found or is inactive.");

            if (!string.IsNullOrWhiteSpace(target.Title))
                widget.WidgetName = target.Title;

            return Result<WidgetDefinitionDto>.Succeed(widget);
        }
    }
}