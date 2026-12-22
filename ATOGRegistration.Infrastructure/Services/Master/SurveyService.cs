using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Application.Interfaces.Master;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Infrastructure.Services.Master
{
    public class SurveyService : ISurveyService
    {
        private readonly ApplicationDbContext _context;

        public SurveyService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Result<List<SurveyListItemDto>>> GetAllAsync()
        {
            try
            {
                var surveys = await _context.utblMstSurveys
                    .Where(s => s.Status)
                    .Select(s => new SurveyListItemDto
                    {
                        Id = s.SurveyID,
                        Name = s.SurveyName,
                        Period = s.Period,
                        Status = s.Status
                    })
                    .ToListAsync();

                return Result<List<SurveyListItemDto>>.Succeed(surveys);
            }
            catch (Exception ex)
            {
                return Result<List<SurveyListItemDto>>.Fail($"An error occurred while retrieving surveys: {ex.Message}");
            }
        }

        public async Task<Result<List<SurveyListItemDto>>> GetListAsync()
        {
            try
            {
                var surveys = await _context.utblMstSurveys
                    .OrderByDescending(x => x.Status)
                    .Select(s => new SurveyListItemDto
                    {
                        Id = s.SurveyID,
                        Name = s.SurveyName,
                        Period = s.Period,
                        Status = s.Status
                    })
                    .ToListAsync();

                return Result<List<SurveyListItemDto>>.Succeed(surveys);
            }
            catch (Exception ex)
            {
                return Result<List<SurveyListItemDto>>.Fail($"An error occurred while retrieving surveys: {ex.Message}");
            }
        }

        public async Task<PaginatedResult<SurveyListItemDto>> GetPagedAsync(FilterQuery filter)
        {
            try
            {
                var query = _context.utblMstSurveys
                .AsNoTracking()
                .AsQueryable();

                if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
                {
                    query = query.Where(s => s.SurveyName.Contains(filter.SearchTerm) || s.Period.Contains(filter.SearchTerm));
                }

                var total = await query.CountAsync();

                var result = await query
                    .OrderByDescending(x => x.SurveyID)
                    .Skip((filter.PageNo - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .Select(s => new SurveyListItemDto
                    {
                        Id = s.SurveyID,
                        Name = s.SurveyName,
                        Period = s.Period,
                        Status = s.Status
                    }).ToListAsync();

                return PaginatedResult<SurveyListItemDto>.Create(result, total, filter.PageNo, filter.PageSize);
            }
            catch (Exception ex)
            {
                return PaginatedResult<SurveyListItemDto>.Fail($"An error occurred while retrieving surveys: {ex.Message}");
            }
        }

        public async Task<Result> SaveAsync(SurveyDto model)
        {
            try
            {
                if (model.Id is not null)
                {
                    var survey = await _context.utblMstSurveys.FindAsync(model.Id);
                    if (survey is null)
                        return Result.Fail("Survey not found.");
                    survey.SurveyName = model.Name;
                    survey.Period = model.Period;
                    survey.Status = model.Status;
                    _context.utblMstSurveys.Update(survey);
                }
                else
                {
                    var newSurvey = new Domain.Entities.utblMstSurvey
                    {
                        SurveyName = model.Name,
                        Period = model.Period,
                        Status = model.Status
                    };
                    await _context.utblMstSurveys.AddAsync(newSurvey);
                }
                await _context.SaveChangesAsync();

                return Result.Succeed("Survey saved successfully.");
            }
            catch (Exception ex)
            {
                return Result.Fail($"An error occurred while saving the survey: {ex.Message}");
            }
        }

        public async Task<Result> ChangeStatusAsync(SurveyStatusDto model)
        {
            try
            {
                var survey = await _context.utblMstSurveys.FindAsync(model.Id);
                if (survey is null)
                    return Result.Fail("Survey not found.");
                survey.Status = model.Status;
                await _context.SaveChangesAsync();

                return Result.Succeed("Survey deleted successfully.");
            }
            catch (Exception ex)
            {
                return Result.Fail($"An error occurred while deleting the survey: {ex.Message}");
            }

        }

        public async Task<Result<SurveyListItemDto>> GetByIdAsync(long id)
        {
            try
            {
                var survey = await _context.utblMstSurveys.AsNoTracking().FirstOrDefaultAsync(x => x.SurveyID == id);
                if (survey is null)
                    return Result<SurveyListItemDto>.Fail("Survey not found");

                return Result<SurveyListItemDto>.Succeed(new SurveyListItemDto
                {
                    Id = survey.SurveyID,
                    Name = survey.SurveyName,
                    Period = survey.Period,
                    Status = survey.Status
                });
            }
            catch (Exception ex)
            {
                return Result<SurveyListItemDto>.Fail($"Error: {ex.Message}");
            }
        }
    }
}
