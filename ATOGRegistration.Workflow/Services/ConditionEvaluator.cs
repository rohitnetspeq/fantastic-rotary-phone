using ATOGRegistration.Workflow.Models.Dtos.Graph;
using System.Globalization;
using System.Text.Json;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// Evaluates condition trees against a JSON context of the shape
    /// { data: {form data}, subject: {...}, instance: {...}, vars: {...} }.
    /// Structured rules only — no script evaluation.
    /// </summary>
    public static class ConditionEvaluator
    {
        public static bool Evaluate(ConditionExpression expression, JsonElement context)
        {
            if (expression.All is { Count: > 0 })
                return expression.All.All(e => Evaluate(e, context));

            if (expression.Any is { Count: > 0 })
                return expression.Any.Any(e => Evaluate(e, context));

            if (string.IsNullOrEmpty(expression.Field))
                return true; // empty group

            var actual = Resolve(context, expression.Field);
            var op = (expression.Op ?? "eq").Trim();
            if (string.IsNullOrWhiteSpace(expression.Measure))
                return Compare(actual, op, expression.Value);

            var rows = Rows(actual, expression.Where);
            var column = expression.Column ?? string.Empty;
            switch (expression.Measure.Trim())
            {
                case ConditionMeasures.AnyRow:
                    return rows.Any(row => Compare(Resolve(row, column), op, expression.Value));
                case ConditionMeasures.EveryRow:
                    return rows.Count > 0 && rows.All(row => Compare(Resolve(row, column), op, expression.Value));
                case ConditionMeasures.Count:
                    return Compare(Number(rows.Count), op, expression.Value);
                case ConditionMeasures.Sum:
                case ConditionMeasures.Min:
                case ConditionMeasures.Max:
                case ConditionMeasures.Avg:
                    var numbers = rows.Select(row => AsNumber(Resolve(row, column))).OfType<decimal>().ToList();
                    decimal? measured = expression.Measure.Trim() switch
                    {
                        ConditionMeasures.Sum => numbers.Sum(),
                        _ when numbers.Count == 0 => null, // nothing to take the smallest / largest / average of: "is empty"
                        ConditionMeasures.Min => numbers.Min(),
                        ConditionMeasures.Max => numbers.Max(),
                        _ => numbers.Average()
                    };
                    return Compare(measured == null ? null : Number(measured.Value), op, expression.Value);
                default:
                    return false;
            }
        }

        /// <summary>
        /// The rows / items of a list answer: an array's items (dynamic panel or matrix rows, chosen answers, files), an
        /// object's values (a matrix's answered rows), a single answer as one item; filtered by <paramref name="where"/>.
        /// </summary>
        private static List<JsonElement> Rows(JsonElement? answer, ConditionExpression? where)
        {
            IEnumerable<JsonElement> items = answer?.ValueKind switch
            {
                JsonValueKind.Array => answer.Value.EnumerateArray(),
                JsonValueKind.Object => answer.Value.EnumerateObject().Select(p => p.Value),
                null or JsonValueKind.Null or JsonValueKind.Undefined => Enumerable.Empty<JsonElement>(),
                _ => IsEmpty(answer) ? Enumerable.Empty<JsonElement>() : new[] { answer.Value }
            };
            items = items.Where(item => !IsEmpty(item));
            if (where != null)
                items = items.Where(item => Evaluate(where, item));
            return items.ToList();
        }

        private static JsonElement Number(decimal value) => JsonSerializer.SerializeToElement(value);

        private static decimal? AsNumber(JsonElement? value) =>
            decimal.TryParse(AsString(value), NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

        /// <summary>Resolves a dotted path ("data.address.district", "data.items.0.name").</summary>
        public static JsonElement? Resolve(JsonElement root, string path)
        {
            var current = root;
            foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
            {
                if (current.ValueKind == JsonValueKind.Object)
                {
                    if (!TryGetPropertyIgnoreCase(current, segment, out current))
                        return null;
                }
                else if (current.ValueKind == JsonValueKind.Array && int.TryParse(segment, out var index))
                {
                    if (index < 0 || index >= current.GetArrayLength())
                        return null;
                    current = current[index];
                }
                else
                {
                    return null;
                }
            }
            return current;
        }

        private static bool Compare(JsonElement? actual, string op, JsonElement? expected)
        {
            switch (op)
            {
                case "empty":
                    return IsEmpty(actual);
                case "notEmpty":
                    return !IsEmpty(actual);
                case "eq":
                    return Matches(actual, expected);
                case "neq":
                    return !Matches(actual, expected);
                case "contains":
                    return Contains(actual, expected);
                case "in":
                    return expected?.ValueKind == JsonValueKind.Array && expected.Value.EnumerateArray().Any(v => ScalarEquals(actual, v));
                case "notIn":
                    return !(expected?.ValueKind == JsonValueKind.Array && expected.Value.EnumerateArray().Any(v => ScalarEquals(actual, v)));
                case "gt":
                    return CompareOrdered(actual, expected) is > 0;
                case "gte":
                    return CompareOrdered(actual, expected) is >= 0;
                case "lt":
                    return CompareOrdered(actual, expected) is < 0;
                case "lte":
                    return CompareOrdered(actual, expected) is <= 0;
                default:
                    return false;
            }
        }

        /// <summary>For multi-select answers (arrays) "eq" means the array contains the value.</summary>
        private static bool Matches(JsonElement? actual, JsonElement? expected)
        {
            if (actual?.ValueKind == JsonValueKind.Array)
                return expected != null && actual.Value.EnumerateArray().Any(v => ScalarEquals(v, expected.Value));

            return ScalarEquals(actual, expected);
        }

        private static bool Contains(JsonElement? actual, JsonElement? expected)
        {
            if (actual == null || expected == null)
                return false;

            if (actual.Value.ValueKind == JsonValueKind.Array)
                return actual.Value.EnumerateArray().Any(v => ScalarEquals(v, expected.Value));

            var text = AsString(actual);
            var part = AsString(expected);
            return text != null && part != null && text.Contains(part, StringComparison.OrdinalIgnoreCase);
        }

        private static bool ScalarEquals(JsonElement? left, JsonElement? right)
        {
            var a = AsString(left);
            var b = AsString(right);
            if (a == null || b == null)
                return a == null && b == null;

            if (decimal.TryParse(a, NumberStyles.Number, CultureInfo.InvariantCulture, out var x)
                && decimal.TryParse(b, NumberStyles.Number, CultureInfo.InvariantCulture, out var y))
            {
                return x == y;
            }

            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static int? CompareOrdered(JsonElement? left, JsonElement? right)
        {
            var a = AsString(left);
            var b = AsString(right);
            if (a == null || b == null)
                return null;

            if (decimal.TryParse(a, NumberStyles.Number, CultureInfo.InvariantCulture, out var x)
                && decimal.TryParse(b, NumberStyles.Number, CultureInfo.InvariantCulture, out var y))
            {
                return x.CompareTo(y);
            }

            if (DateTime.TryParse(a, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d1)
                && DateTime.TryParse(b, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d2))
            {
                return d1.CompareTo(d2);
            }

            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsEmpty(JsonElement? value) => value == null || value.Value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => true,
            JsonValueKind.String => string.IsNullOrWhiteSpace(value.Value.GetString()),
            JsonValueKind.Array => value.Value.GetArrayLength() == 0,
            JsonValueKind.Object => !value.Value.EnumerateObject().Any(),
            _ => false
        };

        private static string? AsString(JsonElement? value) => value?.ValueKind switch
        {
            JsonValueKind.String => value.Value.GetString(),
            JsonValueKind.Number => value.Value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };

        private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
        {
            if (element.TryGetProperty(name, out value))
                return true;

            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }

            value = default;
            return false;
        }
    }
}
