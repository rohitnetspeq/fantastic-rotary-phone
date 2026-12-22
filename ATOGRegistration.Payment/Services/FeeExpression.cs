using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ATOGRegistration.Payment.Services
{
    /// <summary>A formula or condition of a fee line could not be read or worked out.</summary>
    public sealed class FeeExpressionException : Exception
    {
        public FeeExpressionException(string message) : base(message) { }
    }

    /// <summary>
    /// The names a fee formula can read. "data.x" (or plain "x") is the form's answer x; "row.x" the current row of a
    /// per-row line; "fee.code" the amount of an earlier line with that code; "subtotal" the sum of the lines so far;
    /// other names (e.g. "renewal.daysLate") come from the host's variables.
    /// </summary>
    public sealed class FeeScope
    {
        public object? Data { get; init; }
        public IReadOnlyDictionary<string, object?> Variables { get; init; } = new Dictionary<string, object?>();
        public object? Row { get; init; }
        public Dictionary<string, object?> Fees { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        public decimal Subtotal { get; init; }

        public FeeScope WithRow(object? row) => new() { Data = Data, Variables = Variables, Row = row, Fees = Fees, Subtotal = Subtotal };

        /// <summary>
        /// A line's form field: "row.x", a host value ("renewal.daysLate"), or the form's answer ("data.x" or "x"),
        /// never fee./subtotal (an answer may be called "fee").
        /// </summary>
        internal object? ResolveField(IReadOnlyList<string> path)
        {
            var head = path[0];
            if (head.Equals("row", StringComparison.OrdinalIgnoreCase))
                return path.Count == 1 ? Row : FeeValues.Walk(Row, path, 1);
            if (head.Equals("data", StringComparison.OrdinalIgnoreCase))
                return path.Count == 1 ? Data : FeeValues.Walk(Data, path, 1);
            if (path.Count > 1)
            {
                foreach (var pair in Variables)
                {
                    if (pair.Key.Equals(head, StringComparison.OrdinalIgnoreCase))
                        return FeeValues.Walk(pair.Value, path, 1);
                }
            }
            return FeeValues.Walk(Data, path, 0);
        }

        internal object? Resolve(IReadOnlyList<string> path)
        {
            var head = path[0];
            if (path.Count == 1 && head.Equals("subtotal", StringComparison.OrdinalIgnoreCase))
                return Subtotal;
            if (head.Equals("data", StringComparison.OrdinalIgnoreCase))
                return path.Count == 1 ? Data : FeeValues.Walk(Data, path, 1);
            if (head.Equals("row", StringComparison.OrdinalIgnoreCase))
                return path.Count == 1 ? Row : FeeValues.Walk(Row, path, 1);
            if (head.Equals("fee", StringComparison.OrdinalIgnoreCase) && path.Count > 1)
                return FeeValues.Walk(Fees, path, 1);
            foreach (var pair in Variables)
            {
                if (pair.Key.Equals(head, StringComparison.OrdinalIgnoreCase))
                    return path.Count == 1 ? pair.Value : FeeValues.Walk(pair.Value, path, 1);
            }
            return FeeValues.Walk(Data, path, 0);
        }
    }

    /// <summary>
    /// Values a formula works with: decimal, string, bool, null, lists (List&lt;object?&gt;) and records
    /// (Dictionary&lt;string, object?&gt;, case-insensitive), read from the form's JSON.
    /// </summary>
    public static class FeeValues
    {
        public static object? FromJson(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                using var document = JsonDocument.Parse(json);
                return FromJson(document.RootElement);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public static object? FromJson(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject()
                .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => FromJson(g.Last().Value), StringComparer.OrdinalIgnoreCase),
            JsonValueKind.Array => element.EnumerateArray().Select(FromJson).ToList(),
            JsonValueKind.Number => element.TryGetDecimal(out var d) ? d : (decimal)element.GetDouble(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };

        internal static object? Walk(object? current, IReadOnlyList<string> path, int start)
        {
            for (var i = start; i < path.Count && current != null; i++)
            {
                var part = path[i];
                current = current switch
                {
                    IDictionary<string, object?> record => record.TryGetValue(part, out var value) ? value : null,
                    List<object?> list when int.TryParse(part, out var index) => index >= 0 && index < list.Count ? list[index] : null,
                    _ => null
                };
            }
            return current;
        }

        /// <summary>A number from a number, numeric text ("1,200.50"), or true (1) / false (0); null otherwise.</summary>
        public static decimal? Number(object? value) => value switch
        {
            decimal d => d,
            bool b => b ? 1 : 0,
            string s when decimal.TryParse(s.Replace(",", string.Empty).Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null
        };

        public static bool Truthy(object? value) => value switch
        {
            null => false,
            bool b => b,
            decimal d => d != 0,
            string s => s.Length > 0 && !s.Equals("false", StringComparison.OrdinalIgnoreCase) && s != "0",
            List<object?> list => list.Count > 0,
            _ => true
        };

        /// <summary>
        /// The answers a multiple-choice question holds: a list of values, or a record of value → true (checked boxes);
        /// a single answer is a one-item list; nothing answered is empty.
        /// </summary>
        public static List<object?> Items(object? value) => value switch
        {
            null => new List<object?>(),
            List<object?> list => list,
            IDictionary<string, object?> record => record.Where(p => Truthy(p.Value)).Select(p => (object?)p.Key).ToList(),
            _ => new List<object?> { value }
        };

        public static string Text(object? value) => value switch
        {
            null => string.Empty,
            decimal d => d.ToString(CultureInfo.InvariantCulture),
            bool b => b ? "true" : "false",
            string s => s,
            _ => string.Empty
        };

        public static bool Same(object? a, object? b)
        {
            if (a == null || b == null)
                return (a == null || a is string { Length: 0 }) && (b == null || b is string { Length: 0 });
            if (a is bool || b is bool)
                return Truthy(a) == Truthy(b);
            var x = Number(a);
            var y = Number(b);
            if (x != null && y != null && (a is decimal || b is decimal))
                return x == y;
            return string.Equals(Text(a).Trim(), Text(b).Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// A small, safe formula language for fee lines (nothing but arithmetic on the given values: no code runs).
    /// <list type="bullet">
    /// <item>Values: 12.5, 'text' or "text", true, false, null, [1, 2], names like data.rooms, row.qty, fee.base,
    /// subtotal, renewal.daysLate.</item>
    /// <item>Operators: + - * / % ( ), = == != &lt;&gt; &lt; &lt;= &gt; &gt;=, and or not (&amp;&amp; || !),
    /// x in [..], condition ? a : b. A missing number counts as 0 in arithmetic; + joins text.</item>
    /// <item>Functions: min, max, round(x[, places]), ceil, floor, abs, if(c, a, b), sum(list[, 'field']),
    /// count(list), contains(listOrText, value), number(x, default), empty(x), coalesce(a, b, …), len(text).</item>
    /// </list>
    /// </summary>
    public sealed class FeeExpression
    {
        private readonly Node _root;

        private FeeExpression(Node root, string text)
        {
            _root = root;
            Text = text;
        }

        public string Text { get; }

        private static readonly Dictionary<string, FeeExpression> Cache = new();

        /// <summary>Reads a formula; a mistake throws <see cref="FeeExpressionException"/> saying where.</summary>
        public static FeeExpression Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new FeeExpressionException("The formula is empty.");
            lock (Cache)
            {
                if (Cache.TryGetValue(text, out var cached))
                    return cached;
            }

            var parser = new Parser(Tokenize(text));
            var root = parser.ParseTernary();
            parser.ExpectEnd();
            var expression = new FeeExpression(root, text);
            lock (Cache)
            {
                if (Cache.Count > 2000)
                    Cache.Clear();
                Cache[text] = expression;
            }
            return expression;
        }

        /// <summary>Null when the formula reads well, otherwise what is wrong.</summary>
        public static string? Check(string? text)
        {
            try
            {
                Parse(text ?? string.Empty);
                return null;
            }
            catch (FeeExpressionException ex)
            {
                return ex.Message;
            }
        }

        public object? Evaluate(FeeScope scope) => _root.Eval(scope);

        public decimal EvaluateNumber(FeeScope scope)
        {
            var value = Evaluate(scope);
            return value == null ? 0 : FeeValues.Number(value) ?? throw new FeeExpressionException($"The formula gives '{FeeValues.Text(value)}', not a number.");
        }

        public bool EvaluateCondition(FeeScope scope) => FeeValues.Truthy(Evaluate(scope));

        // ------------------------------------------------------------------ tokens

        private enum Kind { Number, Text, Name, Op, End }

        private readonly record struct Token(Kind Kind, string Value, int Position);

        private static List<Token> Tokenize(string text)
        {
            var tokens = new List<Token>();
            var i = 0;
            while (i < text.Length)
            {
                var c = text[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                var start = i;
                if (char.IsDigit(c) || (c == '.' && i + 1 < text.Length && char.IsDigit(text[i + 1])))
                {
                    while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.'))
                        i++;
                    tokens.Add(new Token(Kind.Number, text[start..i], start));
                }
                else if (c is '\'' or '"')
                {
                    var builder = new StringBuilder();
                    i++;
                    while (i < text.Length && text[i] != c)
                    {
                        if (text[i] == '\\' && i + 1 < text.Length)
                            i++;
                        builder.Append(text[i]);
                        i++;
                    }
                    if (i >= text.Length)
                        throw new FeeExpressionException($"The text starting at {start + 1} is not closed with {c}.");
                    i++;
                    tokens.Add(new Token(Kind.Text, builder.ToString(), start));
                }
                else if (char.IsLetter(c) || c == '_')
                {
                    // Names may be dotted paths: data.items.0.qty
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_' || (text[i] == '.' && i + 1 < text.Length && (char.IsLetterOrDigit(text[i + 1]) || text[i + 1] == '_'))))
                        i++;
                    tokens.Add(new Token(Kind.Name, text[start..i], start));
                }
                else
                {
                    var two = i + 1 < text.Length ? text.Substring(i, 2) : null;
                    if (two is "==" or "!=" or "<>" or "<=" or ">=" or "&&" or "||")
                    {
                        tokens.Add(new Token(Kind.Op, two, start));
                        i += 2;
                    }
                    else if ("+-*/%()<>=!?:,[]".IndexOf(c) >= 0)
                    {
                        tokens.Add(new Token(Kind.Op, c.ToString(), start));
                        i++;
                    }
                    else
                    {
                        throw new FeeExpressionException($"'{c}' at {start + 1} is not allowed in a formula.");
                    }
                }
            }
            tokens.Add(new Token(Kind.End, string.Empty, text.Length));
            return tokens;
        }

        // ------------------------------------------------------------------ parser (precedence climbing)

        private sealed class Parser
        {
            private readonly List<Token> _tokens;
            private int _at;

            public Parser(List<Token> tokens) => _tokens = tokens;

            private Token Peek => _tokens[_at];

            private bool IsOp(string op) => Peek.Kind == Kind.Op && Peek.Value == op;

            private bool IsWord(string word) => Peek.Kind == Kind.Name && Peek.Value.Equals(word, StringComparison.OrdinalIgnoreCase);

            private Token Next() => _tokens[_at++];

            private void Expect(string op)
            {
                if (!IsOp(op))
                    throw Error($"'{op}' expected");
                _at++;
            }

            public void ExpectEnd()
            {
                if (Peek.Kind != Kind.End)
                    throw Error("Unexpected");
            }

            private FeeExpressionException Error(string what) =>
                new(Peek.Kind == Kind.End ? $"{what} at the end of the formula." : $"{what} at {Peek.Position + 1} ('{Peek.Value}').");

            public Node ParseTernary()
            {
                var condition = ParseOr();
                if (!IsOp("?"))
                    return condition;
                _at++;
                var then = ParseTernary();
                Expect(":");
                var otherwise = ParseTernary();
                return new Call("if", new[] { condition, then, otherwise });
            }

            private Node ParseOr()
            {
                var left = ParseAnd();
                while (IsOp("||") || IsWord("or"))
                {
                    _at++;
                    left = new Binary("or", left, ParseAnd());
                }
                return left;
            }

            private Node ParseAnd()
            {
                var left = ParseNot();
                while (IsOp("&&") || IsWord("and"))
                {
                    _at++;
                    left = new Binary("and", left, ParseNot());
                }
                return left;
            }

            private Node ParseNot()
            {
                if (IsOp("!") || IsWord("not"))
                {
                    _at++;
                    return new Unary("not", ParseNot());
                }
                return ParseComparison();
            }

            private Node ParseComparison()
            {
                var left = ParseAdditive();
                while (true)
                {
                    if (Peek.Kind == Kind.Op && Peek.Value is "=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">=")
                    {
                        var op = Next().Value;
                        left = new Binary(op switch { "=" => "==", "<>" => "!=", _ => op }, left, ParseAdditive());
                    }
                    else if (IsWord("in"))
                    {
                        _at++;
                        left = new Call("contains", new[] { ParseAdditive(), left });
                    }
                    else
                    {
                        return left;
                    }
                }
            }

            private Node ParseAdditive()
            {
                var left = ParseMultiplicative();
                while (IsOp("+") || IsOp("-"))
                    left = new Binary(Next().Value, left, ParseMultiplicative());
                return left;
            }

            private Node ParseMultiplicative()
            {
                var left = ParseUnary();
                while (IsOp("*") || IsOp("/") || IsOp("%"))
                    left = new Binary(Next().Value, left, ParseUnary());
                return left;
            }

            private Node ParseUnary()
            {
                if (IsOp("-"))
                {
                    _at++;
                    return new Unary("-", ParseUnary());
                }
                if (IsOp("+"))
                {
                    _at++;
                    return ParseUnary();
                }
                return ParsePrimary();
            }

            private Node ParsePrimary()
            {
                var token = Peek;
                switch (token.Kind)
                {
                    case Kind.Number:
                        _at++;
                        if (!decimal.TryParse(token.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
                            throw new FeeExpressionException($"'{token.Value}' at {token.Position + 1} is not a number.");
                        return new Literal(number);

                    case Kind.Text:
                        _at++;
                        return new Literal(token.Value);

                    case Kind.Name:
                        _at++;
                        var lower = token.Value.ToLowerInvariant();
                        if (lower == "true") return new Literal(true);
                        if (lower == "false") return new Literal(false);
                        if (lower == "null") return new Literal(null);
                        if (IsOp("("))
                        {
                            if (!Call.Known.Contains(lower))
                                throw new FeeExpressionException($"'{token.Value}' at {token.Position + 1} is not a known function ({string.Join(", ", Call.Known)}).");
                            _at++;
                            var args = new List<Node>();
                            if (!IsOp(")"))
                            {
                                do
                                {
                                    args.Add(ParseTernary());
                                } while (IsOp(",") && Next().Kind == Kind.Op);
                            }
                            Expect(")");
                            return new Call(lower, args.ToArray());
                        }
                        return new Name(token.Value.Split('.'));

                    case Kind.Op when token.Value == "(":
                        _at++;
                        var inner = ParseTernary();
                        Expect(")");
                        return inner;

                    case Kind.Op when token.Value == "[":
                        _at++;
                        var items = new List<Node>();
                        if (!IsOp("]"))
                        {
                            do
                            {
                                items.Add(ParseTernary());
                            } while (IsOp(",") && Next().Kind == Kind.Op);
                        }
                        Expect("]");
                        return new ListNode(items.ToArray());

                    default:
                        throw Error("A value expected");
                }
            }
        }

        // ------------------------------------------------------------------ nodes

        private abstract class Node
        {
            public abstract object? Eval(FeeScope scope);
        }

        private sealed class Literal : Node
        {
            private readonly object? _value;
            public Literal(object? value) => _value = value;
            public override object? Eval(FeeScope scope) => _value;
        }

        private sealed class Name : Node
        {
            private readonly string[] _path;
            public Name(string[] path) => _path = path;
            public override object? Eval(FeeScope scope) => scope.Resolve(_path);
        }

        private sealed class ListNode : Node
        {
            private readonly Node[] _items;
            public ListNode(Node[] items) => _items = items;
            public override object? Eval(FeeScope scope) => _items.Select(i => i.Eval(scope)).ToList();
        }

        private sealed class Unary : Node
        {
            private readonly string _op;
            private readonly Node _operand;
            public Unary(string op, Node operand) { _op = op; _operand = operand; }

            public override object? Eval(FeeScope scope)
            {
                var value = _operand.Eval(scope);
                return _op == "not" ? !FeeValues.Truthy(value) : -Num(value);
            }
        }

        private static decimal Num(object? value) =>
            value == null || value is string { Length: 0 } ? 0
            : FeeValues.Number(value) ?? throw new FeeExpressionException($"'{FeeValues.Text(value)}' is not a number.");

        private sealed class Binary : Node
        {
            private readonly string _op;
            private readonly Node _left;
            private readonly Node _right;
            public Binary(string op, Node left, Node right) { _op = op; _left = left; _right = right; }

            public override object? Eval(FeeScope scope)
            {
                if (_op == "and")
                    return FeeValues.Truthy(_left.Eval(scope)) && FeeValues.Truthy(_right.Eval(scope));
                if (_op == "or")
                    return FeeValues.Truthy(_left.Eval(scope)) || FeeValues.Truthy(_right.Eval(scope));

                var a = _left.Eval(scope);
                var b = _right.Eval(scope);
                switch (_op)
                {
                    case "==": return FeeValues.Same(a, b);
                    case "!=": return !FeeValues.Same(a, b);
                    case "<": case "<=": case ">": case ">=":
                        var x = FeeValues.Number(a);
                        var y = FeeValues.Number(b);
                        // Numbers compare as numbers; otherwise as text (e.g. dates 2026-03-31)
                        var order = x != null && y != null
                            ? x.Value.CompareTo(y.Value)
                            : a == null || b == null ? (int?)null : string.Compare(FeeValues.Text(a), FeeValues.Text(b), StringComparison.OrdinalIgnoreCase);
                        if (order == null)
                            return false;
                        return _op switch { "<" => order < 0, "<=" => order <= 0, ">" => order > 0, _ => order >= 0 };
                    case "+":
                        if ((a is string && FeeValues.Number(a) == null) || (b is string && FeeValues.Number(b) == null))
                            return FeeValues.Text(a) + FeeValues.Text(b);
                        return Num(a) + Num(b);
                    case "-": return Num(a) - Num(b);
                    case "*": return Num(a) * Num(b);
                    case "/":
                        var divisor = Num(b);
                        return divisor == 0 ? throw new FeeExpressionException("Division by zero.") : Num(a) / divisor;
                    case "%":
                        var modulus = Num(b);
                        return modulus == 0 ? throw new FeeExpressionException("Division by zero.") : Num(a) % modulus;
                    default:
                        throw new FeeExpressionException($"Unknown operator {_op}.");
                }
            }
        }

        private sealed class Call : Node
        {
            public static readonly SortedSet<string> Known = new()
            {
                "min", "max", "round", "ceil", "floor", "abs", "if", "sum", "count", "contains", "number", "empty", "coalesce", "len"
            };

            private readonly string _name;
            private readonly Node[] _args;

            public Call(string name, Node[] args)
            {
                _name = name;
                _args = args;
                var (least, most) = name switch
                {
                    "min" or "max" or "coalesce" => (1, 50),
                    "round" or "sum" or "number" => (1, 2),
                    "if" => (3, 3),
                    "contains" => (2, 2),
                    _ => (1, 1)
                };
                if (args.Length < least || args.Length > most)
                    throw new FeeExpressionException(least == most
                        ? $"{name}() takes {least} value(s)."
                        : $"{name}() takes {least} to {most} values.");
            }

            public override object? Eval(FeeScope scope)
            {
                switch (_name)
                {
                    case "if":
                        return FeeValues.Truthy(_args[0].Eval(scope)) ? _args[1].Eval(scope) : _args[2].Eval(scope);
                    case "coalesce":
                        foreach (var arg in _args)
                        {
                            var value = arg.Eval(scope);
                            if (value != null && value is not string { Length: 0 })
                                return value;
                        }
                        return null;
                }

                var values = _args.Select(a => a.Eval(scope)).ToArray();
                switch (_name)
                {
                    case "min": return Flatten(values).Select(Num).DefaultIfEmpty(0).Min();
                    case "max": return Flatten(values).Select(Num).DefaultIfEmpty(0).Max();
                    case "round":
                        var places = values.Length > 1 ? (int)Math.Clamp(Num(values[1]), 0, 10) : 0;
                        return Math.Round(Num(values[0]), places, MidpointRounding.AwayFromZero);
                    case "ceil": return Math.Ceiling(Num(values[0]));
                    case "floor": return Math.Floor(Num(values[0]));
                    case "abs": return Math.Abs(Num(values[0]));
                    case "number": return FeeValues.Number(values[0]) ?? (values.Length > 1 ? Num(values[1]) : 0);
                    case "empty": return values[0] == null || values[0] is string { Length: 0 } || FeeValues.Items(values[0]).Count == 0;
                    case "len": return (decimal)FeeValues.Text(values[0]).Length;
                    case "count": return (decimal)FeeValues.Items(values[0]).Count(v => v != null && v is not string { Length: 0 });
                    case "sum":
                        var items = FeeValues.Items(values[0]);
                        if (values.Length > 1)
                        {
                            var field = FeeValues.Text(values[1]).Split('.');
                            return items.Sum(i => Num(FeeValues.Walk(i, field, 0)));
                        }
                        return items.Sum(Num);
                    case "contains":
                        if (values[0] is string text && values[1] is not List<object?>)
                            return text.Contains(FeeValues.Text(values[1]), StringComparison.OrdinalIgnoreCase);
                        return FeeValues.Items(values[0]).Any(v => FeeValues.Same(v, values[1]));
                    default:
                        throw new FeeExpressionException($"Unknown function {_name}.");
                }
            }

            private static IEnumerable<object?> Flatten(IEnumerable<object?> values) =>
                values.SelectMany(v => v is List<object?> list ? list : new List<object?> { v });
        }
    }
}
