using ATOGRegistration.Application.Interfaces.Master;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// The texts of a form's choice answers, kept in a licence snapshot ("labels", "reportLabels") so templates print
    /// <c>{{ data.district | label }}</c> as the name shown on the form, also after the list changes. Same shape as the
    /// answers: a question's text (several joined with ", "), a dynamic panel's / dynamic matrix's rows as a list of
    /// such objects, a fixed-row matrix's rows by row value. Fixed choices, Yes/No questions (their own labels) and
    /// master lists (choicesByUrl …?list=code, the same lookup the form uses).
    /// </summary>
    public static class AnswerLabels
    {
        private static readonly Regex ListParameter = new(@"[?&]list=([^&]*)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly HashSet<string> ChoiceTypes = new(StringComparer.OrdinalIgnoreCase)
            { "dropdown", "radiogroup", "checkbox", "tagbox", "imagepicker", "ranking", "rating" };

        public static async Task<JsonObject> BuildAsync(string? schemaJson, JsonNode? data, IMasterListService masters, CancellationToken cancellationToken = default)
        {
            var labels = new JsonObject();
            if (Parse(schemaJson) is not JsonObject schema || data is not JsonObject answers)
                return labels;

            var walk = new List<(string List, List<string> Ids, Action<string> Apply)>();
            var elements = (schema["pages"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()
                .SelectMany(p => (p["elements"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                .Concat((schema["elements"] as JsonArray ?? new JsonArray()).OfType<JsonObject>());
            Elements(elements, answers, labels, walk);

            // Master-list answers are ids: their names, also of items made inactive since
            foreach (var group in walk.GroupBy(m => m.List, StringComparer.OrdinalIgnoreCase))
            {
                var ids = group.SelectMany(m => m.Ids).Select(v => long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0)
                    .Where(id => id > 0).Distinct().Take(500).ToList();
                var names = ids.Count == 0 ? new Dictionary<string, string>()
                    : (await masters.GetChoiceNamesAsync(group.Key, ids, cancellationToken))
                        .ToDictionary(c => c.Id.ToString(CultureInfo.InvariantCulture), c => c.Name);
                foreach (var (_, values, apply) in group)
                    apply(string.Join(", ", values.Select(v => names.GetValueOrDefault(v) ?? v)));
            }
            return labels;
        }

        private static void Elements(IEnumerable<JsonObject> elements, JsonObject data, JsonObject labels, List<(string, List<string>, Action<string>)> walk)
        {
            foreach (var element in elements)
            {
                var type = Str(element["type"]) ?? "text";
                var name = ValueName(element);
                var value = name.Length == 0 ? null : data[name];
                switch (type)
                {
                    case "panel":
                        Elements((element["elements"] as JsonArray ?? new JsonArray()).OfType<JsonObject>(), data, labels, walk);
                        break;

                    case "paneldynamic":
                    {
                        var rows = new JsonArray();
                        foreach (var entry in value as JsonArray ?? new JsonArray())
                        {
                            var rowLabels = new JsonObject();
                            if (entry is JsonObject row)
                                Elements((element["templateElements"] as JsonArray ?? new JsonArray()).OfType<JsonObject>(), row, rowLabels, walk);
                            rows.Add(rowLabels);
                        }
                        if (rows.Count > 0)
                            labels[name] = rows;
                        break;
                    }

                    case "matrix":
                    {
                        // One choice per row: row value → the chosen column's text
                        var byRow = new JsonObject();
                        foreach (var (row, chosen) in value as JsonObject ?? new JsonObject())
                            if (Plain(chosen) is { } v)
                                byRow[row] = ChoiceText(element["columns"], v) ?? v;
                        if (byRow.Count > 0)
                            labels[name] = byRow;
                        break;
                    }

                    case "matrixdropdown":
                    case "matrixdynamic":
                        Grid(element, type, name, value, labels, walk);
                        break;

                    case "boolean":
                        if (value != null)
                        {
                            var on = value.GetValueKind() == JsonValueKind.True || (element["valueTrue"] != null && Plain(element["valueTrue"]) == Plain(value));
                            labels[name] = on ? Text(element["labelTrue"]) ?? "Yes" : Text(element["labelFalse"]) ?? "No";
                        }
                        break;

                    default:
                        if (value != null && ChoiceTypes.Contains(type))
                            Choice(element, type, value, data, labels, name, walk);
                        break;
                }
            }
        }

        /// <summary>A grid's cells: fixed rows (matrixdropdown, by row value) or added rows (matrixdynamic, a list).</summary>
        private static void Grid(JsonObject element, string type, string name, JsonNode? value, JsonObject labels, List<(string, List<string>, Action<string>)> walk)
        {
            // A column takes the grid's cell type and choices unless it has its own
            var columns = (element["columns"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(column => new JsonObject
            {
                ["name"] = column["name"]?.DeepClone(),
                ["type"] = Str(column["cellType"]) is { Length: > 0 } t && t != "default" ? t : Str(element["cellType"]) ?? "dropdown",
                ["choices"] = (column["choices"] ?? element["choices"])?.DeepClone(),
                ["choicesByUrl"] = column["choicesByUrl"]?.DeepClone(),
                ["labelTrue"] = column["labelTrue"]?.DeepClone(),
                ["labelFalse"] = column["labelFalse"]?.DeepClone(),
                ["valueTrue"] = column["valueTrue"]?.DeepClone()
            }).ToList();

            JsonObject RowLabels(JsonObject cells)
            {
                var rowLabels = new JsonObject();
                Elements(columns, cells, rowLabels, walk);
                return rowLabels;
            }

            if (type == "matrixdropdown")
            {
                var byRow = new JsonObject();
                foreach (var (row, cells) in value as JsonObject ?? new JsonObject())
                    if (cells is JsonObject c)
                        byRow[row] = RowLabels(c);
                if (byRow.Count > 0)
                    labels[name] = byRow;
                return;
            }
            var rows = new JsonArray();
            foreach (var entry in value as JsonArray ?? new JsonArray())
                rows.Add(entry is JsonObject cells ? RowLabels(cells) : new JsonObject());
            if (rows.Count > 0)
                labels[name] = rows;
        }

        private static void Choice(JsonObject element, string type, JsonNode value, JsonObject data, JsonObject labels, string name, List<(string, List<string>, Action<string>)> walk)
        {
            var values = value is JsonArray many ? many.Select(ChoiceValue).Where(v => v != null).Cast<string>().ToList()
                : ChoiceValue(value) is { } one ? new List<string> { one } : new List<string>();
            if (values.Count == 0)
                return;
            if (MasterList(element) is { } list)
            {
                labels[name] = string.Join(", ", values);
                walk.Add((list, values, text => labels[name] = text));
                return;
            }
            var other = Plain(data[name + "-Comment"]);
            var texts = values.Select(v => v == "other" && !string.IsNullOrEmpty(other) ? other
                : ChoiceText(type == "rating" ? element["rateValues"] : element["choices"], v) ?? v);
            labels[name] = string.Join(", ", texts);
        }

        /// <summary>A stored choice: the value, or a { value, text } answer's value.</summary>
        private static string? ChoiceValue(JsonNode? node) => node is JsonObject o ? Plain(o["value"]) : Plain(node);

        //private static string? MasterList(JsonObject element)
        //{
        //    var url = Str((element["choicesByUrl"] as JsonObject)?["url"]);
        //    var match = url == null ? null : ListParameter.Match(url);
        //    return match is { Success: true } && match.Groups[1].Value.Length > 0 ? Uri.UnescapeDataString(match.Groups[1].Value) : null;
        //}
        private static string? MasterList(JsonObject element)
        {
            var url = Str((element["choicesByUrl"] as JsonObject)?["url"]);
            var match = url == null ? null : ListParameter.Match(url);

            // Preserve legacy/master-list answer resolution.
            if (match is { Success: true } && match.Groups[1].Value.Length > 0)
                return Uri.UnescapeDataString(match.Groups[1].Value);

            // These forms use the built-in district master through jurisdiction choices.
            if (string.Equals(Str(element["masterList"]), "jurisdiction:district",
                StringComparison.OrdinalIgnoreCase))
                return "district";

            // Also handle saved district questions with the URL but no masterList metadata.
            if (!string.IsNullOrWhiteSpace(url) &&
                Regex.IsMatch(url, @"(?:^|/)Jurisdictions/Choices/district(?:[/?#]|$)",
                    RegexOptions.IgnoreCase))
                return "district";

            return null;
        }

        private static string ValueName(JsonObject element) => Str(element["valueName"]) is { Length: > 0 } v ? v : Str(element["name"]) ?? string.Empty;

        /// <summary>A text or a localised text ({ "default": …, "en": … }).</summary>
        private static string? Text(JsonNode? node) => node switch
        {
            JsonValue => Plain(node),
            JsonObject texts => Plain(texts["default"]) ?? Plain(texts["en"]) ?? texts.Select(t => Plain(t.Value)).FirstOrDefault(t => t != null),
            _ => null
        } is { Length: > 0 } text ? text : null;

        private static string? ChoiceText(JsonNode? choices, string value)
        {
            foreach (var choice in choices as JsonArray ?? new JsonArray())
            {
                if (choice is JsonObject c)
                {
                    if (Plain(c["value"]) == value)
                        return Text(c["text"]) ?? value;
                }
                else if (Plain(choice) == value)
                    return value;
            }
            return null;
        }

        private static string? Str(JsonNode? node) =>
            node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

        private static string? Plain(JsonNode? node) => node?.GetValueKind() switch
        {
            null or JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.String => node.GetValue<string>(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => node.ToJsonString(),
            _ => null
        };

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
    }
}
