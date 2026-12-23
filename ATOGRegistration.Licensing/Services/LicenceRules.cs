using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Licensing.Models.Entities;
using ATOGRegistration.Licensing.Models.Enums;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Licensing.Services
{
    /// <summary>The date and number rules of a service's licences, without the database.</summary>
    internal static class LicenceRules
    {
        private static readonly Regex Token = new(@"\{(year|fy|service|seq)(?::(\d{1,2}))?\}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>The last valid day of a licence or document starting on <paramref name="start"/> (null: it does not expire).</summary>
        public static DateTime? ValidTo(IValidityRule settings, DateTime start)
        {
            start = start.Date;
            switch (settings.ValidityKind)
            {
                case LicenceValidityKind.Duration when settings.DurationValue is > 0:
                    var value = settings.DurationValue.Value;
                    var end = settings.DurationUnit switch
                    {
                        LicenceDurationUnit.Days => start.AddDays(value),
                        LicenceDurationUnit.Months => start.AddMonths(value),
                        _ => start.AddYears(value)
                    };
                    return end.AddDays(-1); // 1 year from 1 April is valid to 31 March

                case LicenceValidityKind.FixedDate when settings.FixedEndMonth is >= 1 and <= 12 && settings.FixedEndDay is >= 1:
                    var next = EndDateIn(settings, start.Year);
                    if (next < start)
                        next = EndDateIn(settings, start.Year + 1);
                    if (settings.ShortPeriodDays is > 0 && (next - start).TotalDays < settings.ShortPeriodDays.Value)
                        next = EndDateIn(settings, next.Year + 1);
                    return next;

                default:
                    return null;
            }
        }

        /// <summary>
        /// The validity of a licence or document issued on <paramref name="issuedOn"/>, reading the application's
        /// answers (<paramref name="model"/>, DocumentModel) where the rule says so:
        /// <list type="number">
        /// <item>it starts on <paramref name="start"/> (a renewal from the old expiry), else the ValidFromField answer, else the issue day;</item>
        /// <item>a period per answer (ValidityRules) wins when its condition holds;</item>
        /// <item>FromAnswers: the ValidToField date, else ValidFrom + the DurationField number (DurationUnit), else the
        /// rule's own period (DurationValue) if it has one;</item>
        /// <item>otherwise the kind's rule (a period, a fixed date, none);</item>
        /// <item>MaxValidDays caps it (also an open end).</item>
        /// </list>
        /// </summary>
        public static (DateTime From, DateTime? To) Validity(IValidityRule rule, JsonObject? model, DateTime issuedOn, DateTime? start = null)
        {
            var from = (start ?? (model != null ? AnswerDate(model, rule.ValidFromField) : null) ?? issuedOn).Date;
            DateTime? to;
            var perAnswer = model == null ? null
                : DocumentIssuingService.Read<List<ValidityRule>>(rule.ValidityRulesJson)?
                    .FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Field) && r.DurationValue > 0 && DocumentModel.Holds(r, model));
            if (perAnswer != null)
            {
                to = Add(from, perAnswer.DurationValue, perAnswer.DurationUnit);
            }
            else if (rule.ValidityKind == LicenceValidityKind.FromAnswers)
            {
                var length = model != null ? AnswerNumber(model, rule.DurationField) : null;
                to = (model != null ? AnswerDate(model, rule.ValidToField) : null)
                    ?? (length is > 0 && length <= 100_000 ? (DateTime?)Add(from, (int)length.Value, rule.DurationUnit ?? LicenceDurationUnit.Days) : null)
                    ?? (rule.DurationValue is > 0 ? (DateTime?)Add(from, rule.DurationValue.Value, rule.DurationUnit ?? LicenceDurationUnit.Days) : null);
            }
            else
            {
                to = ValidTo(rule, from);
            }

            if (rule.MaxValidDays is > 0 && (to == null || (to.Value.Date - from).TotalDays + 1 > rule.MaxValidDays.Value))
                to = from.AddDays(rule.MaxValidDays.Value - 1);
            if (to != null && to.Value.Date < from)
                to = from;
            return (from, to?.Date);
        }

        /// <summary>Whether a licence may be extended and its limits, after the extension rules (see utblLicSettings).</summary>
        public sealed record ExtensionLimits(bool Allowed, int? MaxDays, string? MaxField, int? MaxCount);

        /// <summary>
        /// Whether a licence with the answers <paramref name="model"/> may be extended: with no extension rules, always
        /// (the service's limits); with rules, only when one holds (the first; its blank limits are the service's).
        /// Not allowed: still the service's limits (a request already in progress when the rules changed).
        /// </summary>
        public static ExtensionLimits Extension(utblLicSettings settings, JsonObject? model)
        {
            var service = new ExtensionLimits(settings.ExtensionsAllowed, settings.ExtensionMaxDays, settings.ExtensionMaxField, settings.ExtensionMaxCount);
            var rules = DocumentIssuingService.Read<List<ExtensionRule>>(settings.ExtensionRulesJson);
            if (rules is not { Count: > 0 })
                return service;
            var rule = rules.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Field) && DocumentModel.Holds(r, model ?? new JsonObject()));
            return rule == null ? service with { Allowed = false }
                : new(settings.ExtensionsAllowed, rule.MaxDays ?? settings.ExtensionMaxDays, string.IsNullOrWhiteSpace(rule.MaxField) ? settings.ExtensionMaxField : rule.MaxField,
                    rule.MaxCount ?? settings.ExtensionMaxCount);
        }

        /// <summary>
        /// The expiry an approved extension gives: the ExtensionToField date, or the current expiry plus the
        /// ExtensionDaysField days; at most the longest extension (ExtensionMaxDays or the ExtensionMaxField answer, the
        /// smaller; an extension rule that holds may set its own) days later. Nothing later asked for: the current expiry.
        /// </summary>
        public static DateTime ExtendedTo(utblLicSettings settings, DateTime current, JsonObject model)
        {
            current = current.Date;
            var days = AnswerNumber(model, settings.ExtensionDaysField);
            var requested = AnswerDate(model, settings.ExtensionToField)
                ?? (days is > 0 and <= 36_600 ? current.AddDays((double)days.Value) : null);
            if (requested == null || requested.Value.Date <= current)
                return current;

            var extension = Extension(settings, model);
            var limits = new[] { (decimal?)extension.MaxDays, AnswerNumber(model, extension.MaxField) }.Where(l => l is >= 0).Select(l => l!.Value).ToList();
            var latest = limits.Count == 0 ? requested.Value.Date : current.AddDays((double)Math.Min(limits.Min(), 36_600));
            return requested.Value.Date <= latest ? requested.Value.Date : latest;
        }

        /// <summary>What is wrong in the extension rules (null: fine).</summary>
        public static string? ExtensionRulesProblem(IReadOnlyList<ExtensionRule>? rules) =>
            (rules?.Count ?? 0) > 30 ? "At most 30 extension rules."
            : (rules ?? Array.Empty<ExtensionRule>()).Where(r => !string.IsNullOrWhiteSpace(r.Field)).Any(r => r.Field.Trim().Length > 200 || (r.MaxField?.Trim().Length ?? 0) > 100)
                ? "A question's name in an extension rule is at most 200 characters (the longest-extension question 100)."
            : (rules ?? Array.Empty<ExtensionRule>()).Where(r => !string.IsNullOrWhiteSpace(r.Field)).Any(r => r.MaxDays is < 1 or > 36_600 || r.MaxCount is < 1 or > 100)
                ? "In an extension rule the longest extension is 1 to 36600 days, and at most 100 extensions."
            : (WriteExtensionRules(rules)?.Length ?? 0) > 4000 ? "The extension rules are too long: use fewer rules or values."
            : null;

        /// <summary>The extension rules as stored (rows with a question only).</summary>
        public static string? WriteExtensionRules(IReadOnlyList<ExtensionRule>? rules)
        {
            var list = (rules ?? Array.Empty<ExtensionRule>()).Where(r => !string.IsNullOrWhiteSpace(r.Field)).Select(r => new ExtensionRule
            {
                Field = r.Field.Trim(),
                Values = r.Values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct().ToList(),
                Not = r.Not,
                MaxDays = r.MaxDays,
                MaxField = string.IsNullOrWhiteSpace(r.MaxField) ? null : r.MaxField.Trim(),
                MaxCount = r.MaxCount
            }).ToList();
            return list.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(list, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        }

        private static DateTime Add(DateTime from, int value, LicenceDurationUnit unit) => (unit switch
        {
            LicenceDurationUnit.Days => from.AddDays(value),
            LicenceDurationUnit.Months => from.AddMonths(value),
            _ => from.AddYears(value)
        }).AddDays(-1);

        private static DateTime? AnswerDate(JsonObject model, string? field) =>
            string.IsNullOrWhiteSpace(field) ? null : DocumentTemplateEngine.Values.Date(DocumentModel.Resolve(model, field));

        private static decimal? AnswerNumber(JsonObject model, string? field) =>
            string.IsNullOrWhiteSpace(field) ? null : DocumentTemplateEngine.Values.Number(DocumentModel.Resolve(model, field));

        /// <summary>What is missing or wrong in a validity taken from answers (null: fine).</summary>
        public static string? AnswerValidityProblem(LicenceValidityKind kind, string? validToField, string? durationField, LicenceDurationUnit? unit,
            IReadOnlyList<ValidityRule>? rules, int? maxDays, params string?[] fields) =>
            kind == LicenceValidityKind.FromAnswers && string.IsNullOrWhiteSpace(validToField) && string.IsNullOrWhiteSpace(durationField)
                ? "Name the question with the last valid day, or the one with how long it is valid."
            : kind == LicenceValidityKind.FromAnswers && !string.IsNullOrWhiteSpace(durationField) && (unit == null || !Enum.IsDefined(unit.Value))
                ? "Choose the unit of the duration question (days, months or years)."
            : fields.Any(f => (f?.Trim().Length ?? 0) > 100) ? "A question's name is at most 100 characters."
            : maxDays is not null and (< 1 or > 36_600) ? "The longest validity is between 1 and 36600 days."
            : (rules?.Count ?? 0) > 30 ? "At most 30 periods by answer."
            : (rules ?? Array.Empty<ValidityRule>()).Any(r => !string.IsNullOrWhiteSpace(r.Field) && (r.DurationValue is < 1 or > 1000 || !Enum.IsDefined(r.DurationUnit)))
                ? "Each period by answer needs a length, e.g. 15 days."
            : null;

        /// <summary>The periods by answer as stored (rows with a question only).</summary>
        public static string? WriteValidityRules(IReadOnlyList<ValidityRule>? rules)
        {
            var list = (rules ?? Array.Empty<ValidityRule>()).Where(r => !string.IsNullOrWhiteSpace(r.Field)).Select(r => new ValidityRule
            {
                Field = r.Field.Trim(),
                Values = r.Values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct().ToList(),
                Not = r.Not,
                DurationValue = r.DurationValue,
                DurationUnit = r.DurationUnit
            }).ToList();
            return list.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(list, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        }

        private static DateTime EndDateIn(IValidityRule settings, int year)
        {
            var month = settings.FixedEndMonth!.Value;
            return new DateTime(year, month, Math.Min(settings.FixedEndDay!.Value, DateTime.DaysInMonth(year, month)));
        }

        /// <summary>Where the licence stands for renewal on <paramref name="today"/>.</summary>
        public static RenewalStatusDto Renewal(utblLicLicence licence, utblLicSettings? settings, DateTime today)
        {
            today = today.Date;
            var status = new RenewalStatusDto
            {
                LicenceId = licence.Id,
                LicenceNumber = licence.LicenceNumber,
                ValidTo = licence.ValidTo,
                RenewalSubjectId = licence.RenewalSubjectId
            };

            if (licence.Status == LicenceStatus.Renewed)
                return status.Not("It has been renewed already.");
            if (licence.Status == LicenceStatus.Revoked)
                return status.Not("It has been revoked.");
            if (licence.ValidTo == null || settings == null || settings.ValidityKind == LicenceValidityKind.None)
                return status.Not("It does not expire.");

            var validTo = licence.ValidTo.Value.Date;
            status.OpensOn = OpensOn(settings, validTo);
            status.GraceEndsOn = GraceEndsOn(settings, validTo);

            if (status.OpensOn != null && today < status.OpensOn)
            {
                status.State = LicenceRenewalState.Active;
                status.Reason = $"Renewal opens on {status.OpensOn:dd MMM yyyy}.";
            }
            else if (today <= validTo)
            {
                status.State = LicenceRenewalState.RenewalOpen;
                status.CanRenew = true;
            }
            else if (today <= status.GraceEndsOn)
            {
                status.State = LicenceRenewalState.InGrace;
                status.CanRenew = true;
                status.IsLate = true;
            }
            else
            {
                status.State = LicenceRenewalState.Expired;
                status.CanRenew = settings.RenewableAfterGrace;
                status.IsLate = true;
                if (!status.CanRenew)
                    status.Reason = "It expired and the grace period is over: apply for a new one.";
            }

            if (status.IsLate)
                status.DaysLate = (int)(today - validTo).TotalDays;

            // One renewal at a time
            if (status.CanRenew && licence.RenewalSubjectId != null)
            {
                status.CanRenew = false;
                status.Reason = "A renewal is already in progress.";
            }
            return status;
        }

        /// <summary>
        /// When renewal opens for a licence valid to <paramref name="validTo"/>: the calendar rule (day D of the month N
        /// months before), else N days before; null: any time before it expires.
        /// </summary>
        public static DateTime? OpensOn(utblLicSettings settings, DateTime validTo)
        {
            validTo = validTo.Date;
            if (settings.RenewalOpensMonthsBefore is >= 0 and var months)
                return DayOfMonth(new DateTime(validTo.Year, validTo.Month, 1).AddMonths(-months), settings.RenewalOpensOnDay ?? 1);
            return settings.RenewalOpensDaysBefore is >= 0 ? validTo.AddDays(-settings.RenewalOpensDaysBefore.Value) : null;
        }

        /// <summary>The last day of the grace period: the calendar rule (day D, default the last, of the month N months after), else N days after.</summary>
        public static DateTime GraceEndsOn(utblLicSettings settings, DateTime validTo)
        {
            validTo = validTo.Date;
            if (settings.GraceMonths is >= 0 and var months)
            {
                var end = DayOfMonth(new DateTime(validTo.Year, validTo.Month, 1).AddMonths(months), settings.GraceEndsOnDay ?? 31);
                return end < validTo ? validTo : end;
            }
            return validTo.AddDays(Math.Max(0, settings.GraceDays));
        }

        /// <summary>Day <paramref name="day"/> of the month of <paramref name="month"/>, at most its last day (31 → 30 April).</summary>
        private static DateTime DayOfMonth(DateTime month, int day) =>
            new(month.Year, month.Month, Math.Clamp(day, 1, DateTime.DaysInMonth(month.Year, month.Month)));

        /// <summary>The validity of the licence a renewal issues (answers: the renewal application's).</summary>
        public static (DateTime From, DateTime? To) RenewedValidity(utblLicSettings settings, utblLicLicence previous, DateTime issuedOn, JsonObject? model = null) =>
            Validity(settings, model, issuedOn,
                settings.RenewalStart == LicenceRenewalStart.OldExpiry && previous.ValidTo != null ? previous.ValidTo.Value.Date.AddDays(1) : issuedOn.Date);

        /// <summary>The period the running number restarts with (from the pattern's {year} / {fy}), or "all".</summary>
        public static string Period(string pattern, DateTime issuedOn) =>
            pattern.Contains("{fy}", StringComparison.OrdinalIgnoreCase) ? FinancialYear(issuedOn)
            : pattern.Contains("{year}", StringComparison.OrdinalIgnoreCase) ? issuedOn.Year.ToString(CultureInfo.InvariantCulture)
            : "all";

        public static string Number(string pattern, string serviceCode, DateTime issuedOn, int sequence) =>
            Token.Replace(pattern, m => m.Groups[1].Value.ToLowerInvariant() switch
            {
                "year" => issuedOn.Year.ToString(CultureInfo.InvariantCulture),
                "fy" => FinancialYear(issuedOn),
                "service" => serviceCode,
                _ => sequence.ToString(CultureInfo.InvariantCulture).PadLeft(m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 1, '0')
            });

        /// <summary>Codes and keys of templates and document types: lower case letters, digits, - and _.</summary>
        public static bool IsValidCode(string? code) =>
            !string.IsNullOrWhiteSpace(code) && Regex.IsMatch(code, @"^[a-z0-9][a-z0-9_\-]{0,49}$");

        /// <summary>The validity rule's own settings are complete (Duration: a period; FixedDate: a day of the year).</summary>
        public static string? ValidityProblem(LicenceValidityKind kind, int? durationValue, LicenceDurationUnit? unit, int? month, int? day, int? shortDays) =>
            !Enum.IsDefined(kind) ? "Choose how long it is valid."
            : kind == LicenceValidityKind.Duration && (durationValue is not (> 0 and <= 1000) || unit == null || !Enum.IsDefined(unit.Value))
                ? "Enter how long it is valid, e.g. 1 year."
            : kind == LicenceValidityKind.FixedDate && !(month is >= 1 and <= 12 && day is >= 1 && day <= DateTime.DaysInMonth(2024, month.Value))
                ? "Enter the day it ends every year, e.g. 31 March."
            : shortDays is < 0 or > 366 ? "Days must be between 0 and 366."
            : null;

        private static readonly Regex ReformatToken = new(@"\{(year|fy|service|old|oldseq)(?::(\d{1,2}))?\}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

        /// <summary>A reformat pattern uses the earlier number ({old} or {oldseq}) and only the known tokens.</summary>
        public static bool IsValidReformatPattern(string? pattern) =>
            !string.IsNullOrWhiteSpace(pattern) && pattern.Length <= 100
            && Regex.IsMatch(pattern, @"\{old(seq)?(:\d{1,2})?\}", RegexOptions.IgnoreCase)
            && Regex.Replace(pattern, @"\{[^}]*\}", m => ReformatToken.IsMatch(m.Value) ? string.Empty : "!").IndexOf('!') < 0;

        /// <summary>Why the serial pattern cannot be used (not a regular expression), or null.</summary>
        public static string? SerialPatternProblem(string? pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern))
                return null;
            if (pattern.Length > 200)
                return "The serial pattern is at most 200 characters.";
            try
            {
                _ = new Regex(pattern, RegexOptions.None, RegexTimeout);
                return null;
            }
            catch (ArgumentException)
            {
                return "The serial pattern is not a valid regular expression, e.g. (\\d+)$ or /(?<seq>\\d+)/.";
            }
        }

        /// <summary>The serial of an earlier number: the pattern's "seq" group or first group; default its last digits.</summary>
        public static string? Serial(string number, string? serialPattern)
        {
            try
            {
                var match = Regex.Match(number, string.IsNullOrWhiteSpace(serialPattern) ? @"(\d+)\D*$" : serialPattern, RegexOptions.None, RegexTimeout);
                if (!match.Success)
                    return null;
                var group = match.Groups["seq"].Success ? match.Groups["seq"] : match.Groups.Count > 1 ? match.Groups[1] : match.Groups[0];
                return group.Success && group.Value.Length > 0 ? group.Value : null;
            }
            catch (RegexMatchTimeoutException)
            {
                return null;
            }
        }

        /// <summary>
        /// The earlier number rewritten: TL/2019/00123 with TL/{fy}/{oldseq} on 1 May 2026 → TL/2026-27/00123. Null when
        /// the pattern needs a serial the number does not have.
        /// </summary>
        public static string? Reformat(string pattern, string earlier, string? serialPattern, string serviceCode, DateTime issuedOn)
        {
            var serial = pattern.Contains("{oldseq", StringComparison.OrdinalIgnoreCase) ? Serial(earlier, serialPattern) : null;
            if (serial == null && pattern.Contains("{oldseq", StringComparison.OrdinalIgnoreCase))
                return null;
            return ReformatToken.Replace(pattern, m => m.Groups[1].Value.ToLowerInvariant() switch
            {
                "year" => issuedOn.Year.ToString(CultureInfo.InvariantCulture),
                "fy" => FinancialYear(issuedOn),
                "service" => serviceCode,
                "old" => earlier,
                _ => m.Groups[2].Success ? serial!.TrimStart('0').PadLeft(int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), '0') : serial!
            });
        }

        /// <summary>Keys of carried values: a letter, then letters, digits and _ (at most 50).</summary>
        public static bool IsValidValueKey(string? key) =>
            !string.IsNullOrWhiteSpace(key) && Regex.IsMatch(key, @"^[A-Za-z][A-Za-z0-9_]{0,49}$");

        public static bool IsValidPattern(string? pattern) =>
            !string.IsNullOrWhiteSpace(pattern) && pattern.Length <= 100 && pattern.Contains("{seq", StringComparison.OrdinalIgnoreCase)
            && Regex.Replace(pattern, @"\{[^}]*\}", m => Token.IsMatch(m.Value) ? string.Empty : "!").IndexOf('!') < 0;

        /// <summary>"tradeName, address , mobile" → "tradeName,address,mobile" (distinct names); null when empty.</summary>
        public static string? FieldList(string? text)
        {
            var names = Fields(text);
            return names.Count == 0 ? null : string.Join(",", names);
        }

        public static IReadOnlyList<string> Fields(string? text) =>
            (text ?? string.Empty).Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(n => n.Length is > 0 and <= 100)
                .Distinct(StringComparer.Ordinal)
                .ToList();

        /// <summary>Page sizes a licence document can be printed on.</summary>
        public static readonly string[] PageSizes = { "A4", "A3", "A5", "Letter", "Legal" };

        private static readonly Regex DocumentViewPattern = new(@"^~/Views/[A-Za-z0-9_\-/]+\.cshtml$", RegexOptions.Compiled);

        /// <summary>Empty, or a Razor view of the host under ~/Views/ (no "..", e.g. ~/Views/Certificates/_pvTradeLicence.cshtml).</summary>
        public static bool IsValidDocumentView(string? view) =>
            string.IsNullOrWhiteSpace(view) || (view.Trim().Length <= 300 && DocumentViewPattern.IsMatch(view.Trim()) && !view.Contains("..", StringComparison.Ordinal));

        /// <summary>India's financial year (April-March), e.g. 2026-27.</summary>
        private static string FinancialYear(DateTime date)
        {
            var start = date.Month >= 4 ? date.Year : date.Year - 1;
            return $"{start}-{(start + 1) % 100:00}";
        }

        /// <summary>"30,7,1" → 30, 7, 1 (positive, distinct, largest first).</summary>
        public static IReadOnlyList<int> ReminderDays(string? text) =>
            (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)
                .Where(n => n > 0)
                .Distinct()
                .OrderByDescending(n => n)
                .ToList();
    }
}
