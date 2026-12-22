using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class FormBuilderController : ControllerBase
    {
        private readonly IFormBuilderService _formBuilderService;
        private readonly IFormDocumentChecklist _documents;

        public FormBuilderController(IFormBuilderService formBuilderService, IFormDocumentChecklist documents)
        {
            _formBuilderService = formBuilderService;
            _documents = documents;
        }
        [HttpPost("create")]
        public async Task<IActionResult> Create([FromBody] CreateFormDefinitionDto model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ApiResponseDto<string>.Error("Invalid request data"));
            }
            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponseDto<string>.Error("User not authenticated"));
            }
            var result = await _formBuilderService.CreateAsync(model, userId);
            if (!result.IsSuccess)
            {
                return BadRequest(ApiResponseDto<string>.Error(result.Message));
            }
            return Ok(result);
            //return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id },
            //    ApiResponseDto<FormDefinitionDto>.Ok(result.Data, result.Message));

        }
        [HttpGet("getbyid/{id}")]
        public async Task<ActionResult<ApiResponseDto<FormDefinitionDto>>> GetById(string id)
        {
            var result = await _formBuilderService.GetByIdAsync(id);
            if (!result.IsSuccess)
            {
                return NotFound(ApiResponseDto<FormDefinitionDto>.Error(result.Message));
            }
            return Ok(ApiResponseDto<FormDefinitionDto>.Ok(result.Data!));
        }
        [HttpPost("list")]
        //public async Task<IActionResult> GetAll([FromBody] PagedRequest request)
        //{
        public async Task<ActionResult<ApiResponseDto<FormPaginatedResult<FormDefinitionDto>>>> GetAll([FromBody] PagedRequest request)
        {
            var result = await _formBuilderService.GetAllAsync(request);
            if (!result.IsSuccess)
            {
                return BadRequest(ApiResponseDto<FormPaginatedResult<FormDefinitionDto>>.Error(result.Message ?? "Failed."));
            }
            return Ok(ApiResponseDto<FormPaginatedResult<FormDefinitionDto>>.Ok(result.Data!));
        }

        [HttpPut("update/{id}")]
        public async Task<ActionResult<ApiResponseDto<FormDefinitionDto>>> Update(string id, [FromBody] UpdateFormDefinitionDto request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ApiResponseDto<FormDefinitionDto>.Error("Invalid request data"));
            }

            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponseDto<FormDefinitionDto>.Error("User not authenticated"));
            }
            var result = await _formBuilderService.UpdateAsync(id, request, userId);

            if (!result.IsSuccess)
            {
                return BadRequest(ApiResponseDto<FormDefinitionDto>.Error(result.Message));
            }
            return Ok(ApiResponseDto<FormDefinitionDto>.Ok(result.Data!, result.Message));
            //return Ok(ApiResponseDto<FormDefinitionDto>.Ok(result.Message));
        }
        [HttpDelete("delete/{id}")]
        public async Task<ActionResult<ApiResponseDto<bool>>> Delete(string id)
        {
            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            var result = await _formBuilderService.DeleteAsync(id, userId);
            if (!result.IsSuccess)
            {
                return BadRequest(ApiResponseDto<bool>.Error(result.Message));
            }

            return Ok(ApiResponseDto<bool>.Ok(result.Data, result.Message));
        }

        [HttpPost("publish/{id}")]
        public async Task<ActionResult<ApiResponseDto<FormDefinitionDto>>> Publish(string id)
        {
            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponseDto<FormDefinitionDto>.Error("User not authenticated"));
            }

            var result = await _formBuilderService.PublishAsync(id, userId);

            if (!result.IsSuccess)
            {
                return BadRequest(ApiResponseDto<FormDefinitionDto>.Error(result.Message));
            }

            return Ok(ApiResponseDto<FormDefinitionDto>.Ok(result.Data!, result.Message));
        }

        [HttpGet("active")]
        public async Task<ActionResult<ApiResponseDto<FormDefinitionDto>>> GetActive()
        {
            var result = await _formBuilderService.GetActiveAsync();

            if (!result.IsSuccess)
            {
                return NotFound(ApiResponseDto<List<FormListItem>>.Error(result.Message ?? "Forms not found"));
            }
            return Ok(ApiResponseDto<List<FormListItem>>.Ok(result.Data!));
        }
        #region Forms 
        [HttpGet("getpublishedform/{id}")]
        public async Task<ActionResult<ApiResponseDto<FormDefinitionDto>>> GetPublishedForm(string id)
        {
            var result = await _formBuilderService.GetPublishedVersionAsync(id);
            if (!result.IsSuccess)
            {
                return NotFound(ApiResponseDto<FormDefinitionDto>.Error(result.Message));
            }
            // The application type's documents (Admin ? Configuration ? Documents) go into the form being filled in
            result.Data!.SchemaJson = await _documents.InjectAsync(id, result.Data.SchemaJson) ?? result.Data.SchemaJson;
            return Ok(ApiResponseDto<FormDefinitionDto>.Ok(result.Data!));
        }
        #endregion
        [HttpPost("save-schema/{id}")]
        public async Task<ActionResult<ApiResponseDto<FormDefinitionDto>>> SaveSchema(string id, [FromBody] string schemaJson)
        {
            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponseDto<FormDefinitionDto>.Error("User not authenticated"));
            }

            var result = await _formBuilderService.SaveSchemaAsync(id, schemaJson, userId);

            if (!result.IsSuccess)
            {
                return BadRequest(ApiResponseDto<FormDefinitionDto>.Error(result.Message));
            }

            return Ok(ApiResponseDto<FormDefinitionDto>.Ok(result.Data!, result.Message));
        }
        #region Form Version
        [HttpGet("{id}/versions")]
        public async Task<ActionResult<ApiResponseDto<List<FormDefinitionDto>>>> GetVersionHistory(string id)
        {
            var result = await _formBuilderService.GetVersionHistoryAsync(id);

            if (!result.IsSuccess)
            {
                return BadRequest(ApiResponseDto<List<FormDefinitionDto>>.Error(result.Message));
            }

            return Ok(ApiResponseDto<List<FormDefinitionDto>>.Ok(result.Data!, result.Message));
        }

        [HttpGet("{id}/versions/{versionNumber}")]
        public async Task<ActionResult<ApiResponseDto<FormVersionDto>>> GetVersionByNumber(string id, int versionNumber)
        {
            var result = await _formBuilderService.GetVersionByNumberAsync(id, versionNumber);

            if (!result.IsSuccess)
            {
                return NotFound(ApiResponseDto<FormVersionDto>.Error(result.Message));
            }

            return Ok(ApiResponseDto<FormVersionDto>.Ok(result.Data!, result.Message));
        }

        [HttpPost("{id}/versions/{versionNumber}/restore")]
        public async Task<ActionResult<ApiResponseDto<FormDefinitionDto>>> RestoreVersion(string id, int versionNumber)
        {
            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponseDto<FormDefinitionDto>.Error("User not authenticated"));
            }

            var result = await _formBuilderService.RestoreVersionAsync(id, versionNumber, userId);

            if (!result.IsSuccess)
            {
                return BadRequest(ApiResponseDto<FormDefinitionDto>.Error(result.Message));
            }

            return Ok(ApiResponseDto<FormDefinitionDto>.Ok(result.Data!, result.Message));
        }

        [HttpGet("{id}/versions/compare")]
        public async Task<ActionResult<ApiResponseDto<VersionComparisonDto>>> CompareVersions(string id, [FromQuery] int version1, [FromQuery] int version2)
        {
            var result = await _formBuilderService.CompareVersionsAsync(id, version1, version2);

            if (!result.IsSuccess)
            {
                return BadRequest(ApiResponseDto<VersionComparisonDto>.Error(result.Message));
            }

            return Ok(ApiResponseDto<VersionComparisonDto>.Ok(result.Data!, result.Message));
        }
        #endregion

    }
}
