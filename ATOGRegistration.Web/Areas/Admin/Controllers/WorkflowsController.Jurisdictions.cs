using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    /// <summary>Jurisdictions: the page and its AJAX relays to /api/workflow/jurisdictions.</summary>
    public partial class WorkflowsController
    {
        /// <summary>Levels (each a master list: District › Block › GPU, Division › Range › Beat, …), their values, and the officers of each.</summary>
        public IActionResult Jurisdictions() => View();

        [HttpGet]
        public Task<IActionResult> JurisdictionLevels() => RelayGet("api/workflow/jurisdictions/levels");

        /// <summary>The master lists that are or can be levels.</summary>
        [HttpGet]
        public Task<IActionResult> JurisdictionMasters() => RelayGet("api/workflow/jurisdictions/masters");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveJurisdictionLevel([FromBody] JsonElement request) => RelayPost("api/workflow/jurisdictions/levels/save", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteJurisdictionLevel(int id) => RelayPost($"api/workflow/jurisdictions/levels/{id}/delete", new { });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> JurisdictionValues([FromBody] JsonElement query) => RelayPost("api/workflow/jurisdictions/values", query);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> JurisdictionOfficers([FromBody] JsonElement query) => RelayPost("api/workflow/jurisdictions/officers", query);

        /// <summary>One row per officer with all their mappings.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> JurisdictionOfficersGrouped([FromBody] JsonElement query) => RelayPost("api/workflow/jurisdictions/officers/grouped", query);

        /// <summary>Replaces one officer's mappings.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SetJurisdictionOfficer([FromBody] JsonElement request) => RelayPost("api/workflow/jurisdictions/officers/set", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> MapJurisdictionOfficers([FromBody] JsonElement request) => RelayPost("api/workflow/jurisdictions/officers/map", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> UnmapJurisdictionOfficer(long mappingId) => RelayPost($"api/workflow/jurisdictions/officers/{mappingId}/unmap", new { });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SyncJurisdictions(bool copyOfficers) => RelayPost($"api/workflow/jurisdictions/sync?copyOfficers={copyOfficers.ToString().ToLowerInvariant()}", new { });
    }
}
