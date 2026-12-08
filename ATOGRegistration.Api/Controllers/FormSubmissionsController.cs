using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class FormSubmissionsController : ControllerBase
    {
        private readonly IFormSubmissionService _formSubmissionService;
        private readonly IFormDocumentChecklist _documents;
        private readonly IRenewalFormData _renewalForms;
        private readonly IApplicationService _applications;
        private readonly ILogger<FormSubmissionsController> _logger;

        public FormSubmissionsController(IFormSubmissionService formSubmissionService, IFormDocumentChecklist documents, IRenewalFormData renewalForms,
            IApplicationService applications, ILogger<FormSubmissionsController> logger)
        {
            _formSubmissionService = formSubmissionService;
            _documents = documents;
            _renewalForms = renewalForms;
            _applications = applications;
            _logger = logger;
        }
        [HttpGet("getbyid/{id}")]
        public async Task<ActionResult<ApiResponseDto<FormSubmissionDto>>> GetById(string id)
        {
            try
            {
                var result = await _formSubmissionService.GetByIdAsync(id);
                if (!result.IsSuccess)
                    return NotFound(new ApiResponseDto<FormSubmissionDto> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<FormSubmissionDto> { Success = true, Data = result.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving form submission {Id}", id);
                return StatusCode(500, new ApiResponseDto<FormSubmissionDto> { Success = false, Message = "An error occurred" });
            }
        }

        [HttpPost("submit")]
        public async Task<ActionResult<ApiResponseDto<FormSubmissionDto>>> Submit([FromBody] SubmitFormDto submitDto)
        {
            try
            {
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized();

                var result = await _formSubmissionService.SubmitFormAsync(submitDto, userId);
                if (!result.IsSuccess)
                    return BadRequest(new ApiResponseDto<FormSubmissionDto> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<FormSubmissionDto> { Success = true, Message = result.Message, Data = result.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting form");
                return StatusCode(500, new ApiResponseDto<FormSubmissionDto> { Success = false, Message = "An error occurred" });
            }
        }
        [HttpGet("getformforedit/{formDefinitionId}/{applicationId}")]
        public async Task<ActionResult<ApiResponseDto<FormEditDto>>> GetFormForEdit(string formDefinitionId, string applicationId)
        {
            try
            {
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }
                var result = await _formSubmissionService.GetFormForEditAsync(formDefinitionId, applicationId, userId);
                if (!result.IsSuccess)
                {
                    return NotFound(new ApiResponseDto<FormEditDto>
                    {
                        Success = false,
                        Message = result.Message
                    });
                }
                // The application type's documents (Admin ? Configuration ? Documents), as when it was filled in
                result.Data!.SchemaJson = await _documents.InjectAsync(formDefinitionId, result.Data.SchemaJson) ?? result.Data.SchemaJson;
                // A renewal / change request: what the holder may not change is read-only (and kept on save)
                result.Data.SchemaJson = await _renewalForms.LockSchemaAsync(applicationId, result.Data.SchemaJson) ?? result.Data.SchemaJson;
                // The licence and documents issued for it (download buttons on View Submission, as on the list)
                (result.Data.Licence, result.Data.Documents) = await _applications.GetIssuedOutputsAsync(applicationId, userId);

                return Ok(new ApiResponseDto<FormEditDto>
                {
                    Success = true,
                    Message = result.Message,
                    Data = result.Data
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading submitted form for editing");
                return StatusCode(500, new ApiResponseDto<FormEditDto>
                {
                    Success = false,
                    Message = "An error occurred while loading the form"
                });
            }
        }
         [HttpGet("getformforconvert/{formDefinitionId}/{applicationId}")]
        public async Task<ActionResult<ApiResponseDto<FormEditDto>>> GetFormForConvertAsync(string formDefinitionId, string applicationId)
        {
            try
            {
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }
                var result = await _formSubmissionService.GetFormForConvertAsync(formDefinitionId, applicationId, userId);
                if (!result.IsSuccess)
                {
                    return NotFound(new ApiResponseDto<FormEditDto>
                    {
                        Success = false,
                        Message = result.Message
                    });
                }

                return Ok(new ApiResponseDto<FormEditDto>
                {
                    Success = true,
                    Message = result.Message,
                    Data = result.Data
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading submitted form for editing");
                return StatusCode(500, new ApiResponseDto<FormEditDto>
                {
                    Success = false,
                    Message = "An error occurred while loading the form"
                });
            }
        }

        [HttpPost("list")]
        public async Task<ActionResult<ApiResponseDto<PaginatedResult<FormSubmissionDto>>>> GetAllSubmissionList([FromBody] PagedRequest request, [FromQuery] string? applicationId = null)
        {
            try
            {
                var result = await _formSubmissionService.GetAllSubmissionListAsync(request, applicationId);
                if (!result.IsSuccess)
                    return BadRequest(new ApiResponseDto<PaginatedResult<FormSubmissionDto>> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<PaginatedResult<FormSubmissionDto>> { Success = true, Data = result.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving form submissions");
                return StatusCode(500, new ApiResponseDto<PaginatedResult<FormSubmissionDto>> { Success = false, Message = "An error occurred" });
            }
        }
        [HttpPost("draft")]
        public async Task<ActionResult<ApiResponseDto<FormSubmissionDto>>> SaveDraft([FromBody] SubmitFormDto submitDto)
        {
            try
            {
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized();

                var result = await _formSubmissionService.SaveDraftAsync(submitDto, userId);
                if (!result.IsSuccess)
                    return BadRequest(new ApiResponseDto<FormSubmissionDto> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<FormSubmissionDto> { Success = true, Message = result.Message, Data = result.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving draft");
                return StatusCode(500, new ApiResponseDto<FormSubmissionDto> { Success = false, Message = "An error occurred" });
            }
        }

        [HttpPut("update")]
        public async Task<ActionResult<ApiResponseDto<FormSubmissionDto>>> Update([FromBody] UpdateFormDto submitDto)
        {
            try
            {
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized();

                var result = await _formSubmissionService.UpdateSubmissionAsync(submitDto.SubmissionId, submitDto, userId);
                if (!result.IsSuccess)
                    return BadRequest(new ApiResponseDto<FormSubmissionDto> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<FormSubmissionDto> { Success = true, Message = result.Message, Data = result.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating form submission {Id}", submitDto.SubmissionId);
                return StatusCode(500, new ApiResponseDto<FormSubmissionDto> { Success = false, Message = "An error occurred" });
            }
        }

        [HttpDelete("delete/{id}")]
        public async Task<ActionResult<ApiResponseDto<bool>>> Delete(string id)
        {
            try
            {
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized();
                var result = await _formSubmissionService.DeleteAsync(id, userId);
                if (!result.IsSuccess)
                    return BadRequest(new ApiResponseDto<bool> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<bool> { Success = true, Message = result.Message, Data = result.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting form submission {Id}", id);
                return StatusCode(500, new ApiResponseDto<bool> { Success = false, Message = "An error occurred" });
            }
        }

        [HttpGet("application/{applicationId}")]
        public async Task<ActionResult<ApiResponseDto<List<FormSubmissionDto>>>> GetByApplicationId(string applicationId)
        {
            try
            {
                var result = await _formSubmissionService.GetByApplicationIdAsync(applicationId);
                if (!result.IsSuccess)
                    return BadRequest(new ApiResponseDto<List<FormSubmissionDto>> { Success = false, Message = result.Message });

                return Ok(new ApiResponseDto<List<FormSubmissionDto>> { Success = true, Data = result.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving submissions for application {ApplicationId}", applicationId);
                return StatusCode(500, new ApiResponseDto<List<FormSubmissionDto>> { Success = false, Message = "An error occurred" });
            }
        }
    }
}
