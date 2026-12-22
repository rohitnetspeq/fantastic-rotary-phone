using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>
    /// Configuration section "ExternalChecks": each check with an outside system a workflow button may run (e.g. land
    /// records), by its code. Secrets are never in appsettings.json: give ApiKey / Secret by environment variable
    /// (ExternalChecks__Checks__landrecords__ApiKey) or user secrets.
    /// </summary>
    public class ExternalChecksOptions
    {
        public const string Section = "ExternalChecks";
        public Dictionary<string, ExternalCheckOptions> Checks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class ExternalCheckOptions
    {
        /// <summary>Shown to officers, e.g. "Land records (Bhulekh)".</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// The address, with {data.&lt;question&gt;} (the application's answers, URL-escaped), {subject.number}, {subject.id},
        /// {apiKey} and {secret}; e.g. https://landrecords.example.gov.in/api/parcha?khatian={data.khatianNo}&amp;key={apiKey}.
        /// </summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>GET (default) or POST; for POST the JSON body template (same tokens, not escaped).</summary>
        public string Method { get; set; } = "GET";
        public string? Body { get; set; }
        public Dictionary<string, string> Headers { get; set; } = new();
        public string? ApiKey { get; set; }
        public string? Secret { get; set; }
        public int TimeoutSeconds { get; set; } = 15;

        /// <summary>Where the record is in the JSON answer (dotted, e.g. "data.record"); empty: the whole answer.</summary>
        public string? RecordPath { get; set; }

        /// <summary>The values kept: name → dotted path inside the record (e.g. "owner": "ownerName", "area": "plot.area").</summary>
        public Dictionary<string, string> Fields { get; set; } = new();

        /// <summary>Optional: the answer is a success only when this field (dotted, in the answer) has this value (e.g. status = "SUCCESS").</summary>
        public string? SuccessField { get; set; }
        public string? SuccessValue { get; set; }

        /// <summary>Said when the record is missing (no record at RecordPath, or the success field differs).</summary>
        public string NotFoundMessage { get; set; } = "No record was found.";
        public string FoundMessage { get; set; } = "Record found.";
    }

    /// <summary>Runs the checks of "ExternalChecks" over HTTP with the application's answers (IWorkflowExternalChecks).</summary>
    public partial class ConfiguredExternalChecks : IWorkflowExternalChecks
    {
        public const string HttpClientName = "ATOGRegistration.ExternalChecks";

        private readonly ExternalChecksOptions _options;
        private readonly IHttpClientFactory _http;
        private readonly ApplicationDbContext _db;
        private readonly ILogger<ConfiguredExternalChecks> _logger;

        public ConfiguredExternalChecks(IOptions<ExternalChecksOptions> options, IHttpClientFactory http, ApplicationDbContext db, ILogger<ConfiguredExternalChecks> logger)
        {
            _options = options.Value;
            _http = http;
            _db = db;
            _logger = logger;
        }

        public IReadOnlyList<WorkflowExternalCheckInfo> List() =>
            _options.Checks.Where(c => !string.IsNullOrWhiteSpace(c.Value.Url))
                .Select(c => new WorkflowExternalCheckInfo { Code = c.Key, Name = string.IsNullOrWhiteSpace(c.Value.Name) ? c.Key : c.Value.Name })
                .OrderBy(c => c.Name).ToList();

        public async Task<WorkflowExternalCheckResult> RunAsync(WorkflowExternalCheckContext context, CancellationToken cancellationToken = default)
        {
            if (!_options.Checks.TryGetValue(context.Code, out var check) || string.IsNullOrWhiteSpace(check.Url))
                return WorkflowExternalCheckResult.Fail($"The check \"{context.Code}\" is not set up on this site.");

            var dataJson = await _db.utblFormBuilderFormSubmissions.AsNoTracking()
                .Where(s => s.ApplicationId == context.SubjectId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => s.DataJson)
                .FirstOrDefaultAsync(cancellationToken);
            var data = Parse(dataJson) as JsonObject ?? new JsonObject();

            using var request = Build(check, data, context);
            try
            {
                var client = _http.CreateClient(HttpClientName);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(check.TimeoutSeconds, 2, 60)));
                using var response = await client.SendAsync(request, timeout.Token);
                var body = await response.Content.ReadAsStringAsync(timeout.Token);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("External check {Check} for {Subject} answered {Status}", context.Code, context.SubjectId, (int)response.StatusCode);
                    return WorkflowExternalCheckResult.Fail($"{Name(check, context.Code)} answered with an error ({(int)response.StatusCode}).");
                }
                return Read(check, body);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "External check {Check} could not be reached for {Subject}", context.Code, context.SubjectId);
                return WorkflowExternalCheckResult.Fail($"{Name(check, context.Code)} could not be reached. Try again later.");
            }
        }

        private static string Name(ExternalCheckOptions check, string code) => string.IsNullOrWhiteSpace(check.Name) ? code : check.Name;

        /// <summary>The request with the application's answers and the keys filled in.</summary>
        public static HttpRequestMessage Build(ExternalCheckOptions check, JsonObject data, WorkflowExternalCheckContext context)
        {
            string Fill(string template, bool escape) => Token().Replace(template, m =>
            {
                var name = m.Groups[1].Value;
                var value = name.ToLowerInvariant() switch
                {
                    "apikey" => check.ApiKey ?? string.Empty,
                    "secret" => check.Secret ?? string.Empty,
                    "subject.number" => context.SubjectNumber ?? string.Empty,
                    "subject.id" => context.SubjectId,
                    _ when name.StartsWith("data.", StringComparison.OrdinalIgnoreCase) => Text(Walk(data, name[5..])),
                    _ => m.Value
                };
                return escape ? Uri.EscapeDataString(value) : value;
            });

            var post = string.Equals(check.Method, "POST", StringComparison.OrdinalIgnoreCase);
            var request = new HttpRequestMessage(post ? HttpMethod.Post : HttpMethod.Get, Fill(check.Url, escape: true));
            if (post)
                request.Content = new StringContent(Fill(check.Body ?? "{}", escape: false), Encoding.UTF8, "application/json");
            foreach (var header in check.Headers)
                request.Headers.TryAddWithoutValidation(header.Key, Fill(header.Value, escape: false));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return request;
        }

        /// <summary>The outcome and the values kept, from the JSON answer.</summary>
        public static WorkflowExternalCheckResult Read(ExternalCheckOptions check, string body)
        {
            var answer = Parse(body);
            if (answer == null)
                return WorkflowExternalCheckResult.Fail("The answer could not be read.");
            if (!string.IsNullOrWhiteSpace(check.SuccessField)
                && !string.Equals(Text(Walk(answer, check.SuccessField)), check.SuccessValue?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                return WorkflowExternalCheckResult.Fail(check.NotFoundMessage);

            var record = string.IsNullOrWhiteSpace(check.RecordPath) ? answer : Walk(answer, check.RecordPath);
            if (record is JsonArray list)
                record = list.FirstOrDefault();
            if (record == null || (record is JsonValue empty && string.IsNullOrWhiteSpace(Text(empty))))
                return WorkflowExternalCheckResult.Fail(check.NotFoundMessage);

            var values = new JsonObject();
            foreach (var (name, path) in check.Fields)
                values[name] = Walk(record, path)?.DeepClone();
            return new WorkflowExternalCheckResult { Ok = true, Message = check.FoundMessage, Values = values };
        }

        private static JsonNode? Walk(JsonNode? node, string path)
        {
            foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                node = node switch
                {
                    JsonObject obj => obj.FirstOrDefault(p => string.Equals(p.Key, part, StringComparison.OrdinalIgnoreCase)).Value,
                    JsonArray array when int.TryParse(part, out var i) && i >= 0 && i < array.Count => array[i],
                    _ => null
                };
                if (node == null)
                    return null;
            }
            return node;
        }

        private static string Text(JsonNode? node) =>
            node is JsonValue value ? (value.TryGetValue<string>(out var s) ? s : value.ToJsonString()) : node?.ToJsonString() ?? string.Empty;

        private static JsonNode? Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                return JsonNode.Parse(json);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        [GeneratedRegex(@"\{([A-Za-z][A-Za-z0-9_.]*)\}")]
        private static partial Regex Token();
    }
}
