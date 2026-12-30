using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Services;
using System.Text.Json;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Conditions on list answers: the number of rows of a dynamic panel / matrix, a column's total, any / every row,
    /// only the rows matching a filter, chosen answers and a fixed-row matrix's cells.
    /// </summary>
    public class ConditionListMeasureTests
    {
        private static readonly JsonElement Context = JsonDocument.Parse("""
        {
          "data": {
            "members": [
              { "name": "Pema", "age": 34, "relation": "Self" },
              { "name": "Dorjee", "age": 36, "relation": "Spouse" },
              { "name": "Karma", "age": 9, "relation": "Child" },
              { "name": "Tashi", "age": "12", "relation": "Child" },
              {}
            ],
            "crops": ["rice", "maize"],
            "fees": { "2024": { "amount": 1200, "paid": "yes" }, "2025": { "amount": 800 } },
            "rating": { "service": "good", "staff": "poor" },
            "empty": []
          },
          "reports": { "f1": { "plots": [ { "verifiedGbh": 4.5 }, { "verifiedGbh": 2 } ] } }
        }
        """).RootElement;

        private static bool Holds(string field, string? measure, string op, object? value, string? column = null, ConditionExpression? where = null) =>
            ConditionEvaluator.Evaluate(new ConditionExpression
            {
                Field = field, Measure = measure, Column = column, Where = where, Op = op,
                Value = value == null ? null : JsonSerializer.SerializeToElement(value)
            }, Context);

        private static ConditionExpression Rule(string field, string op, object value) =>
            new() { Field = field, Op = op, Value = JsonSerializer.SerializeToElement(value) };

        [Theory]
        [InlineData("gt", 3, true)]   // 4 rows; the blank one is not counted
        [InlineData("gt", 4, false)]
        [InlineData("eq", 4, true)]
        public void Counts_rows_of_a_list(string op, int value, bool expected) =>
            Assert.Equal(expected, Holds("data.members", ConditionMeasures.Count, op, value));

        [Fact]
        public void Counts_only_rows_matching_the_filter()
        {
            var children = new ConditionExpression { All = new() { Rule("relation", "eq", "Child") } };
            Assert.True(Holds("data.members", ConditionMeasures.Count, "eq", 2, where: children));

            var adults = new ConditionExpression { All = new() { Rule("age", "gte", 18) } };
            Assert.True(Holds("data.members", ConditionMeasures.Count, "lt", "3", where: adults)); // value typed as text
        }

        [Fact]
        public void Totals_and_extremes_of_a_column()
        {
            Assert.True(Holds("data.members", ConditionMeasures.Sum, "eq", 91, "age")); // "12" as text counts too
            Assert.True(Holds("data.members", ConditionMeasures.Min, "eq", 9, "age"));
            Assert.True(Holds("data.members", ConditionMeasures.Max, "gt", 35, "age"));
            Assert.True(Holds("data.members", ConditionMeasures.Avg, "gt", 22, "age"));
            Assert.True(Holds("reports.f1.plots", ConditionMeasures.Sum, "eq", 6.5, "verifiedGbh"));

            var children = new ConditionExpression { All = new() { Rule("relation", "eq", "Child") } };
            Assert.True(Holds("data.members", ConditionMeasures.Sum, "eq", 21, "age", children));
        }

        [Fact]
        public void An_empty_list_totals_zero_and_has_no_smallest()
        {
            Assert.True(Holds("data.empty", ConditionMeasures.Sum, "eq", 0, "age"));
            Assert.True(Holds("data.empty", ConditionMeasures.Max, "empty", null, "age"));
            Assert.False(Holds("data.missing", ConditionMeasures.Max, "gt", 0, "age"));
            Assert.True(Holds("data.missing", ConditionMeasures.Count, "eq", 0));
        }

        [Fact]
        public void Any_and_every_row()
        {
            Assert.True(Holds("data.members", ConditionMeasures.AnyRow, "eq", "Spouse", "relation"));
            Assert.False(Holds("data.members", ConditionMeasures.AnyRow, "eq", "Parent", "relation"));
            Assert.True(Holds("data.members", ConditionMeasures.EveryRow, "notEmpty", null, "name"));
            Assert.False(Holds("data.members", ConditionMeasures.EveryRow, "gte", 18, "age"));
            Assert.False(Holds("data.empty", ConditionMeasures.EveryRow, "notEmpty", null, "name")); // no rows: not "every"
        }

        [Fact]
        public void Chosen_answers_and_matrix_rows()
        {
            Assert.True(Holds("data.crops", ConditionMeasures.Count, "gte", 2));
            Assert.True(Holds("data.crops", ConditionMeasures.AnyRow, "eq", "maize"));
            // A fixed-row matrix: its answered rows, and any row's answer
            Assert.True(Holds("data.rating", ConditionMeasures.Count, "eq", 2));
            Assert.True(Holds("data.rating", ConditionMeasures.AnyRow, "eq", "poor"));
            Assert.True(Holds("data.fees", ConditionMeasures.Sum, "eq", 2000, "amount"));
        }

        [Fact]
        public void A_single_cell_is_a_plain_path()
        {
            Assert.True(Holds("data.fees.2024.amount", null, "gt", 1000));
            Assert.True(Holds("data.rating.staff", null, "eq", "poor"));
            Assert.True(Holds("data.members.1.relation", null, "eq", "Spouse"));
        }

        [Fact]
        public void Measure_round_trips_in_the_graph_json()
        {
            var json = """{ "field": "data.members", "measure": "count", "where": { "all": [ { "field": "age", "op": "gte", "value": 18 } ] }, "op": "gt", "value": 1 }""";
            var rule = JsonSerializer.Deserialize<ConditionExpression>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.Equal("count", rule.Measure);
            Assert.True(ConditionEvaluator.Evaluate(rule, Context));
        }
    }
}
