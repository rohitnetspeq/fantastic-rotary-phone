using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    public interface IEmployeeService
    {
        Task<Result> SaveEmployeeAsync(utblEmployee employee);
        Task<Result<EmployeeListItemDto>> GetEmployeeByIDAsync(int id);
        Task<PaginatedResult<EmployeeListItemDto>> GetEmployeeListAsync(int pageNo, int pageSize, string searchTerm);
        Task<Result> DeleteEmployeeAsync(int id);
    }
}
