using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Services;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// A report form started from the application's answers: same names copied, then questions and list columns named
    /// differently mapped (e.g. the marking order's plot-wise verification from the applicant's tree details).
    /// </summary>
    public class WorkflowPrefillTests
    {
        private const string Application = """
        {
          "applicantName": "Pema Lhamu",
          "khasraNo": "12/3",
          "address": { "pin": "737101" },
          "treeDetails": [
            { "plotNo": "12/3", "treeSpecies": "Sal", "gbh": 4.2, "ownerNote": "near road" },
            { "plotNo": "14/1", "treeSpecies": "Champ", "gbh": 3.1 }
          ]
        }
        """;

        private static readonly FormFieldInfo[] Report =
        {
            new() { Name = "khasraNo" },
            new() { Name = "nameOfApplicant" },
            new() { Name = "pinCode" },
            new()
            {
                Name = "plots",
                Columns = new[] { new FormFieldInfo { Name = "plotNo" }, new FormFieldInfo { Name = "gbh" }, new FormFieldInfo { Name = "species" },
                                  new FormFieldInfo { Name = "verifiedGbh" } }
            }
        };

        private static JsonObject Build(params PrefillMapping[] mappings) =>
            JsonNode.Parse(WorkflowPrefill.Build(Application, Report, mappings)!)!.AsObject();

        [Fact]
        public void Same_names_are_copied_without_mappings()
        {
            var answers = Build();
            Assert.Equal("12/3", (string?)answers["khasraNo"]);
            Assert.Single(answers);
        }

        [Fact]
        public void Questions_named_differently_are_mapped_and_groups_read_by_path()
        {
            var answers = Build(
                new PrefillMapping { Field = "nameOfApplicant", Source = "applicantName" },
                new PrefillMapping { Field = "pinCode", Source = "address.pin" },
                new PrefillMapping { Field = "notOnTheReport", Source = "applicantName" });

            Assert.Equal("Pema Lhamu", (string?)answers["nameOfApplicant"]);
            Assert.Equal("737101", (string?)answers["pinCode"]);
            Assert.Null(answers["notOnTheReport"]);
        }

        [Fact]
        public void A_list_gets_one_row_per_application_row_with_its_columns_mapped()
        {
            var answers = Build(new PrefillMapping
            {
                Field = "plots",
                Source = "treeDetails",
                Columns = { new PrefillMapping { Field = "species", Source = "treeSpecies" } }
            });

            var rows = answers["plots"]!.AsArray();
            Assert.Equal(2, rows.Count);
            var first = rows[0]!.AsObject();
            // Same-name cells the report has, plus the mapped column; cells the report does not have are left out
            Assert.Equal(("12/3", 4.2m, "Sal"), ((string?)first["plotNo"], (decimal?)first["gbh"], (string?)first["species"]));
            Assert.Null(first["ownerNote"]);
            Assert.Null(first["verifiedGbh"]);
            Assert.Equal("Champ", (string?)rows[1]!["species"]);
        }

        [Fact]
        public void Nothing_to_copy_gives_no_answers()
        {
            Assert.Null(WorkflowPrefill.Build("""{ "other": 1 }""", Report, null));
            Assert.Null(WorkflowPrefill.Build(null, Report, null));
            Assert.Null(WorkflowPrefill.Build("not json", Report, null));
        }
    }
}
