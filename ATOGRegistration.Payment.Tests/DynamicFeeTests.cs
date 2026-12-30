using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Payment.Services;
using Xunit;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>Fee lines driven by the form's answers: conditions, price lists, slabs, percentages, formulas, rows, renewals.</summary>
    public class DynamicFeeTests
    {
        private static FeeRuleDto Line(int id, string label, FeeRuleKind kind, Action<FeeRuleDto>? set = null)
        {
            var line = new FeeRuleDto { Id = id, Purpose = "payment", Label = label, Kind = kind, IsActive = true, SortOrder = id };
            set?.Invoke(line);
            return line;
        }

        private static (List<FeeLineDto> Lines, string? Error) Work(IEnumerable<FeeRuleDto> lines, string data, bool renewal = false, Dictionary<string, object?>? variables = null) =>
            FeeCalculator.Calculate(FeeCalculator.LinesFor(lines, "payment", null, renewal), FeeContext.From(data, variables, renewal));

        [Theory]
        [InlineData("1 + 2 * 3", 7)]
        [InlineData("(1 + 2) * 3", 9)]
        [InlineData("data.rooms * 500", 6000)]
        [InlineData("rooms > 10 ? 2000 : 1000", 2000)]
        [InlineData("max(data.rooms - 10, 0) * 200", 400)]
        [InlineData("min(3, 1, 2)", 1)]
        [InlineData("round(10 / 3, 2)", 3.33)]
        [InlineData("ceil(2.1) + floor(2.9) + abs(-1)", 6)]
        [InlineData("count(data.services)", 2)]
        [InlineData("sum(data.vehicles, 'seats')", 12)]
        [InlineData("if(contains(data.services, 'boating'), 300, 0)", 300)]
        [InlineData("data.category == 'Hotel' and data.rooms >= 12 ? 1 : 0", 1)]
        [InlineData("data.category in ['Resort', 'Hotel'] ? 1 : 0", 1)]
        [InlineData("not empty(data.missing) ? 1 : 0", 0)]
        [InlineData("data.missing * 5 + 1", 1)]
        [InlineData("number(data.area) + 1", 1201.5)]
        [InlineData("coalesce(data.missing, data.rooms)", 12)]
        public void Formulas_work_on_the_form_answers(string formula, double expected)
        {
            var data = FeeValues.FromJson("""
                { "rooms": 12, "category": "Hotel", "area": "1,200.50", "services": ["Boating", "Trekking"],
                  "vehicles": [ { "seats": 4 }, { "seats": "8" } ] }
                """);
            var value = FeeExpression.Parse(formula).EvaluateNumber(new FeeScope { Data = data });
            Assert.Equal((decimal)expected, value);
        }

        [Theory]
        [InlineData("1 +", "end of the formula")]
        [InlineData("foo(1)", "not a known function")]
        [InlineData("round()", "round()")]
        [InlineData("1 $ 2", "not allowed")]
        [InlineData("'open", "not closed")]
        public void Formula_mistakes_say_what_is_wrong(string formula, string message)
        {
            Assert.Contains(message, FeeExpression.Check(formula));
        }

        [Fact]
        public void Lines_apply_only_when_their_condition_holds_and_later_lines_read_earlier_ones()
        {
            var lines = new[]
            {
                Line(1, "Registration", FeeRuleKind.Fixed, l => { l.Amount = 1000; l.Code = "base"; }),
                Line(2, "Large hotel", FeeRuleKind.Fixed, l => { l.Amount = 2500; l.AppliesWhen = "data.category == 'Hotel' and data.rooms > 10"; }),
                Line(3, "Homestay rebate", FeeRuleKind.Formula, l => { l.Formula = "-fee.base / 2"; l.AppliesWhen = "data.category == 'Homestay'"; }),
                Line(4, "Surcharge", FeeRuleKind.Percent, l => l.Amount = 10),
                Line(5, "Cess on base", FeeRuleKind.Percent, l => { l.Amount = 2; l.Formula = "fee.base"; })
            };

            var hotel = Work(lines, """{ "category": "Hotel", "rooms": 12 }""");
            Assert.Null(hotel.Error);
            Assert.Equal(new[] { 1000m, 2500m, 350m, 20m }, hotel.Lines.Select(l => l.Amount));

            var homestay = Work(lines, """{ "category": "Homestay", "rooms": 3 }""");
            Assert.Equal(new[] { 1000m, -500m, 50m, 20m }, homestay.Lines.Select(l => l.Amount));
        }

        [Fact]
        public void Price_lists_price_each_chosen_answer_and_star_prices_the_rest()
        {
            var lines = new[]
            {
                Line(1, "Category", FeeRuleKind.PriceList, l => { l.FieldPath = "data.category"; l.TableJson = """[{"value":"Hotel","amount":5000},{"value":"Resort","amount":10000}]"""; }),
                Line(2, "Activities", FeeRuleKind.PriceList, l => { l.FieldPath = "data.services"; l.TableJson = """[{"value":"Boating","amount":300},{"value":"*","amount":100}]"""; })
            };

            var result = Work(lines, """{ "category": "resort", "services": { "Boating": true, "Trekking": true, "Paragliding": false } }""");
            Assert.Equal(new[] { 10000m, 400m }, result.Lines.Select(l => l.Amount));
            Assert.Equal("Boating, Trekking", result.Lines[1].Detail);

            // No answer: nothing charged, not an error
            Assert.Empty(Work(lines, "{}").Lines);
        }

        [Fact]
        public void Slabs_charge_the_first_slab_the_number_fits_in()
        {
            var lines = new[]
            {
                Line(1, "Rooms", FeeRuleKind.Slabs, l =>
                {
                    l.FieldPath = "data.rooms";
                    l.TableJson = """[{"upTo":10,"amount":1000},{"upTo":50,"amount":3000},{"upTo":null,"amount":80,"perUnit":true}]""";
                })
            };

            Assert.Equal(1000m, Work(lines, """{ "rooms": 10 }""").Lines.Single().Amount);
            Assert.Equal(3000m, Work(lines, """{ "rooms": 11 }""").Lines.Single().Amount);
            Assert.Equal(8000m, Work(lines, """{ "rooms": 100 }""").Lines.Single().Amount);
            Assert.Contains("data.rooms", Work(lines, "{}").Error);
        }

        [Fact]
        public void A_line_can_be_worked_out_per_row_and_added_up()
        {
            var lines = new[]
            {
                Line(1, "Vehicle permits", FeeRuleKind.PriceList, l =>
                {
                    l.RowsPath = "data.vehicles";
                    l.FieldPath = "row.type";
                    l.TableJson = """[{"value":"Bus","amount":2000},{"value":"Car","amount":500}]""";
                }),
                Line(2, "Seats", FeeRuleKind.Formula, l => { l.RowsPath = "data.vehicles"; l.Formula = "row.seats * 10"; l.MaxAmount = 150; })
            };

            var result = Work(lines, """{ "vehicles": [ { "type": "Bus", "seats": 10 }, { "type": "Car", "seats": 4 }, { "type": "Car", "seats": 4 } ] }""");
            Assert.Equal(new[] { 3000m, 150m }, result.Lines.Select(l => l.Amount));
            Assert.Equal("3 rows", result.Lines[0].Detail);
        }

        [Fact]
        public void Renewals_are_charged_renewal_lines_with_late_fines_and_new_applications_are_not()
        {
            var lines = new[]
            {
                Line(1, "Registration", FeeRuleKind.Fixed, l => { l.Amount = 5000; l.AppliesTo = FeeAppliesTo.NewOnly; }),
                Line(2, "Licence fee", FeeRuleKind.Fixed, l => l.Amount = 1000),
                Line(3, "Renewal fee", FeeRuleKind.Fixed, l => { l.Amount = 800; l.AppliesTo = FeeAppliesTo.RenewalOnly; }),
                Line(4, "Late fine", FeeRuleKind.Formula, l =>
                {
                    l.AppliesTo = FeeAppliesTo.RenewalOnly;
                    l.AppliesWhen = "renewal.daysLate > 0";
                    l.Formula = "renewal.inGrace ? renewal.monthsLate * 200 : 2000 + renewal.monthsLate * 500";
                    l.MaxAmount = 5000;
                }),
                Line(5, "Per day", FeeRuleKind.PerUnit, l => { l.AppliesTo = FeeAppliesTo.RenewalOnly; l.FieldPath = "renewal.daysLate"; l.Amount = 1; })
            };

            Assert.Equal(new[] { 5000m, 1000m }, Work(lines, "{}").Lines.Select(l => l.Amount));

            Dictionary<string, object?> Renewal(int days, bool inGrace, int months) => new()
            {
                ["renewal"] = new Dictionary<string, object?> { ["daysLate"] = (decimal)days, ["inGrace"] = inGrace, ["monthsLate"] = (decimal)months }
            };

            Assert.Equal(new[] { 1000m, 800m }, Work(lines, "{}", renewal: true, Renewal(0, false, 0)).Lines.Select(l => l.Amount));
            Assert.Equal(new[] { 1000m, 800m, 400m, 40m }, Work(lines, "{}", renewal: true, Renewal(40, true, 2)).Lines.Select(l => l.Amount));
            Assert.Equal(new[] { 1000m, 800m, 5000m, 400m }, Work(lines, "{}", renewal: true, Renewal(400, false, 14)).Lines.Select(l => l.Amount));
        }

        [Fact]
        public void Amounts_rates_percentages_and_bounds_can_come_from_the_form()
        {
            var lines = new[]
            {
                Line(1, "Declared fee", FeeRuleKind.Fixed, l => l.AmountFormula = "data.declaredFee"),
                Line(2, "Area", FeeRuleKind.PerUnit, l => { l.FieldPath = "data.area"; l.AmountFormula = "data.ratePerSqFt"; l.MaxFormula = "data.cap"; }),
                Line(3, "Seats", FeeRuleKind.PerUnit, l => { l.RowsPath = "data.vehicles"; l.FieldPath = "row.seats"; l.AmountFormula = "row.rate"; }),
                Line(4, "Tax", FeeRuleKind.Percent, l => { l.AmountFormula = "data.taxPercent"; l.MinFormula = "data.minimumTax"; })
            };

            var result = Work(lines, """
                { "declaredFee": "250", "area": 100, "ratePerSqFt": 3, "cap": 200, "taxPercent": 10, "minimumTax": 100,
                  "vehicles": [ { "seats": 4, "rate": 10 }, { "seats": 2, "rate": 5 } ] }
                """);
            Assert.Null(result.Error);
            // 250; 100 × 3 capped at 200; 4 × 10 + 2 × 5; 10% of 500 = 50, raised to the minimum 100
            Assert.Equal(new[] { 250m, 200m, 50m, 100m }, result.Lines.Select(l => l.Amount));

            // A bound the form does not answer is no bound
            var noCap = Work(lines.Take(2), """{ "declaredFee": 0, "area": 100, "ratePerSqFt": 3 }""");
            Assert.Equal(new[] { 300m }, noCap.Lines.Select(l => l.Amount));

            Assert.Contains("Amount from the form", FeeCalculator.CheckLine(FeeRuleKind.Fixed, null, null, null, null, null, null, amountFormula: "data.x *"));
        }

        [Fact]
        public void A_formula_mistake_is_reported_with_its_line()
        {
            var lines = new[] { Line(1, "Bad", FeeRuleKind.Formula, l => l.Formula = "data.category * 2") };
            Assert.Equal("'Bad': 'Hotel' is not a number.", Work(lines, """{ "category": "Hotel" }""").Error);
        }

        [Theory]
        [InlineData(FeeRuleKind.Formula, null, null, null, "Enter the formula")]
        [InlineData(FeeRuleKind.Formula, null, "1 +", null, "Formula:")]
        [InlineData(FeeRuleKind.PriceList, "data.category", null, "[]", "at least one answer")]
        [InlineData(FeeRuleKind.PriceList, "data.category", null, """[{"value":"A","amount":1},{"value":"a","amount":2}]""", "one price only")]
        [InlineData(FeeRuleKind.Slabs, "data.rooms", null, """[{"upTo":null,"amount":1},{"upTo":5,"amount":2}]""", "small to large")]
        [InlineData(FeeRuleKind.Slabs, null, null, """[{"upTo":5,"amount":2}]""", "Choose the form field")]
        public void Lines_are_checked_before_they_are_saved(FeeRuleKind kind, string? field, string? formula, string? table, string message)
        {
            Assert.Contains(message, FeeCalculator.CheckLine(kind, field, formula, null, table, null, null));
        }
    }
}
