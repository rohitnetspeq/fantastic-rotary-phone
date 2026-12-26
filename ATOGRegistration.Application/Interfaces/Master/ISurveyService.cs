using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces.Master
{
    public interface ISurveyService
    {
        Task<PaginatedResult<SurveyListItemDto>> GetPagedAsync(FilterQuery query);
        Task<Result<List<SurveyListItemDto>>> GetAllAsync();
        Task<Result<List<SurveyListItemDto>>> GetListAsync();
        Task<Result<SurveyListItemDto>> GetByIdAsync(long id);
        Task<Result> SaveAsync(SurveyDto model);
        Task<Result> ChangeStatusAsync(SurveyStatusDto model);
    }
}
