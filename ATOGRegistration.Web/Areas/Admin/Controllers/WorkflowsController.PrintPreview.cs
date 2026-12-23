using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Models.Certificates;
using ATOGRegistration.Web.Models.PrintedForms;
using ATOGRegistration.Web.Services.PrintedForms;
using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    /// <summary>What the print dialog sends to preview a template before it is saved (Report forms → Print / PDF).</summary>
    public class PrintPreviewRequest
    {
        [Required, StringLength(450)]
        public string FormId { get; set; } = string.Empty;

        /// <summary>The version being edited (its template, heading, signatures…), as typed.</summary>
        [Required]
        public FormPrintSettingsDto Print { get; set; } = new();

        /// <summary><see cref="PrintAudiences"/>: the tab being edited.</summary>
        [StringLength(20)]
        public string? Audience { get; set; }

        /// <summary>A sample application (number or id) whose answers fill it in; empty: the questions unanswered.</summary>
        [StringLength(100)]
        public string? ApplicationNumber { get; set; }
    }

    /// <summary>
    /// Report forms → Print / PDF → Template → Preview: the template as typed, filled in like a real print with a sample
    /// application — this form's answers on it (the latest saved report, or the applicant's form), its other forms
    /// (forms.&lt;form&gt;) and details — and shown as the printable page.
    /// </summary>
    public partial class WorkflowsController
    {
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PreviewPrint([FromBody] PrintPreviewRequest request, [FromServices] IPrintedFormBuilder builder)
        {
            if (!ModelState.IsValid)
                return BadRequest("The preview request is not valid.");
            if (string.IsNullOrWhiteSpace(request.Print.TemplateHtml))
                return BadRequest("Write the template first.");

            string? subjectId = null;
            if (!string.IsNullOrWhiteSpace(request.ApplicationNumber))
            {
                var found = await _httpService.GetAsync<ApiResponseDto<string>>(
                    "api/workflow/report-forms/print/application?number=" + Uri.EscapeDataString(request.ApplicationNumber.Trim()));
                if (found is not { Success: true, Data.Length: > 0 })
                    return BadRequest(found?.Message ?? $"There is no application {request.ApplicationNumber.Trim()}.");
                subjectId = found.Data;
            }

            var forms = subjectId == null ? new List<PrintedOtherForm>() : await builder.ApplicationFormsAsync(subjectId);
            var own = forms.FirstOrDefault(f => f.FormId == request.FormId);
            string schemaJson, title;
            if (own != null)
            {
                schemaJson = own.SchemaJson;
                title = own.Title;
            }
            else
            {
                var form = await _httpService.GetAsync<ApiResponseDto<FormDefinitionDto>>($"api/formbuilder/getbyid/{Uri.EscapeDataString(request.FormId)}");
                if (form is not { Success: true, Data: not null })
                    return BadRequest("The form was not found.");
                schemaJson = form.Data.SchemaJson;
                title = form.Data.Name;
            }

            var print = request.Print;
            print.Layout = PrintLayouts.Template;
            print.Audience = request.Audience == PrintAudiences.Officer ? PrintAudiences.Officer : PrintAudiences.Applicant;
            var model = await builder.BuildAsync(title, schemaJson, own?.DataJson, print);
            model.FormId = request.FormId;
            model.SubjectId = subjectId;
            model.Forms = forms;
            model.SavedBy = own?.IsReport == true ? own.SavedBy : null;
            model.SavedOn = own?.IsReport == true ? own.SavedOn : null;
            model.Details = subjectId == null
                ? new List<PrintedDetail> { new("Application no.", "SAMPLE/0001", "number"), new("Service", "Sample service", "service") }
                : await builder.ApplicationDetailsAsync(subjectId);

            var rendered = await _httpService.PostAsync<ApiResponseDto<RenderedPrintTemplateDto>>("api/workflow/report-forms/print/preview",
                new PreviewPrintTemplateDto { TemplateHtml = print.TemplateHtml!, TemplateCss = print.TemplateCss, Model = await builder.TemplateModelAsync(model) });
            if (rendered is not { Success: true, Data: not null })
                return BadRequest(rendered?.Message ?? "The template could not be shown.");

            model.TemplateHtml = DocumentTemplateHtml.Safe(rendered.Data.Html);
            model.TemplateCss = DocumentTemplateHtml.Css(rendered.Data.Css);
            model.ForPdf = true; // no toolbar in the preview
            return View(PrintedFormResults.Page, model);
        }
    }
}
