using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Application.Interfaces
{
    public interface IFormSubmissionService
    {
        Task<Result<FormSubmissionDto>> GetByIdAsync(string id);
        Task<Result<FormSubmissionDto>> SubmitFormAsync(SubmitFormDto request, string userId);
        Task<Result<FormEditDto>> GetFormForEditAsync(string formDefinitionId, string applicationId, string userId);
        Task<Result<FormEditDto>> GetFormForConvertAsync(string formDefinitionId, string applicationId, string userId);
        Task<Result<PaginatedResult<FormSubmissionDto>>> GetAllSubmissionListAsync(PagedRequest request, string applicationId);
        Task<Result<FormSubmissionDto>> SaveDraftAsync(SubmitFormDto request, string userId);
        Task<Result<FormSubmissionDto>> UpdateSubmissionAsync(string id, UpdateFormDto request, string userId);
        Task<Result<bool>> DeleteAsync(string id,string userId);
        Task<Result<List<FormSubmissionDto>>> GetByApplicationIdAsync(string applicationId);
        Task<Result<bool>> ValidateFormDataAsync(string formDefinitionId, Dictionary<string, object> formData, int? stepNumber = null);
        Task<Result<Dictionary<string, object>>> GetSubmissionDataAsync(string submissionId);

        /// <summary>
        /// Submits the details last saved for a draft or returned application, as the applicant
        /// (<paramref name="userId"/>) would: used when a fee stage's payment submits the application.
        /// </summary>
        Task<Result> SubmitSavedAsync(string applicationId, string userId);
    }
}
