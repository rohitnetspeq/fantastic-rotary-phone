using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Licensing.Services
{
    /// <summary>A template that does not parse: the message says what and on which line.</summary>
    public sealed class DocumentTemplateException : Exception
    {
        public DocumentTemplateException(string message) : base(message)
        {
        }
    }

    /// <summary>A rendered template: the HTML, and the files its image filters asked for (<c>__DOC_IMG_n__</c> in the HTML).</summary>
    public sealed class RenderedTemplate
    {
        public string Html { get; init; } = string.Empty;
        public IReadOnlyList<string> ImagePaths { get; init; } = Array.Empty<string>();

        /// <summary>The placeholder an image filter wrote for the file at <paramref name="index"/> of <see cref="ImagePaths"/>.</summary>
        public static string ImagePlaceholder(int index) => $"__DOC_IMG_{index}__";
    }

    /// <summary>
    /// The templates of licences and documents designed without code (Admin → Licences → Templates): HTML with a
    /// Liquid-style subset, no packages, no code run.
    /// <list type="bullet">
    /// <item><c>{{ data.applicantName }}</c>, <c>{{ licence.valid_to | day }}</c>: values, always HTML-encoded.</item>
    /// <item><c>{% if data.type == "NEC" %}…{% elsif … %}…{% else %}…{% endif %}</c>, <c>{% unless … %}</c>; and / or;
    /// ==, !=, &lt;, &gt;, &lt;=, &gt;=, contains. Empty text and empty lists count as false.</item>
    /// <item><c>{% for row in data.plots %}{{ forloop.index }} {{ row.area }}{% else %}none{% endfor %}</c>.</item>
    /// <item><c>{% assign total = data.plots | sum: "value" %}</c>, <c>{% comment %}…{% endcomment %}</c>, <c>{% raw %}…{% endraw %}</c>.</item>
    /// </list>
    /// Filters: see <see cref="Filters"/>. Text comparisons ignore case.
    /// </summary>
    public static class DocumentTemplateEngine
    {
        /// <summary>The filters templates may use (also offered in the template editor).</summary>
        public static readonly IReadOnlyList<string> Filters = new[]
        {
            "default", "upcase", "downcase", "capitalize", "strip", "append", "prepend", "replace", "truncate",
            "day", "date", "fy", "add_days", "add_months", "add_years",
            "money", "number", "in_words", "rupees_in_words", "plus", "minus", "times", "divided_by", "round",
            "size", "first", "last", "join", "sum", "map", "where", "text", "label", "image", "newline_to_br"
        };

        private const int MaxLoopItems = 5000;
        private const int MaxOutput = 4 * 1024 * 1024;
        private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

        /// <summary>The template's nodes; throws <see cref="DocumentTemplateException"/> when it does not parse.</summary>
        public static ParsedTemplate Parse(string body) => new(new Parser(body ?? string.Empty).ParseAll());

        /// <summary>Null when the body parses, else what is wrong.</summary>
        public static string? Validate(string body)
        {
            try
            {
                Parse(body);
                return null;
            }
            catch (DocumentTemplateException ex)
            {
                return ex.Message;
            }
        }

        public sealed class ParsedTemplate
        {
            private readonly List<Node> _nodes;

            internal ParsedTemplate(List<Node> nodes) => _nodes = nodes;

            /// <summary>Renders with <paramref name="model"/> as the top-level names (data, licence, reports…).</summary>
            public RenderedTemplate Render(JsonObject model)
            {
                var context = new Context(model);
                var output = new StringBuilder();
                RenderNodes(_nodes, context, output);
                return new RenderedTemplate { Html = output.ToString(), ImagePaths = context.Images };
            }
        }

        // ================================================================== nodes

        internal abstract class Node
        {
            public abstract void Render(Context context, StringBuilder output);
        }

        private sealed class TextNode : Node
        {
            private readonly string _text;
            public TextNode(string text) => _text = text;
            public override void Render(Context context, StringBuilder output) => Append(output, _text);
        }

        private sealed class OutputNode : Node
        {
            private readonly Expr _expr;
            public OutputNode(Expr expr) => _expr = expr;

            public override void Render(Context context, StringBuilder output)
            {
                var value = _expr.Evaluate(context);
                Append(output, value is RawHtml raw ? raw.Html : WebUtility.HtmlEncode(Values.Text(value)));
            }
        }

        private sealed class IfNode : Node
        {
            public readonly List<(Condition? When, List<Node> Body)> Branches = new();

            public override void Render(Context context, StringBuilder output)
            {
                foreach (var (when, body) in Branches)
                {
                    if (when == null || when.Holds(context))
                    {
                        RenderNodes(body, context, output);
                        return;
                    }
                }
            }
        }

        private sealed class ForNode : Node
        {
            public string Variable = string.Empty;
            public Expr Source = null!;
            public List<Node> Body = new();
            public List<Node>? Empty;

            public override void Render(Context context, StringBuilder output)
            {
                var items = Values.Items(Source.Evaluate(context)).Take(MaxLoopItems).ToList();
                if (items.Count == 0)
                {
                    if (Empty != null)
                        RenderNodes(Empty, context, output);
                    return;
                }
                var scope = new Dictionary<string, object?>(StringComparer.Ordinal);
                context.Scopes.Push(scope);
                try
                {
                    for (var i = 0; i < items.Count; i++)
                    {
                        scope[Variable] = items[i];
                        scope["forloop"] = new Dictionary<string, object?>(StringComparer.Ordinal)
                        {
                            ["index"] = (decimal)(i + 1),
                            ["index0"] = (decimal)i,
                            ["first"] = i == 0,
                            ["last"] = i == items.Count - 1,
                            ["length"] = (decimal)items.Count
                        };
                        RenderNodes(Body, context, output);
                    }
                }
                finally
                {
                    context.Scopes.Pop();
                }
            }
        }

        private sealed class AssignNode : Node
        {
            private readonly string _name;
            private readonly Expr _expr;

            public AssignNode(string name, Expr expr)
            {
                _name = name;
                _expr = expr;
            }

            // Assigned names live until the end of the template (as in Liquid), also when set inside a loop
            public override void Render(Context context, StringBuilder output) => context.Globals[_name] = _expr.Evaluate(context);
        }

        private static void RenderNodes(List<Node> nodes, Context context, StringBuilder output)
        {
            foreach (var node in nodes)
                node.Render(context, output);
        }

        private static void Append(StringBuilder output, string text)
        {
            if (output.Length + text.Length > MaxOutput)
                throw new DocumentTemplateException("The document is too large.");
            output.Append(text);
        }

        internal sealed class Context
        {
            public Context(JsonObject model) => Model = model;

            public JsonObject Model { get; }
            public Dictionary<string, object?> Globals { get; } = new(StringComparer.Ordinal);
            public Stack<Dictionary<string, object?>> Scopes { get; } = new();
            public List<string> Images { get; } = new();

            public object? Lookup(string name)
            {
                foreach (var scope in Scopes)
                    if (scope.TryGetValue(name, out var value))
                        return value;
                if (Globals.TryGetValue(name, out var global))
                    return global;
                return Values.Get(Model, name);
            }
        }

        /// <summary>HTML a filter made safe itself (e.g. newline_to_br encodes, then adds &lt;br&gt;).</summary>
        private sealed record RawHtml(string Html);

        // ================================================================== expressions

        private sealed class Expr
        {
            public Func<Context, object?> Primary = _ => null;
            /// <summary>For a path (data.district, row.landType): the text kept beside the answer (DocumentModel.LabelsKey).</summary>
            public Func<Context, object?>? Label;
            public List<(string Name, List<Expr> Args)> FilterCalls = new();

            public object? Evaluate(Context context)
            {
                var value = Primary(context);
                for (var i = 0; i < FilterCalls.Count; i++)
                {
                    var (name, args) = FilterCalls[i];
                    // label right after a path: the form's text for the answer; else (no text kept) the answer itself
                    if (name == "label" && i == 0 && Label != null)
                        value = Values.Normalize(Label(context)) is string { Length: > 0 } text ? text : value;
                    else
                        value = ApplyFilter(name, value, args.Select(a => a.Evaluate(context)).ToList(), context);
                }
                return value;
            }
        }

        private sealed class Condition
        {
            public readonly List<(string? Joiner, Expr Left, string? Op, Expr? Right)> Parts = new();
            public bool Negate;

            public bool Holds(Context context)
            {
                bool? result = null;
                foreach (var (joiner, left, op, right) in Parts)
                {
                    var holds = Compare(left.Evaluate(context), op, right?.Evaluate(context));
                    result = result == null ? holds : joiner == "and" ? result.Value && holds : result.Value || holds;
                }
                return Negate ? !(result ?? false) : result ?? false;
            }

            private static bool Compare(object? left, string? op, object? right)
            {
                switch (op)
                {
                    case null:
                        return Values.Truthy(left);
                    case "==":
                        return Values.Same(left, right);
                    case "!=" or "<>":
                        return !Values.Same(left, right);
                    case "contains":
                        if (left is string s)
                            return s.Contains(Values.Text(right), StringComparison.OrdinalIgnoreCase);
                        return Values.Items(left).Any(item => Values.Same(item, right));
                    default:
                        var a = Values.Number(left);
                        var b = Values.Number(right);
                        if (a != null && b != null)
                            return op switch { "<" => a < b, ">" => a > b, "<=" => a <= b, _ => a >= b };
                        if (Values.Date(left) is { } da && Values.Date(right) is { } db)
                            return op switch { "<" => da < db, ">" => da > db, "<=" => da <= db, _ => da >= db };
                        var c = string.Compare(Values.Text(left), Values.Text(right), StringComparison.OrdinalIgnoreCase);
                        return op switch { "<" => c < 0, ">" => c > 0, "<=" => c <= 0, _ => c >= 0 };
                }
            }
        }

        // ================================================================== filters

        private static object? ApplyFilter(string name, object? value, List<object?> args, Context context)
        {
            object? Arg(int i) => i < args.Count ? args[i] : null;
            string ArgText(int i) => Values.Text(Arg(i));
            decimal ArgNumber(int i) => Values.Number(Arg(i)) ?? 0m;

            switch (name)
            {
                case "default":
                    return Values.Truthy(value) ? value : Arg(0);
                case "upcase":
                    return Values.Text(value).ToUpper(India);
                case "downcase":
                    return Values.Text(value).ToLower(India);
                case "capitalize":
                    var text = Values.Text(value);
                    return text.Length == 0 ? text : char.ToUpper(text[0], India) + text[1..];
                case "strip":
                    return Values.Text(value).Trim();
                case "append":
                    return Values.Text(value) + ArgText(0);
                case "prepend":
                    return ArgText(0) + Values.Text(value);
                case "replace":
                    return ArgText(0).Length == 0 ? Values.Text(value) : Values.Text(value).Replace(ArgText(0), ArgText(1), StringComparison.Ordinal);
                case "truncate":
                    var full = Values.Text(value);
                    var length = (int)Math.Max(1, ArgNumber(0) == 0 ? 50 : ArgNumber(0));
                    return full.Length <= length ? full : full[..length] + "…";

                case "day":
                    return Values.Date(value)?.ToString("dd MMM yyyy", India);
                case "date":
                    var format = ArgText(0);
                    return Values.Date(value)?.ToString(format.Length == 0 ? "dd MMM yyyy" : format, India);
                case "fy":
                    return Values.Date(value) is { } day ? FinancialYear(day) : null;
                case "add_days":
                    return Values.Date(value)?.AddDays((double)ArgNumber(0));
                case "add_months":
                    return Values.Date(value)?.AddMonths((int)ArgNumber(0));
                case "add_years":
                    return Values.Date(value)?.AddYears((int)ArgNumber(0));

                case "money":
                    return Values.Number(value) is { } amount ? "₹" + amount.ToString("#,##0.00", India) : null;
                case "number":
                    var decimals = (int)Math.Clamp(ArgNumber(0), 0, 6);
                    return Values.Number(value)?.ToString("#,##0" + (decimals > 0 ? "." + new string('0', decimals) : ""), India);
                case "in_words":
                    return Values.Number(value) is { } n ? NumberWords.Indian(n) : null;
                case "rupees_in_words":
                    return Values.Number(value) is { } rupees ? NumberWords.Rupees(rupees) : null;
                case "plus":
                    return (Values.Number(value) ?? 0m) + ArgNumber(0);
                case "minus":
                    return (Values.Number(value) ?? 0m) - ArgNumber(0);
                case "times":
                    return (Values.Number(value) ?? 0m) * ArgNumber(0);
                case "divided_by":
                    return ArgNumber(0) == 0 ? null : (Values.Number(value) ?? 0m) / ArgNumber(0);
                case "round":
                    return Values.Number(value) is { } r ? Math.Round(r, (int)Math.Clamp(ArgNumber(0), 0, 6), MidpointRounding.AwayFromZero) : null;

                case "size":
                    return value is string str ? str.Length : (decimal)Values.Items(value).Count();
                case "first":
                    return Values.Items(value).FirstOrDefault();
                case "last":
                    return Values.Items(value).LastOrDefault();
                case "join":
                    return string.Join(args.Count == 0 ? ", " : ArgText(0), Values.Items(value).Select(Values.Text).Where(t => t.Length > 0));
                case "sum":
                    var field = ArgText(0);
                    return Values.Items(value).Sum(item => Values.Number(field.Length == 0 ? item : Values.Get(item, field)) ?? 0m);
                case "map":
                    return Values.Items(value).Select(item => Values.Get(item, ArgText(0))).ToList();
                case "where":
                    return Values.Items(value).Where(item => args.Count < 2
                        ? Values.Truthy(Values.Get(item, ArgText(0)))
                        : Values.Same(Values.Get(item, ArgText(0)), Arg(1))).ToList();
                case "text":
                    return Values.Text(value);
                case "label":
                    // Not on a path (e.g. after another filter): a { value, text } answer prints its text anyway
                    return value;
                case "image":
                    // A file answer (SurveyJS [{ name, content }]) or an address: the host puts in the file (data URI)
                    var path = Values.FilePath(value);
                    if (path == null)
                        return RenderedTemplate.ImagePlaceholder(-1);
                    context.Images.Add(path);
                    return RenderedTemplate.ImagePlaceholder(context.Images.Count - 1);
                case "newline_to_br":
                    return new RawHtml(WebUtility.HtmlEncode(Values.Text(value)).Replace("\r\n", "\n").Replace("\n", "<br />"));
                default:
                    return value;
            }
        }

        public static string FinancialYear(DateTime date)
        {
            var start = date.Month >= 4 ? date.Year : date.Year - 1;
            return $"{start}-{(start + 1) % 100:00}";
        }

        // ================================================================== values

        /// <summary>Runtime values: null, string, decimal, bool, DateTime, JSON objects / arrays, lists and dictionaries.</summary>
        internal static class Values
        {
            public static object? Normalize(object? value) => value switch
            {
                JsonValue json when json.TryGetValue<string>(out var s) => s,
                JsonValue json when json.TryGetValue<bool>(out var b) => b,
                JsonValue json when json.TryGetValue<decimal>(out var d) => d,
                JsonValue json when json.TryGetValue<double>(out var f) => (decimal)f,
                JsonValue json when json.TryGetValue<DateTime>(out var t) => t,
                JsonValue json => json.ToJsonString(),
                int i => (decimal)i,
                long l => (decimal)l,
                double f => (decimal)f,
                _ => value
            };

            public static object? Get(object? target, string key)
            {
                target = Normalize(target);
                switch (target)
                {
                    case JsonObject obj:
                        if (obj.TryGetPropertyValue(key, out var node))
                            return Normalize(node);
                        var match = obj.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
                        return match.Key == null ? null : Normalize(match.Value);
                    case IDictionary<string, object?> dictionary:
                        return dictionary.TryGetValue(key, out var value) ? Normalize(value) : null;
                    case JsonArray or IList<object?>:
                        var items = Items(target).ToList();
                        if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                            return index >= 0 && index < items.Count ? items[index] : null;
                        return key switch { "size" => (decimal)items.Count, "first" => items.FirstOrDefault(), "last" => items.LastOrDefault(), _ => null };
                    case string text when key == "size":
                        return (decimal)text.Length;
                    default:
                        return null;
                }
            }

            public static IEnumerable<object?> Items(object? value) => Normalize(value) switch
            {
                JsonArray array => array.Select(Normalize),
                IList<object?> list => list.Select(Normalize),
                null => Enumerable.Empty<object?>(),
                string s when s.Length == 0 => Enumerable.Empty<object?>(),
                var single => new[] { single }
            };

            public static bool Truthy(object? value) => Normalize(value) switch
            {
                null => false,
                bool b => b,
                string s => s.Length > 0,
                JsonArray array => array.Count > 0,
                IList<object?> list => list.Count > 0,
                _ => true
            };

            public static string Text(object? value) => Normalize(value) switch
            {
                null => string.Empty,
                string s => s,
                bool b => b ? "Yes" : "No",
                decimal d => d.ToString("0.############", CultureInfo.InvariantCulture),
                DateTime t => t.TimeOfDay == TimeSpan.Zero ? t.ToString("dd MMM yyyy", India) : t.ToString("dd MMM yyyy HH:mm", India),
                RawHtml raw => raw.Html,
                JsonArray or IList<object?> => string.Join(", ", Items(value).Select(Text).Where(t => t.Length > 0)),
                // A choice stored as { value, text } or a file { name, content }: its text / name
                JsonObject or IDictionary<string, object?> => Text(Get(value, "text") ?? Get(value, "name")),
                var other => other.ToString() ?? string.Empty
            };

            public static decimal? Number(object? value) => Normalize(value) switch
            {
                decimal d => d,
                bool => null,
                string s when decimal.TryParse(s.Replace(",", string.Empty), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) => d,
                _ => null
            };

            public static DateTime? Date(object? value)
            {
                value = Normalize(value);
                if (value is DateTime date)
                    return date.Kind == DateTimeKind.Utc ? date.ToLocalTime() : date;
                if (value is string s && s.Length is >= 8 and <= 40 && char.IsDigit(s[0])
                    && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
                    return parsed.Kind == DateTimeKind.Utc ? parsed.ToLocalTime() : parsed;
                if (value is string today && string.Equals(today, "today", StringComparison.OrdinalIgnoreCase))
                    return DateTime.Today;
                return null;
            }

            public static bool Same(object? left, object? right)
            {
                left = Normalize(left);
                right = Normalize(right);
                if (left == null || right == null)
                    return !Truthy(left) && !Truthy(right);
                if (Number(left) is { } a && Number(right) is { } b)
                    return a == b;
                if (left is bool lb && right is bool rb)
                    return lb == rb;
                // A choice { value, text } matches its value or its text
                if (left is JsonObject or IDictionary<string, object?>)
                    return Same(Get(left, "value"), right) || Same(Get(left, "text"), right);
                return string.Equals(Text(left), Text(right), StringComparison.OrdinalIgnoreCase);
            }

            /// <summary>The stored address of a file answer: the first file's content, or the text itself.</summary>
            public static string? FilePath(object? value)
            {
                value = Normalize(value);
                if (value is JsonArray or IList<object?>)
                    return Items(value).Select(FilePath).FirstOrDefault(p => p != null);
                var path = value is JsonObject or IDictionary<string, object?> ? Text(Get(value, "content")) : Text(value);
                return string.IsNullOrWhiteSpace(path) ? null : path.Trim();
            }
        }

        // ================================================================== parser

        private sealed class Parser
        {
            private static readonly HashSet<string> BlockEnds = new(StringComparer.Ordinal) { "elsif", "else", "endif", "endunless", "endfor" };

            private readonly string _source;
            private int _position;

            public Parser(string source) => _source = source;

            public List<Node> ParseAll()
            {
                var nodes = ParseUntil(out var end);
                if (end != null)
                    throw Error($"'{{% {end.Value.Name} %}}' has no opening tag", end.Value.At);
                return nodes;
            }

            /// <summary>Nodes up to the next block tag (elsif / else / end…), which is returned.</summary>
            private List<Node> ParseUntil(out (string Name, string Args, int At)? end)
            {
                var nodes = new List<Node>();
                end = null;
                while (_position < _source.Length)
                {
                    var output = _source.IndexOf("{{", _position, StringComparison.Ordinal);
                    var tag = _source.IndexOf("{%", _position, StringComparison.Ordinal);
                    var next = output < 0 ? tag : tag < 0 ? output : Math.Min(output, tag);
                    if (next < 0)
                    {
                        nodes.Add(new TextNode(_source[_position..]));
                        _position = _source.Length;
                        break;
                    }
                    if (next > _position)
                        nodes.Add(new TextNode(_source[_position..next]));

                    var isOutput = next == output;
                    var close = _source.IndexOf(isOutput ? "}}" : "%}", next + 2, StringComparison.Ordinal);
                    if (close < 0)
                        throw Error(isOutput ? "'{{' is not closed with '}}'" : "'{%' is not closed with '%}'", next);
                    var inner = _source[(next + 2)..close].Trim('-', ' ', '\t', '\r', '\n');
                    _position = close + 2;

                    if (isOutput)
                    {
                        if (inner.Length == 0)
                            throw Error("'{{ }}' is empty", next);
                        nodes.Add(new OutputNode(ParseExpression(inner, next)));
                        continue;
                    }

                    var space = inner.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });
                    var name = (space < 0 ? inner : inner[..space]).ToLowerInvariant();
                    var args = space < 0 ? string.Empty : inner[(space + 1)..].Trim();
                    if (BlockEnds.Contains(name))
                    {
                        end = (name, args, next);
                        return nodes;
                    }
                    nodes.Add(ParseTag(name, args, next));
                }
                return nodes;
            }

            private Node ParseTag(string name, string args, int at)
            {
                switch (name)
                {
                    case "if":
                    case "unless":
                    {
                        var node = new IfNode();
                        var condition = ParseCondition(args, at);
                        condition.Negate = name == "unless";
                        var closing = name == "if" ? "endif" : "endunless";
                        while (true)
                        {
                            var body = ParseUntil(out var end);
                            node.Branches.Add((condition, body));
                            if (end == null)
                                throw Error($"'{{% {name} %}}' is not closed with '{{% {closing} %}}'", at);
                            if (end.Value.Name == closing)
                                return node;
                            if (end.Value.Name == "elsif" && name == "if")
                            {
                                condition = ParseCondition(end.Value.Args, end.Value.At);
                                continue;
                            }
                            if (end.Value.Name == "else")
                            {
                                var otherwise = ParseUntil(out var last);
                                if (last?.Name != closing)
                                    throw Error($"'{{% {name} %}}' is not closed with '{{% {closing} %}}'", at);
                                node.Branches.Add((null, otherwise));
                                return node;
                            }
                            throw Error($"'{{% {end.Value.Name} %}}' does not belong here", end.Value.At);
                        }
                    }
                    case "for":
                    {
                        var match = Regex.Match(args, @"^([A-Za-z_][A-Za-z0-9_]*)\s+in\s+(.+)$", RegexOptions.Singleline);
                        if (!match.Success)
                            throw Error("Write a loop as {% for row in data.rows %}", at);
                        var node = new ForNode { Variable = match.Groups[1].Value, Source = ParseExpression(match.Groups[2].Value, at) };
                        node.Body = ParseUntil(out var end);
                        if (end?.Name == "else")
                        {
                            node.Empty = ParseUntil(out end);
                        }
                        if (end?.Name != "endfor")
                            throw Error("'{% for %}' is not closed with '{% endfor %}'", at);
                        return node;
                    }
                    case "assign":
                    {
                        var match = Regex.Match(args, @"^([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.+)$", RegexOptions.Singleline);
                        if (!match.Success)
                            throw Error("Write an assignment as {% assign total = data.plots | sum: \"value\" %}", at);
                        return new AssignNode(match.Groups[1].Value, ParseExpression(match.Groups[2].Value, at));
                    }
                    case "comment":
                    case "raw":
                    {
                        var closing = name == "comment" ? "endcomment" : "endraw";
                        var found = Regex.Match(_source[_position..], @"\{%-?\s*" + closing + @"\s*-?%\}");
                        if (!found.Success)
                            throw Error($"'{{% {name} %}}' is not closed with '{{% {closing} %}}'", at);
                        var content = _source.Substring(_position, found.Index);
                        _position += found.Index + found.Length;
                        return new TextNode(name == "raw" ? content : string.Empty);
                    }
                    default:
                        throw Error($"Unknown tag '{{% {name} %}}' (use if, elsif, else, unless, for, assign, comment, raw)", at);
                }
            }

            private Condition ParseCondition(string text, int at)
            {
                var tokens = Tokenize(text, at);
                var condition = new Condition();
                var index = 0;
                string? joiner = null;
                while (true)
                {
                    var left = ParseExpressionTokens(tokens, ref index, at);
                    string? op = null;
                    Expr? right = null;
                    if (index < tokens.Count && (tokens[index].Kind == TokenKind.Operator || tokens[index].Is("contains")))
                    {
                        op = tokens[index].Text.ToLowerInvariant();
                        index++;
                        right = ParseExpressionTokens(tokens, ref index, at);
                    }
                    condition.Parts.Add((joiner, left, op, right));
                    if (index >= tokens.Count)
                        return condition;
                    if (tokens[index].Is("and") || tokens[index].Is("or"))
                    {
                        joiner = tokens[index].Text;
                        index++;
                        continue;
                    }
                    throw Error($"Unexpected '{tokens[index].Text}' in the condition", at);
                }
            }

            private Expr ParseExpression(string text, int at)
            {
                var tokens = Tokenize(text, at);
                var index = 0;
                var expr = ParseExpressionTokens(tokens, ref index, at);
                if (index < tokens.Count)
                    throw Error($"Unexpected '{tokens[index].Text}'", at);
                return expr;
            }

            private Expr ParseExpressionTokens(List<Token> tokens, ref int index, int at)
            {
                var expr = new Expr { Primary = ParsePrimary(tokens, ref index, at, out var label), Label = label };
                while (index < tokens.Count && tokens[index].Kind == TokenKind.Pipe)
                {
                    index++;
                    if (index >= tokens.Count || tokens[index].Kind != TokenKind.Name)
                        throw Error("A filter name is missing after '|'", at);
                    var name = tokens[index].Text.ToLowerInvariant();
                    if (!Filters.Contains(name))
                        throw Error($"Unknown filter '{name}' (use {string.Join(", ", Filters)})", at);
                    index++;
                    var args = new List<Expr>();
                    if (index < tokens.Count && tokens[index].Kind == TokenKind.Colon)
                    {
                        do
                        {
                            index++;
                            args.Add(new Expr { Primary = ParsePrimary(tokens, ref index, at, out _) });
                        }
                        while (index < tokens.Count && tokens[index].Kind == TokenKind.Comma);
                    }
                    expr.FilterCalls.Add((name, args));
                }
                return expr;
            }

            private Func<Context, object?> ParsePrimary(List<Token> tokens, ref int index, int at, out Func<Context, object?>? label)
            {
                label = null;
                if (index >= tokens.Count)
                    throw Error("A value is missing", at);
                var token = tokens[index++];
                switch (token.Kind)
                {
                    case TokenKind.String:
                        var text = token.Text;
                        return _ => text;
                    case TokenKind.Number:
                        var number = decimal.Parse(token.Text, NumberStyles.Number, CultureInfo.InvariantCulture);
                        return _ => number;
                    case TokenKind.Name:
                        switch (token.Text)
                        {
                            case "true": return _ => true;
                            case "false": return _ => false;
                            case "nil" or "null" or "blank" or "empty": return _ => null;
                        }
                        var segments = new List<Func<Context, string>> { };
                        var first = token.Text;
                        while (index < tokens.Count)
                        {
                            if (tokens[index].Kind == TokenKind.Dot && index + 1 < tokens.Count && tokens[index + 1].Kind is TokenKind.Name or TokenKind.Number)
                            {
                                var key = tokens[index + 1].Text;
                                segments.Add(_ => key);
                                index += 2;
                            }
                            else if (tokens[index].Kind == TokenKind.OpenBracket)
                            {
                                index++;
                                var inner = ParsePrimary(tokens, ref index, at, out _);
                                if (index >= tokens.Count || tokens[index].Kind != TokenKind.CloseBracket)
                                    throw Error("'[' is not closed with ']'", at);
                                index++;
                                segments.Add(c => Values.Text(inner(c)));
                            }
                            else
                            {
                                break;
                            }
                        }
                        if (segments.Count > 0)
                            label = context =>
                            {
                                var parent = context.Lookup(first);
                                foreach (var segment in segments.Take(segments.Count - 1))
                                    parent = Values.Get(parent, segment(context));
                                return Values.Get(Values.Get(parent, DocumentModel.LabelsKey), segments[^1](context));
                            };
                        return context =>
                        {
                            var value = context.Lookup(first);
                            foreach (var segment in segments)
                                value = Values.Get(value, segment(context));
                            return value;
                        };
                    default:
                        throw Error($"Unexpected '{token.Text}'", at);
                }
            }

            private List<Token> Tokenize(string text, int at)
            {
                var tokens = new List<Token>();
                var i = 0;
                while (i < text.Length)
                {
                    var c = text[i];
                    if (char.IsWhiteSpace(c))
                    {
                        i++;
                    }
                    else if (c is '"' or '\'')
                    {
                        var end = text.IndexOf(c, i + 1);
                        if (end < 0)
                            throw Error("A quoted text is not closed", at);
                        tokens.Add(new Token(TokenKind.String, text[(i + 1)..end]));
                        i = end + 1;
                    }
                    else if (c is '=' or '!' or '<' or '>')
                    {
                        var two = i + 1 < text.Length ? text.Substring(i, 2) : string.Empty;
                        if (two is "==" or "!=" or "<=" or ">=" or "<>")
                        {
                            tokens.Add(new Token(TokenKind.Operator, two));
                            i += 2;
                        }
                        else if (c is '<' or '>')
                        {
                            tokens.Add(new Token(TokenKind.Operator, c.ToString()));
                            i++;
                        }
                        else
                        {
                            throw Error(c == '=' ? "Compare with '==', not '='" : $"Unexpected '{c}'", at);
                        }
                    }
                    else if (c == '|') { tokens.Add(new Token(TokenKind.Pipe, "|")); i++; }
                    else if (c == ':') { tokens.Add(new Token(TokenKind.Colon, ":")); i++; }
                    else if (c == ',') { tokens.Add(new Token(TokenKind.Comma, ",")); i++; }
                    else if (c == '.') { tokens.Add(new Token(TokenKind.Dot, ".")); i++; }
                    else if (c == '[') { tokens.Add(new Token(TokenKind.OpenBracket, "[")); i++; }
                    else if (c == ']') { tokens.Add(new Token(TokenKind.CloseBracket, "]")); i++; }
                    else if (char.IsLetterOrDigit(c) || c is '_' or '-')
                    {
                        var start = i;
                        while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '_' or '-'))
                            i++;
                        var word = text[start..i];
                        // 12.50 is one number; a.b is a path
                        if (Regex.IsMatch(word, @"^-?\d+$") && i + 1 < text.Length && text[i] == '.' && char.IsDigit(text[i + 1])
                            && (tokens.Count == 0 || tokens[^1].Kind != TokenKind.Dot))
                        {
                            var fraction = i + 1;
                            while (fraction < text.Length && char.IsDigit(text[fraction]))
                                fraction++;
                            word = text[start..fraction];
                            i = fraction;
                        }
                        var isNumber = Regex.IsMatch(word, @"^-?\d+(\.\d+)?$") && (tokens.Count == 0 || tokens[^1].Kind != TokenKind.Dot);
                        tokens.Add(new Token(isNumber ? TokenKind.Number : TokenKind.Name, word));
                    }
                    else
                    {
                        throw Error($"Unexpected '{c}'", at);
                    }
                }
                return tokens;
            }

            private DocumentTemplateException Error(string message, int at)
            {
                var line = 1;
                for (var i = 0; i < at && i < _source.Length; i++)
                    if (_source[i] == '\n')
                        line++;
                return new DocumentTemplateException($"Line {line}: {message}.");
            }
        }

        private enum TokenKind { Name, String, Number, Operator, Pipe, Colon, Comma, Dot, OpenBracket, CloseBracket }

        private readonly record struct Token(TokenKind Kind, string Text)
        {
            public bool Is(string word) => Kind == TokenKind.Name && string.Equals(Text, word, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Amounts in words, Indian style (thousand, lakh, crore).</summary>
    public static class NumberWords
    {
        private static readonly string[] Ones =
        {
            "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve",
            "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen"
        };

        private static readonly string[] Tens = { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };

        /// <summary>123456 → "One Lakh Twenty Three Thousand Four Hundred Fifty Six" (the whole part).</summary>
        public static string Indian(decimal number)
        {
            var whole = (long)Math.Truncate(Math.Abs(number));
            var words = whole == 0 ? Ones[0] : Words(whole);
            return number < 0 ? "Minus " + words : words;
        }

        /// <summary>1250.50 → "Rupees One Thousand Two Hundred Fifty and Fifty Paise Only".</summary>
        public static string Rupees(decimal amount)
        {
            amount = Math.Round(Math.Abs(amount), 2, MidpointRounding.AwayFromZero);
            var rupees = (long)Math.Truncate(amount);
            var paise = (int)((amount - rupees) * 100);
            var text = "Rupees " + (rupees == 0 ? Ones[0] : Words(rupees));
            if (paise > 0)
                text += " and " + Words(paise) + " Paise";
            return text + " Only";
        }

        private static string Words(long n)
        {
            var parts = new List<string>();
            if (n >= 10_000_000)
            {
                parts.Add(Words(n / 10_000_000) + " Crore");
                n %= 10_000_000;
            }
            if (n >= 100_000)
            {
                parts.Add(Words(n / 100_000) + " Lakh");
                n %= 100_000;
            }
            if (n >= 1000)
            {
                parts.Add(Words(n / 1000) + " Thousand");
                n %= 1000;
            }
            if (n >= 100)
            {
                parts.Add(Ones[n / 100] + " Hundred");
                n %= 100;
            }
            if (n >= 20)
            {
                parts.Add(Tens[n / 10] + (n % 10 > 0 ? " " + Ones[n % 10] : string.Empty));
            }
            else if (n > 0)
            {
                parts.Add(Ones[n]);
            }
            return string.Join(" ", parts);
        }
    }
}
