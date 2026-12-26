using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Licensing.Services;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>"|Role A|Role B|" ⇄ role names, for utblFormBuilderFormDefinitions.OfficerRoles.</summary>
    public static class ReportFormRoles
    {
        public static IReadOnlyList<string> Split(string? roles) =>
            string.IsNullOrEmpty(roles) ? Array.Empty<string>() : roles.Split('|', StringSplitOptions.RemoveEmptyEntries);

        public static string? Join(IEnumerable<string> roles)
        {
            var list = roles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return list.Count == 0 ? null : "|" + string.Join("|", list) + "|";
        }
    }

    public class ReportFormService : IReportFormService
    {
        private readonly ApplicationDbContext _context;
        private readonly IWorkflowServiceCatalog _services;

        public ReportFormService(ApplicationDbContext context, IWorkflowServiceCatalog services)
        {
            _context = context;
            _services = services;
        }

        public async Task<IReadOnlyList<ReportFormDto>> ListAsync()
        {
            var forms = await _context.utblFormBuilderFormDefinitions
                .AsNoTracking()
                .Where(f => f.Status != FormStatus.Archived)
                .OrderByDescending(f => f.Audience).ThenBy(f => f.Name)
                .Select(f => new { f.Id, f.Name, f.Version, f.Status, f.Audience, f.OfficerRoles, f.ApplicantCanView, f.PrintSettingsJson })
                .ToListAsync();
            var usedBy = (await _services.ListAsync())
                .Where(s => !string.IsNullOrEmpty(s.FormId))
                .GroupBy(s => s.FormId!)
                .ToDictionary(g => g.Key, g => g.Select(s => s.Name).ToList());

            return forms.Select(f => new ReportFormDto
            {
                Id = f.Id,
                Name = f.Name,
                Version = f.Version,
                Status = f.Status.ToString(),
                IsOfficerReport = f.Audience == FormAudience.OfficerReport,
                Roles = ReportFormRoles.Split(f.OfficerRoles).ToList(),
                ApplicantCanView = f.Audience == FormAudience.OfficerReport && f.ApplicantCanView,
                UsedByApplicationTypes = usedBy.GetValueOrDefault(f.Id) ?? new List<string>(),
                Print = FormPrintSettingsDto.Parse(f.PrintSettingsJson)
            }).ToList();
        }

        public async Task<FormPrintSettingsDto> GetPrintSettingsAsync(string formId) =>
            FormPrintSettingsDto.Parse(await _context.utblFormBuilderFormDefinitions.AsNoTracking()
                .Where(f => f.Id == formId).Select(f => f.PrintSettingsJson).FirstOrDefaultAsync());

        public async Task<Result<RenderedPrintTemplateDto>> RenderPrintTemplateAsync(RenderPrintTemplateDto request)
        {
            var stored = await GetPrintSettingsAsync(request.FormId);
            var print = stored.ForViewer(request.Audience != PrintAudiences.Officer);
            if (print.Layout != PrintLayouts.Template || string.IsNullOrWhiteSpace(print.TemplateHtml))
                return Result<RenderedPrintTemplateDto>.Fail("The form does not print with a template.");

            return Render(print.TemplateHtml, print.TemplateCss, request.Model);
        }

        public Task<Result<RenderedPrintTemplateDto>> PreviewPrintTemplateAsync(PreviewPrintTemplateDto request) =>
            Task.FromResult(string.IsNullOrWhiteSpace(request.TemplateHtml)
                ? Result<RenderedPrintTemplateDto>.Fail("Write the template first.")
                : Render(request.TemplateHtml, request.TemplateCss, request.Model));

        public async Task<string?> FindApplicationAsync(string number)
        {
            number = (number ?? string.Empty).Trim();
            return number.Length == 0 ? null : await _context.utblFormBuilderApplications.AsNoTracking()
                .Where(a => a.ApplicationNumber == number || a.Id == number).Select(a => a.Id).FirstOrDefaultAsync();
        }

        private static Result<RenderedPrintTemplateDto> Render(string templateHtml, string? templateCss, System.Text.Json.Nodes.JsonObject model)
        {
            try
            {
                var rendered = DocumentTemplateEngine.Parse(templateHtml).Render(model);
                // Images: only data addresses the model already holds (drawn signatures, the logo); stored files are not
                // read here, since the model comes from the caller
                var html = rendered.Html.Replace(RenderedTemplate.ImagePlaceholder(-1), NoImage, StringComparison.Ordinal);
                for (var i = 0; i < rendered.ImagePaths.Count; i++)
                {
                    var path = rendered.ImagePaths[i];
                    html = html.Replace(RenderedTemplate.ImagePlaceholder(i),
                        path.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) ? path : NoImage, StringComparison.Ordinal);
                }
                return Result<RenderedPrintTemplateDto>.Succeed(new RenderedPrintTemplateDto { Html = html, Css = templateCss });
            }
            catch (DocumentTemplateException ex)
            {
                return Result<RenderedPrintTemplateDto>.Fail("The print template could not be filled in: " + ex.Message);
            }
        }

        private const string NoImage = "data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7";

        /// <summary>A layout without its template or view, or a template that does not parse; else null.</summary>
        private static string? PrintProblem(FormPrintSettingsDto print)
        {
            if (print.LayoutProblem() is { } problem)
                return problem;
            foreach (var (version, name) in new[] { (print, "The print template"), (print.Officer, "The officers' print template") })
            {
                if (version?.Layout == PrintLayouts.Template && DocumentTemplateEngine.Validate(version.TemplateHtml ?? string.Empty) is { } error)
                    return $"{name}: {error}";
            }
            return null;
        }

        public async Task<Result> SaveAsync(SaveReportFormDto request, string userId)
        {
            var form = await _context.utblFormBuilderFormDefinitions.FirstOrDefaultAsync(f => f.Id == request.FormId);
            if (form == null)
                return Result.Fail("The form was not found.");

            if (request.IsOfficerReport)
            {
                // An application form in use cannot become a report: applicants would lose it
                var users = (await _services.ListAsync()).Where(s => s.FormId == form.Id).Select(s => s.Name).ToList();
                if (users.Count > 0)
                    return Result.Fail($"\"{form.Name}\" is the application form of {string.Join(", ", users)}, so it cannot be a report form.");
            }

            form.Audience = request.IsOfficerReport ? FormAudience.OfficerReport : FormAudience.Applicant;
            // Who fills it is decided by the workflow step that uses it (its assignment), not here
            form.OfficerRoles = null;
            form.ApplicantCanView = request.IsOfficerReport && request.ApplicantCanView;
            if (request.Print != null)
            {
                if (PrintProblem(request.Print) is { } problem)
                    return Result.Fail(problem);
                form.PrintSettingsJson = request.Print.Serialize();
            }
            form.LastModifiedById = userId;
            form.LastModifiedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return Result.Succeed(request.IsOfficerReport ? "Saved as a report form." : "Saved as an application form.");
        }
    }
}
