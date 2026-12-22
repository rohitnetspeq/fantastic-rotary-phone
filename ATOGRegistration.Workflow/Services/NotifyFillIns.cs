using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// The {…} fill-ins of a Notify step's subject, message and SMS. Plain ones ({number}, {service}, {applicant},
    /// {actor}, {action}, {remarks}, {date}) are filled when the message is built; {name} and {link} by the host, per
    /// recipient. Dotted ones read what conditions read ({data.plotNo}, {reports.&lt;formId&gt;.visitDate},
    /// {subject.X}, {jurisdiction.X}, …) when the step runs, and {appointment.date|time|title|officer} the
    /// application's latest booking. A dotted one with no value becomes empty; any other unknown one stays as written.
    /// </summary>
    public static class NotifyFillIns
    {
        public const string Number = "number";
        public const string Service = "service";
        public const string Applicant = "applicant";
        public const string Actor = "actor";
        public const string Action = "action";
        public const string Remarks = "remarks";
        public const string Date = "date";

        /// <summary>Filled by the host: the recipient's name and the link to the application.</summary>
        public const string Name = "name";
        public const string Link = "link";

        public const string AppointmentPrefix = "appointment.";

        /// <summary>The roots conditions can read (WorkflowConditionContext), read when the step runs.</summary>
        private static readonly string[] StepRoots = { "data", "subject", "instance", "vars", "events", "applicant", "jurisdiction", "reports", "actions" };

        private static readonly Regex Token = new(@"\{([A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_\-]+)+|[A-Za-z][A-Za-z0-9_]*)\}", RegexOptions.Compiled);

        /// <summary>The dotted fill-ins of these texts that are read when the step runs (not appointment.*).</summary>
        public static List<string> StepPaths(params string?[] texts) => texts
            .Where(t => !string.IsNullOrEmpty(t))
            .SelectMany(t => Token.Matches(t!).Select(m => m.Groups[1].Value))
            .Where(path => path.Contains('.') && StepRoots.Contains(path[..path.IndexOf('.')], StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        /// <summary>
        /// Replaces the fill-ins found in <paramref name="values"/>; dotted ones without a value become empty. With
        /// <paramref name="max"/> each value is cut to that many characters (DLT allows 30 per SMS variable).
        /// </summary>
        public static string Fill(string? text, IReadOnlyDictionary<string, string?> values, int? max = null)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            return Token.Replace(text, match =>
            {
                var key = match.Groups[1].Value;
                if (!values.TryGetValue(key, out var value))
                {
                    if (!key.Contains('.'))
                        return match.Value;
                    value = null;
                }
                value = (value ?? string.Empty).Trim();
                return max is > 0 && value.Length > max ? value[..max.Value] : value;
            });
        }

        /// <summary>A value as a person reads it: dates as 21 Dec 2026, true/false as Yes/No, lists joined.</summary>
        public static string? Text(JsonElement? element)
        {
            if (element is not { } value)
                return null;
            switch (value.ValueKind)
            {
                case JsonValueKind.String:
                    return DateText(value.GetString());
                case JsonValueKind.Number:
                    return value.GetRawText();
                case JsonValueKind.True:
                    return "Yes";
                case JsonValueKind.False:
                    return "No";
                case JsonValueKind.Array:
                    return string.Join(", ", value.EnumerateArray().Select(e => Text(e)).Where(t => !string.IsNullOrEmpty(t)));
                case JsonValueKind.Object:
                    foreach (var name in new[] { "label", "text", "name", "value" })
                        if (value.TryGetProperty(name, out var inner) && inner.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                            return Text(inner);
                    return null;
                default:
                    return null;
            }
        }

        /// <summary>The way dates are written in messages.</summary>
        public static string DateText(DateTime date, bool withTime = false) =>
            date.ToString(withTime ? "dd MMM yyyy hh:mm tt" : "dd MMM yyyy", CultureInfo.InvariantCulture);

        private static string? DateText(string? text)
        {
            if (string.IsNullOrEmpty(text) || !Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}([T ]\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}:?\d{2})?)?$"))
                return text;
            if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var date))
                return text;
            return DateText(date, withTime: date.TimeOfDay != TimeSpan.Zero);
        }
    }
}
