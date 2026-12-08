using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Payment.Services;
using Xunit;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>
    /// Fee lines that read a report form officers fill (its latest save) next to lines on the application form, fixed
    /// charges and renewal values.
    /// </summary>
    public class ReportFeeTests
    {
        private const string Inspection = "11111111-2222-3333-4444-555555555555";

        private static FeeRuleDto Line(int id, string label, FeeRuleKind kind, Action<FeeRuleDto>? set = null)
        {
            var line = new FeeRuleDto { Id = id, Purpose = "payment", Label = label, Kind = kind, IsActive = true, SortOrder = id };
            set?.Invoke(line);
            return line;
        }

        private static readonly FeeRuleDto[] Lines =
        {
            Line(1, "Processing fee", FeeRuleKind.Fixed, l => l.Amount = 100),
            Line(2, "Category fee", FeeRuleKind.PriceList, l => { l.FieldPath = "data.category"; l.TableJson = """[{"value":"Hotel","amount":2000}]"""; }),
            Line(3, "Licence fee", FeeRuleKind.FromField, l => { l.FieldPath = "data.feeLicence"; l.SourceFormId = Inspection; }),
            Line(4, "Other charges", FeeRuleKind.Formula, l => { l.Formula = "row.amount"; l.RowsPath = "data.otherCharges"; l.SourceFormId = Inspection; }),
            Line(5, "Room surcharge", FeeRuleKind.Formula, l => { l.Formula = "data.extraRooms * 50 + (application.rooms > 10 ? 500 : 0)"; l.SourceFormId = Inspection; }),
            Line(6, "Late fine", FeeRuleKind.Formula, l => { l.Formula = "renewal.daysLate * 10"; l.AppliesTo = FeeAppliesTo.RenewalOnly; })
        };

        private const string Application = """{ "category": "Hotel", "rooms": 12 }""";
        private const string Report = """{ "feeLicence": 1500, "extraRooms": 2, "otherCharges": [ { "label": "Garbage", "amount": 300 }, { "label": "Signboard", "amount": 200 } ] }""";

        [Fact]
        public void Lines_read_the_report_form_the_application_form_fixed_charges_and_renewal_values_together()
        {
            var variables = new Dictionary<string, object?> { ["renewal"] = new Dictionary<string, object?> { ["daysLate"] = 5m } };
            var (lines, error) = FeeCalculator.Calculate(FeeCalculator.LinesFor(Lines, "payment", null, isRenewal: true),
                FeeContext.From(Application, variables, isRenewal: true, reports: new Dictionary<string, string> { [Inspection] = Report }));

            Assert.Null(error);
            Assert.Equal(new[] { ("Processing fee", 100m), ("Category fee", 2000m), ("Licence fee", 1500m), ("Other charges", 500m), ("Room surcharge", 600m), ("Late fine", 50m) },
                lines.Select(l => (l.Label, l.Amount)));
        }

        [Fact]
        public void A_report_not_filled_in_yet_holds_the_fee()
        {
            var (_, error) = FeeCalculator.Calculate(FeeCalculator.LinesFor(Lines, "payment", null), FeeContext.From(Application));
            Assert.Contains("not been filled in", error);
        }
    }
}
