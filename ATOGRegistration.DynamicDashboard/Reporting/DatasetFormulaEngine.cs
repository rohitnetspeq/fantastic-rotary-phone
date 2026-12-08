using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace ATOGRegistration.DynamicDashboard.Reporting
{
	internal static class DatasetFormulaEngine
	{
		private static readonly MethodInfo DateDiffDayMethod = typeof(SqlServerDbFunctionsExtensions).GetMethod(
			nameof(SqlServerDbFunctionsExtensions.DateDiffDay),
			new[] { typeof(DbFunctions), typeof(DateTime?), typeof(DateTime?) }
		)!;

		private static readonly MethodInfo DateDiffHourMethod = typeof(SqlServerDbFunctionsExtensions).GetMethod(
			nameof(SqlServerDbFunctionsExtensions.DateDiffHour),
			new[] { typeof(DbFunctions), typeof(DateTime?), typeof(DateTime?) }
		)!;

		private static readonly MethodInfo MathAbsDecimalMethod = typeof(Math).GetMethod(nameof(Math.Abs), new[] { typeof(decimal) })!;

		private static readonly MethodInfo MathRoundDecimalMethod = typeof(Math).GetMethod(
			nameof(Math.Round),
			new[] { typeof(decimal), typeof(int) }
		)!;

		private static readonly MethodInfo StringConcatMethod = typeof(string).GetMethod(
			nameof(string.Concat),
			new[] { typeof(string), typeof(string) }
		)!;

		/// <summary>
		/// Extracts all [FieldKey] references from a formula string.
		/// </summary>
		public static List<string> ExtractReferencedKeys(string? formula)
		{
			var keys = new List<string>();
			if (string.IsNullOrWhiteSpace(formula))
				return keys;

			int i = 0;
			while (i < formula.Length)
			{
				if (formula[i] == '[')
				{
					int end = formula.IndexOf(']', i + 1);
					if (end < 0)
						throw new InvalidOperationException("Unclosed '[' in formula.");

					string token = formula[(i + 1)..end].Trim();
					if (string.IsNullOrWhiteSpace(token))
						throw new InvalidOperationException("Empty '[]' field reference in formula.");

					if (!keys.Contains(token, StringComparer.OrdinalIgnoreCase))
						keys.Add(token);

					i = end + 1;
				}
				else
				{
					i++;
				}
			}
			return keys;
		}

		/// <summary>
		/// Compiles a row-level formula into a LINQ Expression tree for EF Core SQL translation.
		/// </summary>
		public static Expression CompileSqlExpression(
			string formula,
			Func<string, Expression> fieldResolver,
			Func<Expression, Type, Expression> coercer
		)
		{
			var tokens = Tokenize(formula);
			var parser = new SqlAstParser(tokens, fieldResolver, coercer);
			Expression result = parser.ParseExpression();
			parser.Expect(TokenKind.End);
			return result;
		}

		/// <summary>
		/// Compiles a post-aggregation measure into a fast in-memory delegate over aggregated metric values.
		/// </summary>
		public static Func<IReadOnlyDictionary<string, decimal>, decimal> CompileMeasureEvaluator(string formula)
		{
			var tokens = Tokenize(formula);
			var parser = new MeasureAstParser(tokens);
			var evaluator = parser.ParseExpression();
			parser.Expect(TokenKind.End);
			return values => evaluator(values) ?? 0m;
		}

		/// <summary>
		/// Compiles a post-aggregation string/CONCAT formula over row dimensions and aggregated metric values.
		/// </summary>
		public static Func<IReadOnlyDictionary<string, object?>, string> CompileStringMeasureEvaluator(string formula)
		{
			var tokens = Tokenize(formula);
			var parser = new StringMeasureAstParser(tokens);
			var evaluator = parser.ParseStringExpression();
			parser.Expect(TokenKind.End);
			return values => evaluator(values);
		}

		// =========================================================================
		// Tokenizer
		// =========================================================================
		private enum TokenKind
		{
			Number,
			StringLiteral,
			FieldRef,
			Identifier,
			Plus,
			Minus,
			Star,
			Slash,
			Eq,
			Neq,
			Gt,
			Gte,
			Lt,
			Lte,
			LParen,
			RParen,
			Comma,
			End,
		}

		private readonly record struct Token(TokenKind Kind, string Text, decimal NumericValue = 0m);

		private static List<Token> Tokenize(string input)
		{
			if (string.IsNullOrWhiteSpace(input))
				throw new InvalidOperationException("Formula cannot be empty.");

			var tokens = new List<Token>();
			int i = 0;

			while (i < input.Length)
			{
				char c = input[i];
				if (char.IsWhiteSpace(c))
				{
					i++;
					continue;
				}

				if (c == '[')
				{
					int end = input.IndexOf(']', i + 1);
					if (end < 0)
						throw new InvalidOperationException("Unclosed '[' in formula.");
					string refName = input[(i + 1)..end].Trim();
					if (string.IsNullOrEmpty(refName))
						throw new InvalidOperationException("Empty '[]' field reference.");
					tokens.Add(new Token(TokenKind.FieldRef, refName));
					i = end + 1;
					continue;
				}

				if (c == '\'' || c == '"')
				{
					char quote = c;
					int start = ++i;
					while (i < input.Length && input[i] != quote)
						i++;
					if (i >= input.Length)
						throw new InvalidOperationException("Unterminated string literal in formula.");
					tokens.Add(new Token(TokenKind.StringLiteral, input[start..i]));
					i++;
					continue;
				}

				if (char.IsDigit(c) || (c == '.' && i + 1 < input.Length && char.IsDigit(input[i + 1])))
				{
					int start = i;
					while (i < input.Length && (char.IsDigit(input[i]) || input[i] == '.'))
						i++;
					string numText = input[start..i];
					if (!decimal.TryParse(numText, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal numVal))
						throw new InvalidOperationException($"Invalid number '{numText}' in formula.");
					tokens.Add(new Token(TokenKind.Number, numText, numVal));
					continue;
				}

				if (char.IsLetter(c) || c == '_')
				{
					int start = i;
					while (i < input.Length && (char.IsLetterOrDigit(input[i]) || input[i] == '_'))
						i++;
					tokens.Add(new Token(TokenKind.Identifier, input[start..i]));
					continue;
				}

				switch (c)
				{
					case '+':
						tokens.Add(new Token(TokenKind.Plus, "+"));
						i++;
						break;
					case '-':
						tokens.Add(new Token(TokenKind.Minus, "-"));
						i++;
						break;
					case '*':
						tokens.Add(new Token(TokenKind.Star, "*"));
						i++;
						break;
					case '/':
						tokens.Add(new Token(TokenKind.Slash, "/"));
						i++;
						break;
					case '(':
						tokens.Add(new Token(TokenKind.LParen, "("));
						i++;
						break;
					case ')':
						tokens.Add(new Token(TokenKind.RParen, ")"));
						i++;
						break;
					case ',':
						tokens.Add(new Token(TokenKind.Comma, ","));
						i++;
						break;
					case '=':
						tokens.Add(new Token(TokenKind.Eq, "="));
						i += (i + 1 < input.Length && input[i + 1] == '=') ? 2 : 1;
						break;
					case '!':
						if (i + 1 < input.Length && input[i + 1] == '=')
						{
							tokens.Add(new Token(TokenKind.Neq, "!="));
							i += 2;
						}
						else
							throw new InvalidOperationException($"Unexpected character '!' at position {i}.");
						break;
					case '<':
						if (i + 1 < input.Length && input[i + 1] == '=')
						{
							tokens.Add(new Token(TokenKind.Lte, "<="));
							i += 2;
						}
						else if (i + 1 < input.Length && input[i + 1] == '>')
						{
							tokens.Add(new Token(TokenKind.Neq, "<>"));
							i += 2;
						}
						else
						{
							tokens.Add(new Token(TokenKind.Lt, "<"));
							i++;
						}
						break;
					case '>':
						if (i + 1 < input.Length && input[i + 1] == '=')
						{
							tokens.Add(new Token(TokenKind.Gte, ">="));
							i += 2;
						}
						else
						{
							tokens.Add(new Token(TokenKind.Gt, ">"));
							i++;
						}
						break;
					default:
						throw new InvalidOperationException($"Unexpected character '{c}' in formula.");
				}
			}

			tokens.Add(new Token(TokenKind.End, ""));
			return tokens;
		}

		// =========================================================================
		// 1. SQL Expression Tree Parser (Row-Level Calculated Columns)
		// =========================================================================
		private sealed class SqlAstParser
		{
			private readonly List<Token> _tokens;
			private readonly Func<string, Expression> _resolveField;
			private readonly Func<Expression, Type, Expression> _coerce;
			private int _pos;

			public SqlAstParser(List<Token> tokens, Func<string, Expression> resolveField, Func<Expression, Type, Expression> coerce)
			{
				_tokens = tokens;
				_resolveField = resolveField;
				_coerce = coerce;
			}

			private Token Current => _tokens[_pos];

			private Token Consume() => _tokens[_pos++];

			public void Expect(TokenKind kind)
			{
				if (Current.Kind != kind)
					throw new InvalidOperationException($"Expected {kind} but found '{Current.Text}' in formula.");
				_pos++;
			}

			public Expression ParseExpression() => ParseComparison();

			private Expression ParseComparison()
			{
				Expression left = ParseAdditive();
				if (Current.Kind is TokenKind.Eq or TokenKind.Neq or TokenKind.Gt or TokenKind.Gte or TokenKind.Lt or TokenKind.Lte)
				{
					var op = Consume().Kind;
					Expression right = ParseAdditive();
					return BuildSqlComparison(left, right, op);
				}
				return left;
			}

			private Expression ParseAdditive()
			{
				Expression left = ParseMultiplicative();
				while (Current.Kind is TokenKind.Plus or TokenKind.Minus)
				{
					var op = Consume().Kind;
					Expression right = ParseMultiplicative();
					Expression lNum = _coerce(left, typeof(decimal));
					Expression rNum = _coerce(right, typeof(decimal));
					left = op == TokenKind.Plus ? Expression.Add(lNum, rNum) : Expression.Subtract(lNum, rNum);
				}
				return left;
			}

			private Expression ParseMultiplicative()
			{
				Expression left = ParseUnary();
				while (Current.Kind is TokenKind.Star or TokenKind.Slash)
				{
					var op = Consume().Kind;
					Expression right = ParseUnary();
					Expression lNum = _coerce(left, typeof(decimal));
					Expression rNum = _coerce(right, typeof(decimal));

					if (op == TokenKind.Star)
					{
						left = Expression.Multiply(lNum, rNum);
					}
					else
					{
						// Safe SQL division: CASE WHEN divisor = 0 THEN 0 ELSE numerator / divisor END
						var isZero = Expression.Equal(rNum, Expression.Constant(0m));
						left = Expression.Condition(isZero, Expression.Constant(0m), Expression.Divide(lNum, rNum));
					}
				}
				return left;
			}

			private Expression ParseUnary()
			{
				if (Current.Kind == TokenKind.Minus)
				{
					Consume();
					return Expression.Negate(_coerce(ParseUnary(), typeof(decimal)));
				}
				if (Current.Kind == TokenKind.Plus)
				{
					Consume();
					return ParseUnary();
				}
				return ParsePrimary();
			}

			private Expression ParsePrimary()
			{
				var tok = Current;
				switch (tok.Kind)
				{
					case TokenKind.Number:
						Consume();
						return Expression.Constant(tok.NumericValue, typeof(decimal));

					case TokenKind.StringLiteral:
						Consume();
						return Expression.Constant(tok.Text, typeof(string));

					case TokenKind.FieldRef:
						Consume();
						return _resolveField(tok.Text);

					case TokenKind.LParen:
						Consume();
						Expression inner = ParseExpression();
						Expect(TokenKind.RParen);
						return inner;

					case TokenKind.Identifier:
						Consume();
						if (tok.Text.Equals("NULL", StringComparison.OrdinalIgnoreCase))
							return Expression.Constant(null, typeof(string));
						if (tok.Text.Equals("TRUE", StringComparison.OrdinalIgnoreCase))
							return Expression.Constant(true, typeof(bool));
						if (tok.Text.Equals("FALSE", StringComparison.OrdinalIgnoreCase))
							return Expression.Constant(false, typeof(bool));

						Expect(TokenKind.LParen);
						var args = new List<Expression>();
						if (Current.Kind != TokenKind.RParen)
						{
							args.Add(ParseExpression());
							while (Current.Kind == TokenKind.Comma)
							{
								Consume();
								args.Add(ParseExpression());
							}
						}
						Expect(TokenKind.RParen);
						return BuildSqlFunction(tok.Text.ToUpperInvariant(), args);

					default:
						throw new InvalidOperationException($"Unexpected token '{tok.Text}' in formula.");
				}
			}

			private Expression BuildSqlFunction(string fnName, List<Expression> args)
			{
				switch (fnName)
				{
					case "IF":
						if (args.Count != 3)
							throw new InvalidOperationException("IF(condition, trueValue, falseValue) requires 3 arguments.");
						Expression cond =
							args[0].Type == typeof(bool)
								? args[0]
								: Expression.NotEqual(_coerce(args[0], typeof(decimal)), Expression.Constant(0m));
						if (args[1].Type == args[2].Type)
							return Expression.Condition(cond, args[1], args[2]);
						if (args[1].Type == typeof(string) || args[2].Type == typeof(string))
							return Expression.Condition(cond, _coerce(args[1], typeof(string)), _coerce(args[2], typeof(string)));
						return Expression.Condition(cond, _coerce(args[1], typeof(decimal)), _coerce(args[2], typeof(decimal)));

					case "COALESCE":
						if (args.Count < 2)
							throw new InvalidOperationException("COALESCE requires at least 2 arguments.");
						if (args.Any(a => a.Type == typeof(string)))
						{
							Expression acc = _coerce(args[^1], typeof(string));
							for (int i = args.Count - 2; i >= 0; i--)
							{
								Expression candidate = _coerce(args[i], typeof(string));
								var isEmpty = Expression.OrElse(
									Expression.Equal(candidate, Expression.Constant(null, typeof(string))),
									Expression.Equal(candidate, Expression.Constant(string.Empty, typeof(string)))
								);
								acc = Expression.Condition(isEmpty, acc, candidate);
							}
							return acc;
						}
						return _coerce(args[0], typeof(decimal));

					case "NULLIF":
						if (args.Count != 2)
							throw new InvalidOperationException("NULLIF(a, b) requires 2 arguments.");
						Expression aNum = _coerce(args[0], typeof(decimal));
						Expression bNum = _coerce(args[1], typeof(decimal));
						return Expression.Condition(
							Expression.Equal(aNum, bNum),
							Expression.Constant(null, typeof(decimal?)),
							Expression.Convert(aNum, typeof(decimal?))
						);

					case "ABS":
						if (args.Count != 1)
							throw new InvalidOperationException("ABS(x) requires 1 argument.");
						return Expression.Call(MathAbsDecimalMethod, _coerce(args[0], typeof(decimal)));

					case "ROUND":
						if (args.Count is < 1 or > 2)
							throw new InvalidOperationException("ROUND(x, [digits]) requires 1 or 2 arguments.");
						int digits = args.Count == 2 && args[1] is ConstantExpression c ? Convert.ToInt32(c.Value) : 2;
						return Expression.Call(MathRoundDecimalMethod, _coerce(args[0], typeof(decimal)), Expression.Constant(digits));

					case "DATEDIFF_DAY":
					case "DATEDIFF_HOUR":
						if (args.Count != 2)
							throw new InvalidOperationException($"{fnName}(startDate, endDate) requires 2 arguments.");
						var efFuncs = Expression.Property(null, typeof(EF), nameof(EF.Functions));
						Expression startDt = _coerce(args[0], typeof(DateTime?));
						Expression endDt = _coerce(args[1], typeof(DateTime?));
						var method = fnName == "DATEDIFF_HOUR" ? DateDiffHourMethod : DateDiffDayMethod;
						var diffCall = Expression.Call(null, method, efFuncs, startDt, endDt);
						return Expression.Coalesce(diffCall, Expression.Constant(0));

					case "CONCAT":
						if (args.Count < 2)
							throw new InvalidOperationException("CONCAT requires at least 2 arguments.");
						Expression strAcc = Expression.Coalesce(_coerce(args[0], typeof(string)), Expression.Constant(string.Empty));
						for (int i = 1; i < args.Count; i++)
						{
							Expression nextStr = Expression.Coalesce(_coerce(args[i], typeof(string)), Expression.Constant(string.Empty));
							strAcc = Expression.Call(StringConcatMethod, strAcc, nextStr);
						}
						return strAcc;

					default:
						throw new InvalidOperationException($"Unsupported formula function '{fnName}'.");
				}
			}

			private Expression BuildSqlComparison(Expression left, Expression right, TokenKind op)
			{
				if (left.Type == typeof(string) || right.Type == typeof(string))
				{
					Expression lStr = _coerce(left, typeof(string));
					Expression rStr = _coerce(right, typeof(string));
					return op switch
					{
						TokenKind.Neq => Expression.NotEqual(lStr, rStr),
						_ => Expression.Equal(lStr, rStr),
					};
				}

				Expression lNum = _coerce(left, typeof(decimal));
				Expression rNum = _coerce(right, typeof(decimal));
				return op switch
				{
					TokenKind.Neq => Expression.NotEqual(lNum, rNum),
					TokenKind.Gt => Expression.GreaterThan(lNum, rNum),
					TokenKind.Gte => Expression.GreaterThanOrEqual(lNum, rNum),
					TokenKind.Lt => Expression.LessThan(lNum, rNum),
					TokenKind.Lte => Expression.LessThanOrEqual(lNum, rNum),
					_ => Expression.Equal(lNum, rNum),
				};
			}
		}

		// =========================================================================
		// 2. Post-Aggregation Measure Evaluator (In-Memory Over Grouped Buckets)
		// =========================================================================
		private sealed class MeasureAstParser
		{
			private readonly List<Token> _tokens;
			private int _pos;

			public MeasureAstParser(List<Token> tokens) => _tokens = tokens;

			private Token Current => _tokens[_pos];

			private Token Consume() => _tokens[_pos++];

			public void Expect(TokenKind kind)
			{
				if (Current.Kind != kind)
					throw new InvalidOperationException($"Expected {kind} but found '{Current.Text}' in measure formula.");
				_pos++;
			}

			public Func<IReadOnlyDictionary<string, decimal>, decimal?> ParseExpression() => ParseComparison();

			private Func<IReadOnlyDictionary<string, decimal>, decimal?> ParseComparison()
			{
				var left = ParseAdditive();
				if (Current.Kind is TokenKind.Eq or TokenKind.Neq or TokenKind.Gt or TokenKind.Gte or TokenKind.Lt or TokenKind.Lte)
				{
					var op = Consume().Kind;
					var right = ParseAdditive();
					return dict =>
					{
						decimal l = left(dict) ?? 0m;
						decimal r = right(dict) ?? 0m;
						bool res = op switch
						{
							TokenKind.Neq => l != r,
							TokenKind.Gt => l > r,
							TokenKind.Gte => l >= r,
							TokenKind.Lt => l < r,
							TokenKind.Lte => l <= r,
							_ => l == r,
						};
						return res ? 1m : 0m;
					};
				}
				return left;
			}

			private Func<IReadOnlyDictionary<string, decimal>, decimal?> ParseAdditive()
			{
				var left = ParseMultiplicative();
				while (Current.Kind is TokenKind.Plus or TokenKind.Minus)
				{
					var op = Consume().Kind;
					var right = ParseMultiplicative();
					var prev = left;
					left = dict =>
					{
						decimal l = prev(dict) ?? 0m;
						decimal r = right(dict) ?? 0m;
						return op == TokenKind.Plus ? l + r : l - r;
					};
				}
				return left;
			}

			private Func<IReadOnlyDictionary<string, decimal>, decimal?> ParseMultiplicative()
			{
				var left = ParseUnary();
				while (Current.Kind is TokenKind.Star or TokenKind.Slash)
				{
					var op = Consume().Kind;
					var right = ParseUnary();
					var prev = left;
					left = dict =>
					{
						decimal l = prev(dict) ?? 0m;
						decimal? r = right(dict);
						if (op == TokenKind.Star)
							return l * (r ?? 0m);
						if (r == null || r.Value == 0m)
							return null;
						return l / r.Value;
					};
				}
				return left;
			}

			private Func<IReadOnlyDictionary<string, decimal>, decimal?> ParseUnary()
			{
				if (Current.Kind == TokenKind.Minus)
				{
					Consume();
					var inner = ParseUnary();
					return dict => -(inner(dict) ?? 0m);
				}
				if (Current.Kind == TokenKind.Plus)
				{
					Consume();
					return ParseUnary();
				}
				return ParsePrimary();
			}

			private Func<IReadOnlyDictionary<string, decimal>, decimal?> ParsePrimary()
			{
				var tok = Current;
				switch (tok.Kind)
				{
					case TokenKind.Number:
						Consume();
						decimal val = tok.NumericValue;
						return _ => val;

					case TokenKind.FieldRef:
						Consume();
						string key = tok.Text;
						return dict => dict.TryGetValue(key, out decimal v) ? v : 0m;

					case TokenKind.LParen:
						Consume();
						var inner = ParseExpression();
						Expect(TokenKind.RParen);
						return inner;

					case TokenKind.Identifier:
						Consume();
						string fn = tok.Text.ToUpperInvariant();
						Expect(TokenKind.LParen);
						var args = new List<Func<IReadOnlyDictionary<string, decimal>, decimal?>>();
						if (Current.Kind != TokenKind.RParen)
						{
							args.Add(ParseExpression());
							while (Current.Kind == TokenKind.Comma)
							{
								Consume();
								args.Add(ParseExpression());
							}
						}
						Expect(TokenKind.RParen);

						return fn switch
						{
							"NULLIF" when args.Count == 2 => dict =>
							{
								decimal? a = args[0](dict);
								decimal? b = args[1](dict);
								return a == b ? null : a;
							},
							"COALESCE" when args.Count >= 2 => dict =>
							{
								foreach (var a in args)
								{
									var res = a(dict);
									if (res.HasValue)
										return res.Value;
								}
								return 0m;
							},
							"IF" when args.Count == 3 => dict => (args[0](dict) ?? 0m) != 0m ? args[1](dict) : args[2](dict),
							"ABS" when args.Count == 1 => dict => Math.Abs(args[0](dict) ?? 0m),
							"ROUND" when args.Count is 1 or 2 => dict =>
							{
								int d = args.Count == 2 ? (int)(args[1](dict) ?? 2m) : 2;
								return Math.Round(args[0](dict) ?? 0m, Math.Clamp(d, 0, 6));
							},
							_ => throw new InvalidOperationException($"Unsupported measure function '{fn}'."),
						};

					default:
						throw new InvalidOperationException($"Unexpected token '{tok.Text}' in measure formula.");
				}
			}
		}

		// =========================================================================
		// 3. Post-Aggregation String / CONCAT Measure Evaluator
		// =========================================================================
		private sealed class StringMeasureAstParser
		{
			private readonly List<Token> _tokens;
			private int _pos;

			public StringMeasureAstParser(List<Token> tokens) => _tokens = tokens;

			private Token Current => _tokens[_pos];

			private Token Consume() => _tokens[_pos++];

			public void Expect(TokenKind kind)
			{
				if (Current.Kind != kind)
					throw new InvalidOperationException($"Expected {kind} but found '{Current.Text}' in string formula.");
				_pos++;
			}

			public Func<IReadOnlyDictionary<string, object?>, string> ParseStringExpression()
			{
				var left = ParseStringAtom();
				while (Current.Kind == TokenKind.Plus)
				{
					Consume();
					var right = ParseStringAtom();
					var prev = left;
					left = dict => (prev(dict) ?? string.Empty) + (right(dict) ?? string.Empty);
				}
				return left;
			}

			private Func<IReadOnlyDictionary<string, object?>, string> ParseStringAtom()
			{
				var tok = Current;
				if (tok.Kind == TokenKind.StringLiteral)
				{
					Consume();
					string lit = tok.Text;
					return _ => lit;
				}

				if (tok.Kind == TokenKind.FieldRef)
				{
					Consume();
					string key = tok.Text;
					return dict =>
					{
						if (!dict.TryGetValue(key, out var raw) || raw == null)
							return string.Empty;
						if (raw is decimal dec)
							return dec % 1 == 0
								? dec.ToString("0", CultureInfo.InvariantCulture)
								: dec.ToString("0.##", CultureInfo.InvariantCulture);
						return raw.ToString() ?? string.Empty;
					};
				}

				if (tok.Kind == TokenKind.Identifier && tok.Text.Equals("CONCAT", StringComparison.OrdinalIgnoreCase))
				{
					Consume();
					Expect(TokenKind.LParen);
					var parts = new List<Func<IReadOnlyDictionary<string, object?>, string>>();
					if (Current.Kind != TokenKind.RParen)
					{
						parts.Add(ParseStringExpression());
						while (Current.Kind == TokenKind.Comma)
						{
							Consume();
							parts.Add(ParseStringExpression());
						}
					}
					Expect(TokenKind.RParen);
					return dict => string.Concat(parts.Select(p => p(dict)));
				}

				// Fallback: evaluate nested numeric sub-expression (e.g. ROUND([Rate], 2)) and format as string
				var numTokens = new List<Token>();
				int depth = 0;
				while (Current.Kind != TokenKind.End)
				{
					if (
						depth == 0
						&& (Current.Kind == TokenKind.Comma || Current.Kind == TokenKind.RParen || Current.Kind == TokenKind.Plus)
					)
						break;
					if (Current.Kind == TokenKind.LParen)
						depth++;
					else if (Current.Kind == TokenKind.RParen)
						depth--;
					numTokens.Add(Consume());
				}
				numTokens.Add(new Token(TokenKind.End, ""));
				var numParser = new MeasureAstParser(numTokens);
				var numEval = numParser.ParseExpression();
				numParser.Expect(TokenKind.End);

				return dict =>
				{
					var decDict = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
					foreach (var kv in dict)
					{
						if (kv.Value is decimal d)
							decDict[kv.Key] = d;
						else if (
							kv.Value != null
							&& decimal.TryParse(kv.Value.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
						)
							decDict[kv.Key] = parsed;
					}
					decimal? res = numEval(decDict);
					if (!res.HasValue)
						return string.Empty;
					return res.Value % 1 == 0
						? res.Value.ToString("0", CultureInfo.InvariantCulture)
						: res.Value.ToString("0.##", CultureInfo.InvariantCulture);
				};
			}
		}
	}
}
