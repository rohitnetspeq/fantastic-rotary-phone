using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Master;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>
    /// Documents an application type asks for become the form's own upload questions: shown and required as the rules
    /// say, documents named by the chosen master items, and the items' yes/no fields as calculated values.
    /// </summary>
    public class FormDocumentChecklistTests : IDisposable
    {
        private const string FormId = "8c0d6c0e-5b1f-4a37-9a7e-1a3f2a0b9c11";

        private sealed class FakeServices : IWorkflowServiceCatalog
        {
            public Task<ServiceDto?> FindForFormAsync(string? formId, CancellationToken cancellationToken = default) =>
                Task.FromResult<ServiceDto?>(formId == FormId ? new ServiceDto { Code = "TRADE", FormId = FormId } : null);
            public Task<IReadOnlyList<ServiceDto>> ListAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<WorkflowResult<ServiceDto>> GetAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<WorkflowResult<ServiceDto>> CreateAsync(SaveServiceRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<WorkflowResult<ServiceDto>> UpdateAsync(Guid id, SaveServiceRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        }

        private readonly ApplicationDbContext _db;
        private readonly FormDocumentChecklist _documents;
        private readonly long _hotel, _grocery;

        public FormDocumentChecklistTests()
        {
            _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            var list = new utblMstList { Code = "trade-items", Name = "Trade items", LastUpdatedBy = "seed" };
            _db.utblMstLists.Add(list);
            _db.SaveChanges();
            var hotel = new utblMstListItem
            {
                ListID = list.ListID, Name = "Hotel", LastUpdatedBy = "seed",
                AttributesJson = "{\"asksHotel\": true, \"documents\": [{\"code\": \"fssai\", \"name\": \"FSSAI licence\", \"required\": true}, {\"code\": \"fire_noc\", \"name\": \"Fire NOC\", \"required\": false}]}"
            };
            var grocery = new utblMstListItem
            {
                ListID = list.ListID, Name = "Grocery", LastUpdatedBy = "seed",
                AttributesJson = "{\"asksHotel\": false, \"documents\": [{\"code\": \"fssai\", \"name\": \"FSSAI licence\", \"required\": false}]}"
            };
            _db.utblMstListItems.AddRange(hotel, grocery);
            _db.SaveChanges();
            (_hotel, _grocery) = (hotel.ItemID, grocery.ItemID);
            _documents = new FormDocumentChecklist(_db, new FakeServices(), NullLogger<FormDocumentChecklist>.Instance);
        }

        public void Dispose() => _db.Dispose();

        private async Task SaveAsync(FormDocumentRuleDto rule)
        {
            rule.ServiceCode = "TRADE";
            var saved = await _documents.SaveRuleAsync(rule, "admin");
            Assert.True(saved.IsSuccess, saved.Message);
        }

        [Fact]
        public async Task Rules_become_upload_questions_shown_and_required_as_they_say()
        {
            await SaveAsync(new FormDocumentRuleDto { DocumentCode = "Id-Proof", DocumentName = "Identity proof" });
            await SaveAsync(new FormDocumentRuleDto { DocumentCode = "moa", DocumentName = "Memorandum of association", Condition = "{applicantType} = 'COMP'" });
            await SaveAsync(new FormDocumentRuleDto { DocumentCode = "gst", DocumentName = "GST certificate", Required = false });
            await SaveAsync(new FormDocumentRuleDto { Kind = "items", ItemsQuestion = "purposes", ItemsList = "trade-items" });

            var schema = JsonNode.Parse((await _documents.InjectAsync(FormId,
                "{\"pages\":[{\"name\":\"p1\",\"elements\":[{\"type\":\"panel\",\"name\":\"docs\",\"documentChecklist\":true,\"elements\":[]}]}]}"))!)!.AsObject();
            var docs = schema["pages"]![0]!["elements"]![0]!["elements"]!.AsArray().Select(q => q!.AsObject()).ToDictionary(q => q["name"]!.GetValue<string>());

            Assert.Equal(new[] { "doc_id_proof", "doc_moa", "doc_gst", "doc_fssai", "doc_fire_noc" }, docs.Keys);
            Assert.True(docs["doc_id_proof"]["isRequired"]!.GetValue<bool>());
            Assert.Null(docs["doc_id_proof"]["visibleIf"]);
            Assert.Equal("{applicantType} = 'COMP'", docs["doc_moa"]["visibleIf"]!.GetValue<string>());
            Assert.Equal("{applicantType} = 'COMP'", docs["doc_moa"]["requiredIf"]!.GetValue<string>());
            Assert.Null(docs["doc_gst"]["isRequired"]);
            Assert.False(docs["doc_gst"]["storeDataAsText"]!.GetValue<bool>());

            // FSSAI: asked for either item, required only for the hotel; the fire NOC: optional, hotel only
            Assert.Equal($"{{purposes}} anyof [{_hotel}, {_grocery}]", docs["doc_fssai"]["visibleIf"]!.GetValue<string>());
            Assert.Equal($"{{purposes}} anyof [{_hotel}]", docs["doc_fssai"]["requiredIf"]!.GetValue<string>());
            Assert.Null(docs["doc_fire_noc"]["requiredIf"]);

            // The items' yes/no fields for the form's own conditions
            var value = Assert.Single(schema["calculatedValues"]!.AsArray())!;
            Assert.Equal(("purposes_asksHotel", $"{{purposes}} anyof [{_hotel}]"), (value["name"]!.GetValue<string>(), value["expression"]!.GetValue<string>()));
        }

        [Fact]
        public async Task A_document_can_offer_its_prescribed_format_to_download()
        {
            await SaveAsync(new FormDocumentRuleDto { DocumentCode = "form_vi", DocumentName = "Form VI", TemplatePath = "/uploads/forms/form-vi.pdf", TemplateName = "Download Form VI",
                Condition = "{applicantType} = 'COMP'" });
            Assert.False((await _documents.SaveRuleAsync(new FormDocumentRuleDto { ServiceCode = "TRADE", DocumentCode = "x", DocumentName = "X", TemplatePath = "../secret.txt" }, "admin")).IsSuccess);
            Assert.False((await _documents.SaveRuleAsync(new FormDocumentRuleDto { ServiceCode = "TRADE", DocumentCode = "x", DocumentName = "X", TemplatePath = "javascript:alert(1)" }, "admin")).IsSuccess);

            var schema = JsonNode.Parse((await _documents.InjectAsync(FormId,
                "{\"pages\":[{\"name\":\"p1\",\"elements\":[{\"type\":\"panel\",\"name\":\"docs\",\"documentChecklist\":true,\"elements\":[]}]}]}"))!)!.AsObject();
            var elements = schema["pages"]![0]!["elements"]![0]!["elements"]!.AsArray();
            var format = elements[0]!.AsObject();
            Assert.Equal(("html", "doc_form_vi_format", "{applicantType} = 'COMP'"),
                (format["type"]!.GetValue<string>(), format["name"]!.GetValue<string>(), format["visibleIf"]!.GetValue<string>()));
            Assert.Contains("href=\"/Files/Serve?path=%2Fuploads%2Fforms%2Fform-vi.pdf\"", format["html"]!.GetValue<string>());
            Assert.Equal("doc_form_vi", elements[1]!["name"]!.GetValue<string>());
        }

        [Fact]
        public async Task Without_a_checklist_panel_a_documents_page_is_added_and_other_forms_are_untouched()
        {
            await SaveAsync(new FormDocumentRuleDto { DocumentCode = "photo", DocumentName = "Photograph" });

            var schema = JsonNode.Parse((await _documents.InjectAsync(FormId, "{\"elements\":[{\"type\":\"text\",\"name\":\"tradeName\"}]}"))!)!.AsObject();
            var pages = schema["pages"]!.AsArray();
            Assert.Equal(2, pages.Count);
            Assert.Equal("tradeName", pages[0]!["elements"]![0]!["name"]!.GetValue<string>());
            Assert.Equal(("Documents", "doc_photo"), (pages[1]!["title"]!.GetValue<string>(), pages[1]!["elements"]![0]!["name"]!.GetValue<string>()));

            const string other = "{\"elements\":[]}";
            Assert.Equal(other, await _documents.InjectAsync("another-form", other));
        }

        [Fact]
        public async Task Rules_and_item_fields_are_checked()
        {
            Assert.False((await _documents.SaveRuleAsync(new FormDocumentRuleDto { ServiceCode = "TRADE", DocumentName = "No code" }, "admin")).IsSuccess);
            Assert.False((await _documents.SaveRuleAsync(new FormDocumentRuleDto { ServiceCode = "TRADE", Kind = "items", ItemsQuestion = "purposes", ItemsList = "nope" }, "admin")).IsSuccess);
            Assert.Null(MasterItemAttributes.Normalize("[1,2]", out var error));
            Assert.NotNull(error);
            Assert.Equal("{\"a\":true}", MasterItemAttributes.Normalize(" { \"a\" : true } ", out _));
        }
    }
}
