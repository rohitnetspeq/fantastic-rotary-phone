using Platform.Application.DTOs;
using Platform.Shared.Models;

namespace Platform.Application.Interfaces.Master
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
