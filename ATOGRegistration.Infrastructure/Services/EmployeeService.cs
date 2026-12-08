using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Infrastructure.Services
{
    public class EmployeeService : IEmployeeService
    {
        private readonly ApplicationDbContext _context;

        public EmployeeService(ApplicationDbContext context)
        {
            _context = context;
        }
        public async Task<Result> DeleteEmployeeAsync(int id)
        {
            try
            {
                var parEmpID = new SqlParameter("@EmployeeID", id);

                var result = await _context.SPMessages.FromSqlRaw("udspEmpDetailsDelete @EmployeeID", parEmpID).ToListAsync();

                return Result.Succeed(result.FirstOrDefault()!.Message!);
            }
            catch (Exception ex)
            {
                return Result.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result<EmployeeListItemDto>> GetEmployeeByIDAsync(int id)
        {
            try
            {
                var parEmpID = new SqlParameter("@EmployeeID", id);
                var employee = await _context.EmployeeListItemDtos.FromSqlRaw("select * from dbo.udfGetEmpByID(@EmployeeID)", parEmpID).ToListAsync();

                if (employee.Count == 0)
                {
                    return Result<EmployeeListItemDto>.Fail("No employee record found");
                }

                return Result<EmployeeListItemDto>.Succeed(employee.FirstOrDefault()!);
            }
            catch (Exception ex)
            {
                return Result<EmployeeListItemDto>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<PaginatedResult<EmployeeListItemDto>> GetEmployeeListAsync(int pageNo, int pageSize, string searchTerm)
        {
            try
            {
                var parStart = new SqlParameter("@Start", (pageNo - 1) * pageSize);
                var parPageSize = new SqlParameter("@PageSize", pageSize);
                var parSearch = new SqlParameter("@SearchTerm", string.IsNullOrEmpty(searchTerm) ? (object)DBNull.Value : searchTerm);
                var spOutput = new SqlParameter
                {
                    ParameterName = "@TotalCount",
                    SqlDbType = System.Data.SqlDbType.BigInt,
                    Direction = System.Data.ParameterDirection.Output
                };

                var result = await _context.EmployeeListItemDtos.FromSqlRaw("udspEmpListGetPaged @Start, @PageSize, @SearchTerm, @TotalCount OUTPUT",
                    parStart, parPageSize, parSearch, spOutput).ToListAsync();
                var totalRecords = int.Parse(spOutput.Value.ToString()!);

                return PaginatedResult<EmployeeListItemDto>.Create(result, totalRecords, pageNo, pageSize);
            }
            catch (Exception ex)
            {
                return PaginatedResult<EmployeeListItemDto>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result> SaveEmployeeAsync(utblEmployee employee)
        {
            try
            {
                var parEmpID = new SqlParameter("@EmployeeID", employee.EmployeeID);
                var parEmpName = new SqlParameter("@EmployeeName", employee.EmployeeName!.Trim());
                var parEmpAddress = new SqlParameter("@EmployeeAddress", employee.EmployeeAddress!.Trim());
                var parEmpContact = new SqlParameter("@EmployeeContact", employee.EmployeeContact!.Trim());
                var parEmpDesignation = new SqlParameter("@DesignationID", employee.DesignationID);
                var parEmpEmail = new SqlParameter("@EmployeeEmail", string.IsNullOrEmpty(employee.EmployeeEmail) ? (object)DBNull.Value : employee.EmployeeEmail.Trim());
                var parEmpStatus = new SqlParameter("@EmpStatus", employee.EmpStatus);
                var parEmpPhoto = new SqlParameter("@EmployeePhoto", string.IsNullOrEmpty(employee.EmployeePhoto) ? (object)DBNull.Value : employee.EmployeePhoto);
                var parEmpProfile = new SqlParameter("@EmployeeProfile", string.IsNullOrEmpty(employee.EmployeeProfile) ? (object)DBNull.Value : employee.EmployeeProfile);
                var parEmpFile = new SqlParameter("@EmployeeFile", string.IsNullOrEmpty(employee.EmployeeFile) ? (object)DBNull.Value : employee.EmployeeFile);
                var parUpdatedBy = new SqlParameter("@LastUpdatedBy", employee.LastUpdatedBy ?? "Admin");

                var result = await _context.SPMessages.FromSqlRaw("udspEmpDetailsSave @EmployeeID, @EmployeeName, @EmployeeAddress, @EmployeeContact, @DesignationID, @EmployeeEmail," +
                    "@EmpStatus, @EmployeePhoto, @EmployeeProfile, @EmployeeFile, @LastUpdatedBy", parEmpID, parEmpName, parEmpAddress, parEmpContact, parEmpDesignation, 
                    parEmpEmail, parEmpStatus, parEmpPhoto, parEmpProfile, parEmpFile, parUpdatedBy).ToListAsync();

                return Result.Succeed(result.FirstOrDefault()!.Message!);
            }
            catch (Exception ex)
            {
                return Result.Fail($"Error: {ex.Message}");
            }
        }
    }
}
