using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Workflow;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Dtos;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>Printed forms: the applicant's and officers' versions, and layouts designed as templates.</summary>
    public class PrintLayoutTests : IDisposable
    {
        private readonly ApplicationDbContext _db;
        private readonly ReportFormService _service;
        private readonly utblFormBuilderFormDefinition _form;

        public PrintLayoutTests()
        {
            _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            _form = new utblFormBuilderFormDefinition { Name = "Inspection report", SchemaJson = "{}" };
            _db.utblFormBuilderFormDefinitions.Add(_form);
            _db.SaveChanges();
            _service = new ReportFormService(_db, new NoServices());
        }

        public void Dispose() => _db.Dispose();

        [Fact]
        public void Viewer_gets_the_officers_version_only_when_set()
        {
            var print = new FormPrintSettingsDto { Title = "Applicant copy", Officer = new FormPrintSettingsDto { Title = "Office copy", Enabled = false } };

            Assert.Equal("Applicant copy", print.ForViewer(isApplicant: true).Title);
            var officer = print.ForViewer(isApplicant: false);
            Assert.Equal("Office copy", officer.Title);
            Assert.False(officer.Enabled);
            Assert.Equal(PrintAudiences.Officer, officer.Audience);
            Assert.Null(officer.Officer);

            var same = new FormPrintSettingsDto { Title = "Everyone" }.ForViewer(isApplicant: false);
            Assert.Equal("Everyone", same.Title);
            Assert.Equal(PrintAudiences.Officer, same.Audience);
        }

        [Fact]
        public void Stored_settings_keep_the_officers_version_but_not_the_audience()
        {
            var print = new FormPrintSettingsDto
            {
                Layout = "nonsense",
                Audience = PrintAudiences.Applicant,
                Officer = new FormPrintSettingsDto { Layout = PrintLayouts.View, ViewName = " OfficeCopy ", Officer = new FormPrintSettingsDto() }
            };

            var read = FormPrintSettingsDto.Parse(print.Serialize());

            Assert.Equal(PrintLayouts.Standard, read.Layout);
            Assert.Null(read.Audience);
            Assert.Equal(PrintLayouts.View, read.Officer!.Layout);
            Assert.Equal("OfficeCopy", read.Officer.ViewName);
            Assert.Null(read.Officer.Officer);
        }

        [Fact]
        public async Task A_template_that_does_not_parse_is_refused()
        {
            var result = await _service.SaveAsync(new SaveReportFormDto
            {
                FormId = _form.Id,
                IsOfficerReport = true,
                Print = new FormPrintSettingsDto { Officer = new FormPrintSettingsDto { Layout = PrintLayouts.Template, TemplateHtml = "{% if answers.x %}open" } }
            }, "admin");

            Assert.False(result.IsSuccess);
            Assert.Contains("officers' print template", result.Message);
            Assert.Null((await _db.utblFormBuilderFormDefinitions.AsNoTracking().FirstAsync()).PrintSettingsJson);
        }

        [Fact]
        public async Task An_empty_template_or_view_name_is_refused()
        {
            var template = await _service.SaveAsync(new SaveReportFormDto { FormId = _form.Id, Print = new FormPrintSettingsDto { Layout = PrintLayouts.Template } }, "admin");
            var view = await _service.SaveAsync(new SaveReportFormDto { FormId = _form.Id, Print = new FormPrintSettingsDto { Layout = PrintLayouts.View } }, "admin");

            Assert.False(template.IsSuccess);
            Assert.False(view.IsSuccess);
        }

        [Fact]
        public async Task Each_audience_prints_its_own_template()
        {
            await _service.SaveAsync(new SaveReportFormDto
            {
                FormId = _form.Id,
                IsOfficerReport = true,
                Print = new FormPrintSettingsDto
                {
                    Layout = PrintLayouts.Template,
                    TemplateHtml = "<p>{{ application.number }}: {{ answers.remarks }}</p>",
                    TemplateCss = "p { color: red }",
                    Officer = new FormPrintSettingsDto { Layout = PrintLayouts.Template, TemplateHtml = "<p>Office {{ answers.remarks | upcase }}</p>" }
                }
            }, "admin");
            var model = new JsonObject { ["application"] = new JsonObject { ["number"] = "APP-1" }, ["answers"] = new JsonObject { ["remarks"] = "fine <ok>" } };

            var applicant = await _service.RenderPrintTemplateAsync(new RenderPrintTemplateDto { FormId = _form.Id, Audience = PrintAudiences.Applicant, Model = model });
            var officer = await _service.RenderPrintTemplateAsync(new RenderPrintTemplateDto { FormId = _form.Id, Audience = PrintAudiences.Officer, Model = model.DeepClone().AsObject() });

            Assert.Equal("<p>APP-1: fine &lt;ok&gt;</p>", applicant.Data!.Html);
            Assert.Equal("p { color: red }", applicant.Data.Css);
            Assert.Equal("<p>Office FINE &lt;OK&gt;</p>", officer.Data!.Html);
        }

        [Fact]
        public async Task Template_images_are_only_data_addresses_from_the_model()
        {
            await _service.SaveAsync(new SaveReportFormDto
            {
                FormId = _form.Id,
                Print = new FormPrintSettingsDto { Layout = PrintLayouts.Template, TemplateHtml = "<img src=\"{{ answers.sign | image }}\" /><img src=\"{{ answers.file | image }}\" />" }
            }, "admin");
            var model = new JsonObject { ["answers"] = new JsonObject { ["sign"] = "data:image/png;base64,AAAA", ["file"] = "uploads/secret.png" } };

            var rendered = await _service.RenderPrintTemplateAsync(new RenderPrintTemplateDto { FormId = _form.Id, Model = model });

            Assert.Contains("data:image/png;base64,AAAA", rendered.Data!.Html);
            Assert.DoesNotContain("secret", rendered.Data.Html);
        }

        [Fact]
        public async Task A_form_without_a_template_is_not_rendered()
        {
            var rendered = await _service.RenderPrintTemplateAsync(new RenderPrintTemplateDto { FormId = _form.Id, Model = new JsonObject() });

            Assert.False(rendered.IsSuccess);
        }

        [Fact]
        public async Task Preview_fills_in_the_unsaved_template_with_other_forms()
        {
            var model = new JsonObject
            {
                ["answers"] = new JsonObject { ["remarks"] = "Site is fine" },
                ["forms"] = new JsonObject { ["trade_licence"] = new JsonObject { ["answers"] = new JsonObject { ["shop_name"] = "Ram Stores" } } },
                ["applicationForm"] = new JsonObject { ["answers"] = new JsonObject { ["shop_name"] = "Ram Stores" } }
            };

            var rendered = await _service.PreviewPrintTemplateAsync(new PreviewPrintTemplateDto
            {
                TemplateHtml = "<p>{{ forms.trade_licence.answers.shop_name }} / {{ applicationForm.answers.shop_name }}: {{ answers.remarks }}"
                    + "{% if forms.site_inspection %} (inspected){% endif %}</p>",
                Model = model
            });

            Assert.Equal("<p>Ram Stores / Ram Stores: Site is fine</p>", rendered.Data!.Html);
            Assert.False((await _service.PreviewPrintTemplateAsync(new PreviewPrintTemplateDto { TemplateHtml = "{% if %}", Model = model })).IsSuccess);
        }

        [Fact]
        public async Task A_preview_application_is_found_by_number_or_id()
        {
            var application = new utblFormBuilderApplication { ApplicationNumber = "TL/2026/0007", ApplicationType = "Trade licence" };
            _db.utblFormBuilderApplications.Add(application);
            await _db.SaveChangesAsync();

            Assert.Equal(application.Id, await _service.FindApplicationAsync(" TL/2026/0007 "));
            Assert.Equal(application.Id, await _service.FindApplicationAsync(application.Id));
            Assert.Null(await _service.FindApplicationAsync("TL/2026/9999"));
        }

        private sealed class NoServices : IWorkflowServiceCatalog
        {
            public Task<IReadOnlyList<ServiceDto>> ListAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<ServiceDto>>(Array.Empty<ServiceDto>());

            public Task<WorkflowResult<ServiceDto>> GetAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
            public Task<ServiceDto?> FindForFormAsync(string? formId, CancellationToken cancellationToken = default) => Task.FromResult<ServiceDto?>(null);
            public Task<WorkflowResult<ServiceDto>> CreateAsync(SaveServiceRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) => throw new NotSupportedException();
            public Task<WorkflowResult<ServiceDto>> UpdateAsync(Guid id, SaveServiceRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        }
    }
}
