using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>
    /// Taking over an application filed by someone else (e.g. by another VLE): the applicant is sent a one-time code and
    /// the application becomes the requester's once it is entered. Key Applications.TakeOver.
    /// </summary>
    [Route("api/application-handover")]
    [ApiController]
    [Authorize]
    public class ApplicationHandoverController : ControllerBase
    {
        private readonly IApplicationHandoverService _handover;

        public ApplicationHandoverController(IApplicationHandoverService handover)
        {
            _handover = handover;
        }

        [HttpPost("send-code")]
        public async Task<IActionResult> SendCode([FromBody] HandoverRequestDto request, CancellationToken cancellationToken)
        {
            var result = await _handover.RequestAsync(request.ApplicationNumber, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<HandoverChallengeDto>.Ok(result.Data, result.Message))
                : BadRequest(ApiResponseDto<HandoverChallengeDto>.Error(result.Message ?? "The code could not be sent."));
        }

        [HttpPost("verify")]
        public async Task<IActionResult> Verify([FromBody] HandoverVerifyDto request, CancellationToken cancellationToken)
        {
            var result = await _handover.VerifyAsync(request.HandoverId, request.Code, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<HandoverDoneDto>.Ok(result.Data, result.Message))
                : BadRequest(ApiResponseDto<HandoverDoneDto>.Error(result.Message ?? "The application could not be handed over."));
        }
    }
}
