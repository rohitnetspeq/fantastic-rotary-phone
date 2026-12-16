using Platform.Application.DTOs;
using Platform.Domain.Entities;
using Platform.Shared.Models;

namespace Platform.Application.Interfaces
{
    public interface IDesignationService
    {
        Task<Result<IEnumerable<DesignationListItemDto>>> GetDesignationListAsync();
        Task<Result<DesignationListItemDto>> GetDesignationByIDAsync(int id);
        Task<Result> SaveDesignationAsync(utblMstDesignation designation);
        Task<Result> DeleteDesignationAsync(int id);
    }
}
