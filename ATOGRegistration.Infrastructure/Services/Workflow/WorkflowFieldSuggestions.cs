using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Licensing;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Payment.Services;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>
    /// Suggested answers of officer forms (ReviewParams.StageFormSuggestions, ActionDefinition.Suggestions), worked out
    /// with the fee formula language (FeeExpression: arithmetic only, no code). A formula reads:
    /// <list type="bullet">
    /// <item>data.&lt;question&gt; – the application's answers;</item>
    /// <item>reports.&lt;form&gt;.&lt;question&gt; – the latest answers of an officer report form, by its id or its name in lower case with _ for spaces;</item>
    /// <item>licence.* – the licence this application renews, changes, extends or continues (earlier number entered): number, validTo, validFrom, issuedOn, version, extensionCount, earlierNumber, values.* (carried values), and data.* / reports.* as it was issued;</item>
    /// <item>renewal.* – for renewals, the values renewal fee lines read (daysLate, monthsLate, inGrace, afterGrace, graceDays…).</item>
    /// </list>
    /// A formula that cannot be worked out is logged and gives no suggestion.
    /// </summary>
    public partial class WorkflowFieldSuggestions : IWorkflowFieldSuggestions
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly ILicensingService _licensing;
        private readonly ILogger<WorkflowFieldSuggestions> _logger;

        public WorkflowFieldSuggestions(ApplicationDbContext dbContext, ILicensingService licensing, ILogger<WorkflowFieldSuggestions> logger)
        {
            _dbContext = dbContext;
            _licensing = licensing;
            _logger = logger;
        }

        public async Task<IReadOnlyDictionary<string, JsonNode?>> SuggestAsync(WorkflowSuggestionContext context, CancellationToken cancellationToken = default)
        {
            var result = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            if (context.Suggestions.Count == 0)
                return result;

            var dataJson = await _dbContext.utblFormBuilderFormSubmissions.AsNoTracking()
                .Where(s => s.ApplicationId == context.SubjectId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => s.DataJson)
                .FirstOrDefaultAsync(cancellationToken);
            var variables = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["reports"] = await ReportsAsync(context.Reports.ToDictionary(r => r.Key, r => (object?)FeeValues.FromJson(r.Value)), cancellationToken)
            };
            var formulas = string.Join("\n", context.Suggestions.Select(s => s.Formula));
            if (Uses(formulas, "licence") || Uses(formulas, "renewal"))
                await AddLicenceAsync(context.SubjectId, context.ServiceCode, dataJson, variables, cancellationToken);

            var scope = new FeeScope { Data = FeeValues.FromJson(dataJson), Variables = variables };
            foreach (var suggestion in context.Suggestions)
            {
                try
                {
                    var value = ToNode(FeeExpression.Parse(suggestion.Formula).Evaluate(scope));
                    if (value != null)
                        result[suggestion.Field.Trim()] = value;
                }
                catch (FeeExpressionException ex)
                {
                    _logger.LogWarning("Suggested answer of {Field} ({Form}) for {Subject} could not be worked out: {Message}",
                        suggestion.Field, context.FormId, context.SubjectId, ex.Message);
                }
            }
            return result;
        }

        private static bool Uses(string formulas, string name) =>
            Regex.IsMatch(formulas, $@"(?<![A-Za-z0-9_.]){name}\.", RegexOptions.IgnoreCase);

        /// <summary>The report forms' answers by form id, and again by the form's name (lower case, _ for spaces).</summary>
        private async Task<Dictionary<string, object?>> ReportsAsync(Dictionary<string, object?> byId, CancellationToken cancellationToken)
        {
            var reports = new Dictionary<string, object?>(byId, StringComparer.OrdinalIgnoreCase);
            if (byId.Count == 0)
                return reports;
            var ids = byId.Keys.ToList();
            var names = await _dbContext.utblFormBuilderFormDefinitions.AsNoTracking()
                .Where(f => ids.Contains(f.Id))
                .Select(f => new { f.Id, f.Name })
                .ToListAsync(cancellationToken);
            foreach (var form in names)
            {
                var slug = Slug(form.Name);
                if (slug.Length > 0 && !reports.ContainsKey(slug))
                    reports[slug] = byId[form.Id];
            }
            return reports;
        }

        private static string Slug(string? name) =>
            NonWord().Replace((name ?? string.Empty).Trim().ToLowerInvariant(), "_").Trim('_');

        [GeneratedRegex("[^a-z0-9]+")]
        private static partial Regex NonWord();

        /// <summary>licence.* (the licence this application renews, changes or extends) and, for renewals, renewal.*.</summary>
        private async Task AddLicenceAsync(string subjectId, string serviceCode, string? dataJson, Dictionary<string, object?> variables, CancellationToken cancellationToken)
        {
            try
            {
                var renewed = await _licensing.GetRenewedByAsync(subjectId, cancellationToken);
                // Or the licence of the records the application continues by the earlier number it entered
                if (renewed == null && FeeValues.FromJson(dataJson) is Dictionary<string, object?> answers
                    && FeeValues.Truthy(answers.GetValueOrDefault(RenewalFormKeys.EarlierLicenceFound))
                    && FeeValues.Text(answers.GetValueOrDefault(RenewalFormKeys.LicenceNumber)) is { Length: > 0 } number)
                    renewed = await _licensing.FindEarlierAsync(serviceCode, number, cancellationToken);
                var licence = renewed ?? await _licensing.GetAmendedByAsync(subjectId, cancellationToken);
                if (licence == null)
                    return;
                variables["licence"] = await LicenceValuesAsync(licence, cancellationToken);
                if (renewed == null)
                    return;

                var settings = await _licensing.GetSettingsAsync(renewed.ServiceCode, cancellationToken);
                var saved = FeeValues.FromJson(dataJson) is Dictionary<string, object?> data && data.TryGetValue(RenewalFormKeys.DaysLate, out var value)
                    ? FeeValues.Number(value)
                    : null;
                variables[RenewalFeeVariables.Name] = RenewalFeeVariables.Build(saved != null ? (int)saved.Value : renewed.Renewal.DaysLate,
                    RenewalFeeVariables.GraceDaysOf(renewed.ValidTo, renewed.Renewal.GraceEndsOn, settings?.GraceDays ?? 0), renewed.ValidTo, renewed.LicenceNumber);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "The earlier licence of {SubjectId} could not be read for suggested answers", subjectId);
            }
        }

        private async Task<Dictionary<string, object?>> LicenceValuesAsync(LicenceDto licence, CancellationToken cancellationToken)
        {
            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["number"] = licence.LicenceNumber,
                ["issuedOn"] = licence.IssuedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["validFrom"] = licence.ValidFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["validTo"] = licence.ValidTo?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["version"] = (decimal)licence.Version,
                ["extensionCount"] = (decimal)licence.ExtensionCount,
                ["earlierNumber"] = licence.EarlierNumber,
                ["values"] = licence.Values == null ? new Dictionary<string, object?>() : FeeValues.FromJson(licence.Values.ToJsonString())
            };
            // What it was issued with: its answers and the officers' reports
            if (FeeValues.FromJson(await _licensing.GetSnapshotAsync(licence.Id, cancellationToken)) is Dictionary<string, object?> snapshot)
            {
                values["data"] = snapshot.GetValueOrDefault("data");
                values["reports"] = snapshot.GetValueOrDefault("reports");
            }
            return values;
        }

        /// <summary>A number (whole numbers without decimals), text or yes/no; anything else is no suggestion.</summary>
        internal static JsonNode? ToNode(object? value) => value switch
        {
            decimal number when number == decimal.Truncate(number) && Math.Abs(number) < long.MaxValue => JsonValue.Create((long)number),
            decimal number => JsonValue.Create(Math.Round(number, 2)),
            bool flag => JsonValue.Create(flag),
            string text when text.Length > 0 => JsonValue.Create(text),
            _ => null
        };
    }
}
