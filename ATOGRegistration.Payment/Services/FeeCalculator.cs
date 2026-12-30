using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ATOGRegistration.Payment.Services
{
    /// <summary>What a fee is worked out from: the form's answers, the host's other values, and whether it is a renewal.</summary>
    public sealed class FeeContext
    {
        public object? Data { get; init; }
        public IReadOnlyDictionary<string, object?> Variables { get; init; } = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        public bool IsRenewal { get; init; }

        /// <summary>Lines waived for this record (fee line id → order / reason): worked out as ₹0, so later lines see that.</summary>
        public IReadOnlyDictionary<int, string> Waived { get; init; } = new Dictionary<int, string>();

        /// <summary>Report forms filled for the record (form id → latest answers), for lines that read one (SourceFormId).</summary>
        public IReadOnlyDictionary<string, object?> Reports { get; init; } = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The application's answers, also readable by this name (for lines that read a report form).</summary>
        public const string ApplicationVariable = "application";

        public static FeeContext From(string? dataJson, IReadOnlyDictionary<string, object?>? variables = null, bool isRenewal = false,
            IReadOnlyDictionary<int, string>? waived = null, IReadOnlyDictionary<string, string>? reports = null)
        {
            var data = FeeValues.FromJson(dataJson);
            var all = new Dictionary<string, object?>(variables ?? new Dictionary<string, object?>(), StringComparer.OrdinalIgnoreCase);
            all.TryAdd(ApplicationVariable, data);
            return new FeeContext
            {
                Data = data,
                Variables = all,
                IsRenewal = isRenewal,
                Waived = waived ?? new Dictionary<int, string>(),
                Reports = (reports ?? new Dictionary<string, string>()).ToDictionary(r => r.Key, r => FeeValues.FromJson(r.Value), StringComparer.OrdinalIgnoreCase)
            };
        }
    }

    /// <summary>A PriceList row: the answer and its price ("*" prices any other answer).</summary>
    public sealed class FeePrice
    {
        [JsonPropertyName("value")] public string Value { get; set; } = string.Empty;
        [JsonPropertyName("amount")] public decimal Amount { get; set; }
    }

    /// <summary>A slab: numbers up to <see cref="UpTo"/> (null: no limit) cost the amount, or the amount per unit.</summary>
    public sealed class FeeSlab
    {
        [JsonPropertyName("upTo")] public decimal? UpTo { get; set; }
        [JsonPropertyName("amount")] public decimal Amount { get; set; }
        [JsonPropertyName("perUnit")] public bool PerUnit { get; set; }
    }

    /// <summary>
    /// Works out a fee from its lines, in order. A line may apply only when its condition holds, may be worked out
    /// for each row of a list in the form, and is one of: a fixed amount, rate × a number in the form, a number in
    /// the form, a price list on an answer, slabs of a number, a percentage of the lines above, or a formula. Later
    /// lines' formulas can read earlier ones (fee.&lt;code&gt;, subtotal). Lines for the application's district replace
    /// the general lines; renewal-only / new-only lines are charged on renewals / new applications. Each line is
    /// bounded by its min/max and rounded to paise; lines that come to ₹0 are left out.
    /// </summary>
    public static class FeeCalculator
    {
        public const string AnyAnswer = "*";

        private static readonly JsonSerializerOptions TableJson = new() { PropertyNameCaseInsensitive = true, NumberHandling = JsonNumberHandling.AllowReadingFromString };

        public static IReadOnlyList<FeeRuleDto> LinesFor(IEnumerable<FeeRuleDto> rules, string purpose, long? districtId, bool isRenewal = false)
        {
            var active = rules
                .Where(r => r.IsActive && string.Equals(r.Purpose, purpose, StringComparison.OrdinalIgnoreCase))
                .Where(r => r.AppliesTo == FeeAppliesTo.All || r.AppliesTo == (isRenewal ? FeeAppliesTo.RenewalOnly : FeeAppliesTo.NewOnly))
                .ToList();
            var district = districtId == null ? new List<FeeRuleDto>() : active.Where(r => r.DistrictID == districtId).ToList();
            return (district.Count > 0 ? district : active.Where(r => r.DistrictID == null))
                .OrderBy(r => r.SortOrder).ThenBy(r => r.Id)
                .ToList();
        }

        /// <summary>The fee lines, or an error message when the form data lacks a value a line needs.</summary>
        public static (List<FeeLineDto> Lines, string? Error) Calculate(IEnumerable<FeeRuleDto> lines, string? dataJson) =>
            Calculate(lines, FeeContext.From(dataJson));

        public static (List<FeeLineDto> Lines, string? Error) Calculate(IEnumerable<FeeRuleDto> lines, FeeContext context)
        {
            var result = new List<FeeLineDto>();
            var fees = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            var subtotal = 0m;

            foreach (var rule in lines)
            {
                // A line on a report form reads its latest save; until it is filled the fee cannot be worked out
                var data = context.Data;
                if (!string.IsNullOrWhiteSpace(rule.SourceFormId) && !context.Reports.TryGetValue(rule.SourceFormId.Trim(), out data))
                    return (result, $"'{rule.Label}' is worked out from a report form that has not been filled in yet.");
                var scope = new FeeScope { Data = data, Variables = context.Variables, Fees = fees, Subtotal = subtotal };
                decimal amount;
                string? detail;
                try
                {
                    if (!string.IsNullOrWhiteSpace(rule.AppliesWhen) && !FeeExpression.Parse(rule.AppliesWhen).EvaluateCondition(scope))
                    {
                        if (!string.IsNullOrWhiteSpace(rule.Code))
                            fees[rule.Code.Trim()] = 0m;
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(rule.RowsPath))
                    {
                        (amount, detail) = LineAmount(rule, scope);
                    }
                    else
                    {
                        var rows = FeeValues.Items(scope.ResolveField(rule.RowsPath.Trim().Split('.')));
                        amount = 0;
                        foreach (var row in rows)
                            amount += LineAmount(rule, scope.WithRow(row)).Amount;
                        detail = rows.Count == 1 ? "1 row" : $"{rows.Count} rows";
                    }

                    var min = Bound(rule.MinFormula, rule.MinAmount, scope);
                    var max = Bound(rule.MaxFormula, rule.MaxAmount, scope);
                    if (min != null && amount < min)
                        amount = min.Value;
                    if (max != null && amount > max)
                        amount = max.Value;
                }
                catch (FeeExpressionException ex)
                {
                    // "needs a number at …" reads on from the label; formula mistakes follow a colon
                    return (result, char.IsLower(ex.Message[0]) ? $"'{rule.Label}' {ex.Message}" : $"'{rule.Label}': {ex.Message}");
                }

                amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);

                // Waived for this record: shown with what it would have been, charged as nothing
                decimal? waived = null;
                string? reason = null;
                if (rule.CanBeWaived && amount != 0 && context.Waived.TryGetValue(rule.Id, out var why))
                {
                    (waived, reason, amount) = (amount, why, 0m);
                }

                if (!string.IsNullOrWhiteSpace(rule.Code))
                    fees[rule.Code.Trim()] = amount;
                subtotal += amount;
                if (amount == 0 && waived == null)
                    continue;

                result.Add(new FeeLineDto
                {
                    Label = rule.Label, Amount = amount, Detail = detail, RuleId = rule.Id > 0 ? rule.Id : null,
                    CanBeWaived = rule.CanBeWaived, WaivedAmount = waived, WaiverReason = reason
                });
            }
            return (result, null);
        }

        /// <summary>The line's amount / rate / percentage: the number set, or the form's answer (formula) it comes from.</summary>
        private static decimal Value(FeeRuleDto rule, FeeScope scope) =>
            string.IsNullOrWhiteSpace(rule.AmountFormula) ? rule.Amount : FeeExpression.Parse(rule.AmountFormula).EvaluateNumber(scope);

        /// <summary>A minimum / maximum: from the form when it has a formula (no answer: no bound), else the number set.</summary>
        private static decimal? Bound(string? formula, decimal? amount, FeeScope scope)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return amount;
            var value = FeeExpression.Parse(formula).Evaluate(scope);
            return value == null || value is string { Length: 0 } ? null : FeeValues.Number(value)
                ?? throw new FeeExpressionException($"The bound gives '{FeeValues.Text(value)}', not a number.");
        }

        private static (decimal Amount, string? Detail) LineAmount(FeeRuleDto rule, FeeScope scope)
        {
            switch (rule.Kind)
            {
                case FeeRuleKind.Fixed:
                    return (Value(rule, scope), null);

                case FeeRuleKind.PerUnit:
                {
                    var number = RequiredNumber(rule, scope);
                    var rate = Value(rule, scope);
                    return (number * rate, $"{Format(number)} × ₹{Money(rate)}");
                }

                case FeeRuleKind.FromField:
                    return (RequiredNumber(rule, scope), null);

                case FeeRuleKind.PriceList:
                {
                    var prices = Prices(rule.TableJson);
                    var answers = FeeValues.Items(Read(scope, rule.FieldPath));
                    var total = 0m;
                    var priced = new List<string>();
                    foreach (var answer in answers)
                    {
                        var price = prices.FirstOrDefault(p => p.Value != AnyAnswer && FeeValues.Same(p.Value, answer))
                            ?? prices.FirstOrDefault(p => p.Value == AnyAnswer);
                        if (price == null)
                            continue;
                        total += price.Amount;
                        priced.Add(FeeValues.Text(answer));
                    }
                    return (total, priced.Count switch { 0 => null, 1 => priced[0], _ => string.Join(", ", priced) });
                }

                case FeeRuleKind.Slabs:
                {
                    var number = RequiredNumber(rule, scope);
                    var slab = Slabs(rule.TableJson).FirstOrDefault(s => s.UpTo == null || number <= s.UpTo);
                    if (slab == null)
                        return (0, null);
                    return slab.PerUnit
                        ? (number * slab.Amount, $"{Format(number)} × ₹{Money(slab.Amount)}")
                        : (slab.Amount, slab.UpTo == null ? $"{Format(number)} (above the slabs)" : $"{Format(number)} (up to {Format(slab.UpTo.Value)})");
                }

                case FeeRuleKind.Percent:
                {
                    var of = string.IsNullOrWhiteSpace(rule.Formula) ? scope.Subtotal : FeeExpression.Parse(rule.Formula).EvaluateNumber(scope);
                    var percent = Value(rule, scope);
                    return (of * percent / 100m, $"{Format(percent)}% of ₹{Money(of)}");
                }

                case FeeRuleKind.Formula:
                    return (FeeExpression.Parse(rule.Formula ?? string.Empty).EvaluateNumber(scope), null);

                default:
                    return (0, null);
            }
        }

        private static object? Read(FeeScope scope, string? path) =>
            string.IsNullOrWhiteSpace(path) ? null : scope.ResolveField(path.Trim().Split('.', StringSplitOptions.RemoveEmptyEntries));

        private static decimal RequiredNumber(FeeRuleDto rule, FeeScope scope) =>
            FeeValues.Number(Read(scope, rule.FieldPath))
            ?? throw new FeeExpressionException($"needs a number at '{rule.FieldPath}' in the application form, but none was found.");

        public static List<FeePrice> Prices(string? json) => ReadTable<FeePrice>(json);

        public static List<FeeSlab> Slabs(string? json) => ReadTable<FeeSlab>(json);

        private static List<T> ReadTable<T>(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new List<T>();
            try
            {
                return JsonSerializer.Deserialize<List<T>>(json, TableJson) ?? new List<T>();
            }
            catch (JsonException)
            {
                throw new FeeExpressionException("its table could not be read.");
            }
        }

        /// <summary>Null when the line can be worked out, otherwise what to correct (for the settings page).</summary>
        public static string? CheckLine(FeeRuleKind kind, string? fieldPath, string? formula, string? appliesWhen, string? tableJson, string? code, string? rowsPath,
            string? amountFormula = null, string? minFormula = null, string? maxFormula = null)
        {
            foreach (var (name, text) in new[] { ("Amount", amountFormula), ("Minimum", minFormula), ("Maximum", maxFormula) })
            {
                if (!string.IsNullOrWhiteSpace(text) && FeeExpression.Check(text) is { } valueError)
                    return name + " from the form: " + valueError;
            }

            if (!string.IsNullOrWhiteSpace(code) && !System.Text.RegularExpressions.Regex.IsMatch(code.Trim(), "^[A-Za-z_][A-Za-z0-9_]{0,49}$"))
                return "The code is a name of letters, digits and '_' (e.g. base), starting with a letter.";
            if (!string.IsNullOrWhiteSpace(rowsPath) && !System.Text.RegularExpressions.Regex.IsMatch(rowsPath.Trim(), @"^[A-Za-z0-9_.]{1,200}$"))
                return "The list of rows is a path like data.vehicles.";
            if (!string.IsNullOrWhiteSpace(appliesWhen) && FeeExpression.Check(appliesWhen) is { } conditionError)
                return "Applies when: " + conditionError;

            switch (kind)
            {
                case FeeRuleKind.PerUnit:
                case FeeRuleKind.FromField:
                case FeeRuleKind.PriceList:
                case FeeRuleKind.Slabs:
                    if (string.IsNullOrWhiteSpace(fieldPath))
                        return "Choose the form field the amount depends on (e.g. data.plotArea).";
                    break;
                case FeeRuleKind.Formula:
                    if (string.IsNullOrWhiteSpace(formula))
                        return "Enter the formula, e.g. data.rooms * 500.";
                    break;
            }
            if (kind is FeeRuleKind.Formula or FeeRuleKind.Percent && !string.IsNullOrWhiteSpace(formula) && FeeExpression.Check(formula) is { } formulaError)
                return "Formula: " + formulaError;

            try
            {
                if (kind == FeeRuleKind.PriceList)
                {
                    var prices = Prices(tableJson);
                    if (prices.Count == 0)
                        return "Add at least one answer and its price.";
                    if (prices.Any(p => string.IsNullOrWhiteSpace(p.Value)))
                        return "Every price needs the answer it is for (or * for any other answer).";
                    if (prices.Any(p => p.Amount < 0))
                        return "Prices cannot be negative.";
                    if (prices.GroupBy(p => p.Value.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
                        return "Each answer can have one price only.";
                }
                else if (kind == FeeRuleKind.Slabs)
                {
                    var slabs = Slabs(tableJson);
                    if (slabs.Count == 0)
                        return "Add at least one slab.";
                    if (slabs.Any(s => s.Amount < 0))
                        return "Slab amounts cannot be negative.";
                    for (var i = 1; i < slabs.Count; i++)
                    {
                        if (slabs[i - 1].UpTo == null || (slabs[i].UpTo != null && slabs[i].UpTo <= slabs[i - 1].UpTo))
                            return "Slabs go from small to large; only the last one may have no upper limit.";
                    }
                }
            }
            catch (FeeExpressionException)
            {
                return "The table could not be read.";
            }
            return null;
        }

        private static string Format(decimal value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);

        private static string Money(decimal value) => value.ToString("#,0.00", CultureInfo.InvariantCulture);
    }
}
