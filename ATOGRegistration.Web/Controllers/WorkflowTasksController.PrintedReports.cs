using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Models.PrintedForms;
using ATOGRegistration.Web.Services.PrintedForms;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// A saved officer report (a step's form or a button's own form) printed: the printable page or its PDF, laid out
    /// from the form (Views/Shared/PrintedForm, settings per form in Admin → Workflows → Report forms → Print). E.g. an
    /// inspection report downloaded, signed by hand and uploaded at a later button. The report is read through the
    /// workflow panel, so only those who may see it there can print it.
    /// </summary>
    public partial class WorkflowTasksController
    {
        [HttpGet]
        public async Task<IActionResult> PrintReport(string subjectId, long entryId,
            [FromServices] IPrintedFormBuilder builder) =>
            await ReportAsync(subjectId, entryId, builder, model => PrintedFormResults.PageOf(this, model));

        [HttpGet]
        public async Task<IActionResult> ReportPdf(string subjectId, long entryId,
            [FromServices] IPrintedFormBuilder builder, [FromServices] IWebHostEnvironment environment, [FromServices] ILogger<WorkflowTasksController> logger) =>
            await ReportAsync(subjectId, entryId, builder, model => PrintedFormResults.PdfAsync(this, environment, logger, model,
                model.Title + (model.Details.FirstOrDefault()?.Value is { } number ? "-" + number : string.Empty)));

        private async Task<IActionResult> ReportAsync(string subjectId, long entryId, IPrintedFormBuilder builder, Func<PrintedFormModel, Task<IActionResult>> result)
        {
            if (string.IsNullOrWhiteSpace(subjectId))
                return NotFound();

            var response = await _httpService.GetAsync<ApiResponseDto<WorkflowPanelDto?>>($"api/workflow/tasks/subject/{Uri.EscapeDataString(subjectId)}/panel");
            var entry = response is { Success: true, Data: not null } ? response.Data.History.FirstOrDefault(h => h.Id == entryId) : null;
            var report = entry?.StageForm;
            if (report == null || !report.Print.Enabled)
                return NotFound();

            var model = await builder.BuildAsync(report.Title, report.SchemaJson, report.DataJson, report.Print);
            model.SavedBy = entry!.ActorName;
            model.SavedOn = entry.PerformedOn;
            model.FormId = report.FormId;
            model.PdfUrl = Url.Action(nameof(ReportPdf), new { subjectId, entryId });
            // Always known to a template (application.number…); the standard layout shows them when set to
            model.Details = await ApplicationDetailsAsync(subjectId, entry.Label);
            await builder.ApplyLayoutAsync(model);
            return await result(model);
        }

        private Task<IActionResult> ReportAsync(string subjectId, long entryId, IPrintedFormBuilder builder, Func<PrintedFormModel, IActionResult> result) =>
            ReportAsync(subjectId, entryId, builder, model => Task.FromResult(result(model)));

        /// <summary>Application number, service and submission date; none when the application cannot be read.</summary>
        private async Task<List<PrintedDetail>> ApplicationDetailsAsync(string subjectId, string? savedWith)
        {
            var details = new List<PrintedDetail>();
            var application = await _httpService.GetAsync<ApiResponseDto<ApplicationDto>>($"api/applications/getapplicationById/{Uri.EscapeDataString(subjectId)}");
            if (application is { Success: true, Data: not null })
            {
                var a = application.Data;
                details.Add(new PrintedDetail("Application no.", a.ApplicationNumber, "number"));
                details.Add(new PrintedDetail("Service", a.ApplicationType, "service"));
                if ((a.SubmittedOn ?? a.SubmittedDate) is { } submitted)
                    details.Add(new PrintedDetail("Submitted on", submitted.ToLocalTime().ToString("dd/MM/yyyy"), "submittedOn"));
            }
            if (!string.IsNullOrWhiteSpace(savedWith))
                details.Add(new PrintedDetail("Saved with", savedWith!, "savedWith"));
            return details;
        }
    }
}
