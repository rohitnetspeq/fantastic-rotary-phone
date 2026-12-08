using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    public interface IDesignationService
    {
        Task<Result<IEnumerable<DesignationListItemDto>>> GetDesignationListAsync();
        Task<Result<DesignationListItemDto>> GetDesignationByIDAsync(int id);
        Task<Result> SaveDesignationAsync(utblMstDesignation designation);
        Task<Result> DeleteDesignationAsync(int id);
    }
}
