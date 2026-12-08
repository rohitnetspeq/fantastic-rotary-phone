using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Web.Services;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// The built-in workflow action dialog as a server-rendered form (unobtrusive validation). The action is looked up
    /// again in the user's own panel (task actions, after-end actions or "take back"), so the form shows exactly what
    /// the workflow allows; the workflow API checks everything again when the form is posted. Actions with their own
    /// form or submit address (set in the designer) use your controllers instead, built on <see cref="IWorkflowActionDialog"/>.
    /// </summary>
    public partial class WorkflowTasksController
    {
        [HttpGet]
        public async Task<IActionResult> ActionForm(string subjectId, string actionKey, string? mode, string? formId)
        {
            var model = new WorkflowActionFormDto
            {
                SubjectId = subjectId,
                ActionKey = actionKey,
                Mode = string.IsNullOrWhiteSpace(mode) ? WorkflowActionDialog.ActionMode : mode,
                FormId = formId
            };

            var error = await _actionDialog.DescribeAsync(model);
            return error == null
                ? PartialView("_pvWorkflowActionForm", model)
                : Json(new { success = false, message = error });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitAction(WorkflowActionFormDto model)
        {
            // What the action needs comes from the workflow, not from the posted form
            var error = await _actionDialog.DescribeAsync(model);
            if (error != null)
                return Json(new { success = false, message = error });
            if (!string.IsNullOrWhiteSpace(model.Custom?.SubmitUrl))
                return Json(new { success = false, message = $"'{model.Title}' is submitted through its own page. Refresh the page." });

            _actionDialog.Validate(model, ModelState);
            if (ModelState.IsValid)
            {
                // Sent to the action's own API endpoint when one is set, else to the workflow's
                var result = await _actionDialog.SubmitAsync(model);
                if (result is { Success: true })
                    return Json(new { success = true, message = result.Message ?? $"{model.Title} done." });
                ModelState.AddModelError(string.Empty, result?.Message ?? "The action could not be completed.");
            }

            return PartialView("_pvWorkflowActionForm", model);
        }
    }
}
