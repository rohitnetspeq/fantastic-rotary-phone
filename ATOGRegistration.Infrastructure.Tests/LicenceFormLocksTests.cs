using ATOGRegistration.Infrastructure.Services.Licensing;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>A renewal / change request that may change only some questions: the others are read-only and kept.</summary>
    public class LicenceFormLocksTests
    {
        [Fact]
        public void A_type_of_change_opens_only_its_questions()
        {
            var schema = System.Text.Json.Nodes.JsonNode.Parse("""{ "pages": [ { "elements": [ { "type": "text", "name": "tradeName" }, { "type": "text", "name": "address" } ] } ] }""")!.AsObject();
            LicenceFormLocks.Lock(schema, LicenceFormLocks.Fields("changeType, tradeName, address"));
            LicenceFormLocks.OpenWhen(schema, "changeType", new Dictionary<string, List<string>> { ["tradeName"] = new() { "name" }, ["address"] = new() { "premises", "address" } });
            var elements = schema["pages"]![0]!["elements"]!.AsArray();
            Assert.Equal("{changeType} anyof ['name'] or {changeType} = 'name'", elements[0]!["enableIf"]!.GetValue<string>());
            Assert.Contains("'premises', 'address'", elements[1]!["enableIf"]!.GetValue<string>());

            using var multi = System.Text.Json.JsonDocument.Parse("""["name","premises"]""");
            Assert.Equal(new[] { "name", "premises" }, LicenceFormLocks.Chosen(multi.RootElement.Clone()));
            using var single = System.Text.Json.JsonDocument.Parse("\"name\"");
            Assert.Equal(new[] { "name" }, LicenceFormLocks.Chosen(single.RootElement.Clone()));
        }

        [Fact]
        public void Only_the_changeable_questions_stay_editable()
        {
            var schema = JsonNode.Parse("""
                { "pages": [ { "elements": [
                    { "type": "text", "name": "tradeName" },
                    { "type": "panel", "name": "contact", "elements": [ { "type": "text", "name": "address" }, { "type": "text", "name": "pan" } ] },
                    { "type": "file", "name": "doc_gst" },
                    { "type": "html", "name": "note" } ] } ] }
                """)!.AsObject();
            LicenceFormLocks.Lock(schema, LicenceFormLocks.Fields("address, purposes"));

            var elements = schema["pages"]![0]!["elements"]!.AsArray();
            Assert.True(elements[0]!["readOnly"]!.GetValue<bool>());          // tradeName
            Assert.Null(elements[1]!["readOnly"]);                             // the panel stays open
            Assert.Null(elements[1]!["elements"]![0]!["readOnly"]);            // address may change
            Assert.True(elements[1]!["elements"]![1]!["readOnly"]!.GetValue<bool>());
            Assert.Null(elements[2]!["readOnly"]);                             // documents are uploaded again
            Assert.Null(elements[3]!["readOnly"]);

            Assert.False(LicenceFormLocks.IsLocked("isRenewal", LicenceFormLocks.Fields("address")));
        }
    }
}
