using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// Documents tab of the Masters page: the documents each application type asks for (rules), relayed to
    /// /api/document-rules. The form gets them as upload questions when it is filled in (IFormDocumentChecklist).
    /// </summary>
    public partial class MastersController
    {
        public IActionResult GetDocumentRules() => PartialView("DocumentRules");

        [HttpGet]
        public Task<IActionResult> DocumentRulesJson(string? serviceCode) =>
            RelayGet("api/document-rules" + (string.IsNullOrWhiteSpace(serviceCode) ? string.Empty : "?serviceCode=" + Uri.EscapeDataString(serviceCode)));

        [HttpGet]
        public Task<IActionResult> DocumentServicesJson() => RelayGet("api/workflow/services/list");

        [HttpGet]
        public Task<IActionResult> DocumentPreviewJson(string serviceCode) =>
            RelayGet($"api/document-rules/preview/{Uri.EscapeDataString(serviceCode ?? string.Empty)}");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveDocumentRule([FromBody] FormDocumentRuleDto request) => RelayPost("api/document-rules/save", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteDocumentRule(int id) => RelayPost($"api/document-rules/{id}/delete", new { });
    }
}
