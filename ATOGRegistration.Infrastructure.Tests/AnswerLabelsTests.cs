using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Licensing;
using ATOGRegistration.Infrastructure.Services.Master;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>The texts of choice answers kept in a licence snapshot: fixed choices, Yes/No, master lists, rows.</summary>
    public class AnswerLabelsTests : IDisposable
    {
        private readonly ApplicationDbContext _db;
        private readonly MasterListService _lists;

        public AnswerLabelsTests()
        {
            _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            _db.utblMstDistricts.Add(new utblMstDistrict { DistrictID = 10, DistrictName = "Namchi", IsActive = true, LastUpdatedBy = "seed" });
            _db.utblMstLists.Add(new utblMstList { Code = "district", Name = "District", BuiltIn = "district", SortOrder = 1, LastUpdatedBy = "system" });
            _db.utblMstLists.Add(new utblMstList { ListID = 50, Code = "trade", Name = "Trade", LastUpdatedBy = "seed" });
            _db.utblMstListItems.AddRange(
                new utblMstListItem { ItemID = 7, ListID = 50, Name = "Bakery", LastUpdatedBy = "seed" },
                new utblMstListItem { ItemID = 8, ListID = 50, Name = "Grocery", IsActive = false, LastUpdatedBy = "seed" });
            _db.SaveChanges();
            _lists = new MasterListService(_db);
        }

        public void Dispose() => _db.Dispose();

        private const string Schema = """
            {
              "pages": [ { "elements": [
                { "type": "dropdown", "name": "gender", "choices": [ { "value": "M", "text": "Male" }, "Other" ] },
                { "type": "dropdown", "name": "district", "choicesByUrl": { "url": "/MasterLists/Choices?list=district" } },
                { "type": "checkbox", "name": "trades", "choicesByUrl": { "url": "/MasterLists/Choices?list=trade&parent={district}" } },
                { "type": "boolean", "name": "owner", "labelTrue": "Owner", "labelFalse": "Tenant" },
                { "type": "radiogroup", "name": "use", "choices": [ { "value": "R", "text": { "default": "Residential", "ne": "आवासीय" } } ], "showOtherItem": true },
                { "type": "text", "name": "remarks" },
                { "type": "panel", "elements": [ { "type": "tagbox", "name": "langs", "choices": [ { "value": "en", "text": "English" }, { "value": "ne", "text": "Nepali" } ] } ] },
                { "type": "paneldynamic", "name": "plots", "templateElements": [ { "type": "dropdown", "name": "landType", "choices": [ { "value": "A", "text": "Agricultural" } ] } ] },
                { "type": "matrixdynamic", "name": "staff", "columns": [ { "name": "role", "cellType": "dropdown", "choices": [ { "value": "c", "text": "Cook" } ] }, { "name": "age", "cellType": "text" } ] }
              ] } ]
            }
            """;

        [Fact]
        public async Task Texts_of_fixed_choices_master_lists_yes_no_and_rows()
        {
            var data = JsonNode.Parse("""
                { "gender": "M", "district": 10, "trades": [ "7", "8" ], "owner": false, "use": "other", "use-Comment": "Godown", "remarks": "x",
                  "langs": [ "en", "ne" ], "plots": [ { "landType": "A" }, { "landType": "Z" } ], "staff": [ { "role": "c", "age": 30 } ] }
                """);
            var labels = await AnswerLabels.BuildAsync(Schema, data, _lists);

            Assert.Equal("Male", (string?)labels["gender"]);
            Assert.Equal("Namchi", (string?)labels["district"]);
            Assert.Equal("Bakery, Grocery", (string?)labels["trades"]); // also an item made inactive since
            Assert.Equal("Tenant", (string?)labels["owner"]);
            Assert.Equal("Godown", (string?)labels["use"]);
            Assert.Null(labels["remarks"]);
            Assert.Equal("English, Nepali", (string?)labels["langs"]);
            Assert.Equal("Agricultural", (string?)labels["plots"]![0]!["landType"]);
            Assert.Equal("Z", (string?)labels["plots"]![1]!["landType"]); // not a choice any more: the value
            Assert.Equal("Cook", (string?)labels["staff"]![0]!["role"]);
        }

        [Fact]
        public async Task No_form_or_answers_gives_no_texts()
        {
            Assert.Empty(await AnswerLabels.BuildAsync(null, JsonNode.Parse("{}"), _lists));
            Assert.Empty(await AnswerLabels.BuildAsync(Schema, null, _lists));
        }
    }
}
