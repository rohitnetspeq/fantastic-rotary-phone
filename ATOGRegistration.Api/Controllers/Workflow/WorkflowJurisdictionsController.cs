using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Directory;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>
    /// Jurisdictions: levels (each a master list: District › Block › GPU, District › Office › Location, Division › Range ›
    /// Beat, …), their values synced from the masters, officers' mappings (each covering everything under it), the values
    /// each application type offers, and the transfer dialog's choices.
    /// </summary>
    [Route("api/workflow/jurisdictions")]
    [Authorize]
    public class WorkflowJurisdictionsController : WorkflowControllerBase
    {
        private readonly IWorkflowJurisdictions _jurisdictions;

        public WorkflowJurisdictionsController(IWorkflowJurisdictions jurisdictions, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _jurisdictions = jurisdictions;
        }

        [HttpGet("levels")]
        public async Task<IActionResult> Levels(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<JurisdictionLevelDto>>.Ok(await _jurisdictions.ListLevelsAsync(cancellationToken)));

        /// <summary>The master lists that are or can be levels.</summary>
        [HttpGet("masters")]
        public async Task<IActionResult> Masters(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<JurisdictionMasterDto>>.Ok(await _jurisdictions.ListMastersAsync(cancellationToken)));

        [HttpPost("levels/save")]
        public async Task<IActionResult> SaveLevel([FromBody] SaveJurisdictionLevelRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _jurisdictions.SaveLevelAsync(request, cancellationToken));

        [HttpPost("levels/{id:int}/delete")]
        public async Task<IActionResult> DeleteLevel(int id, CancellationToken cancellationToken) =>
            ToResponse(await _jurisdictions.DeleteLevelAsync(id, cancellationToken));

        [HttpPost("values")]
        public async Task<IActionResult> Values([FromBody] JurisdictionValueQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<JurisdictionValuePage>.Ok(await _jurisdictions.ListValuesAsync(query, cancellationToken)));

        /// <summary>The transfer dialog's cascading choices of a level (under a parent value).</summary>
        [HttpGet("choices/{levelCode}")]
        public async Task<IActionResult> Choices(string levelCode, [FromQuery] string? parent, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<LookupItem>>.Ok(await _jurisdictions.ChoicesAsync(levelCode, parent, cancellationToken)));

        [HttpPost("officers")]
        public async Task<IActionResult> Officers([FromBody] UserJurisdictionQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<UserJurisdictionPage>.Ok(await _jurisdictions.ListMappingsAsync(query, cancellationToken)));

        /// <summary>One row per officer with all their mappings.</summary>
        [HttpPost("officers/grouped")]
        public async Task<IActionResult> OfficersGrouped([FromBody] UserJurisdictionQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<OfficerJurisdictionsPage>.Ok(await _jurisdictions.ListOfficersAsync(query, cancellationToken)));

        /// <summary>Replaces one officer's mappings.</summary>
        [HttpPost("officers/set")]
        public async Task<IActionResult> SetOfficer([FromBody] SetOfficerJurisdictionsRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _jurisdictions.SetOfficerAsync(request, CurrentUserId, cancellationToken));

        [HttpPost("officers/map")]
        public async Task<IActionResult> MapOfficers([FromBody] MapJurisdictionUsersRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _jurisdictions.MapUsersAsync(request, CurrentUserId, cancellationToken));

        [HttpPost("officers/{mappingId:long}/unmap")]
        public async Task<IActionResult> UnmapOfficer(long mappingId, CancellationToken cancellationToken) =>
            ToResponse(await _jurisdictions.UnmapAsync(mappingId, cancellationToken));

        /// <summary>Syncs every level's values from its master; copyOfficers copies the earlier officer mappings too.</summary>
        [HttpPost("sync")]
        public async Task<IActionResult> Sync([FromQuery] bool copyOfficers, CancellationToken cancellationToken) =>
            ToResponse(await _jurisdictions.SyncAsync(copyOfficers, CurrentUserId, cancellationToken));

        /// <summary>The values an application type offers its applicants, per level (none at a level: all of them).</summary>
        [HttpGet("services/{serviceId:guid}/offered")]
        public async Task<IActionResult> OfferedValues(Guid serviceId, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<ServiceOfferedValuesDto>.Ok(await _jurisdictions.GetOfferedValuesAsync(serviceId, cancellationToken)));

        [HttpPost("services/{serviceId:guid}/offered/save")]
        public async Task<IActionResult> SaveOfferedValues(Guid serviceId, [FromBody] SaveOfferedValuesRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _jurisdictions.SaveOfferedValuesAsync(serviceId, request, cancellationToken));
    }
}
