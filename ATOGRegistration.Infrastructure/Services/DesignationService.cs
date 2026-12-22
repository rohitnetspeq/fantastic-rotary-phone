using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Infrastructure.Services
{
    public class DesignationService : IDesignationService
    {
        private readonly ApplicationDbContext _context;

        public DesignationService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Result> DeleteDesignationAsync(int id)
        {
            try
            {
                var current_designation = await _context.utblMstDesignations.FindAsync(id);
                if (current_designation == null)
                {
                    return Result.Fail("No designation record found");
                }

                _context.utblMstDesignations.Remove(current_designation!);
                await _context.SaveChangesAsync();
                return Result.Succeed("Designation removed");
            }
            catch (Exception ex)
            {
                return Result.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result<DesignationListItemDto>> GetDesignationByIDAsync(int id)
        {
            try
            {
                var designation = await _context.utblMstDesignations.Where(x => x.DesignationID == id).FirstOrDefaultAsync();
                if (designation == null)
                {
                    return Result<DesignationListItemDto>.Fail("No record found");
                }

                return Result<DesignationListItemDto>.Succeed(new DesignationListItemDto()
                {
                    DesignationID = designation.DesignationID,
                    DesignationName = designation.DesignationName,
                    LastUpdatedBy = designation.LastUpdatedBy,
                    TransDate = designation.TransDate,
                });
            }
            catch (Exception ex)
            {
                return Result<DesignationListItemDto>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result<IEnumerable<DesignationListItemDto>>> GetDesignationListAsync()
        {
            try
            {
                var designations = await _context.utblMstDesignations.ToListAsync();

                var designations_dto = designations.Select(x => new DesignationListItemDto()
                {
                    DesignationID = x.DesignationID,
                    DesignationName = x.DesignationName,
                    LastUpdatedBy = x.LastUpdatedBy,
                    TransDate = x.TransDate,
                }).ToList();

                return Result<IEnumerable<DesignationListItemDto>>.Succeed(designations_dto);
            }
            catch (Exception ex)
            {
                return Result<IEnumerable<DesignationListItemDto>>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result> SaveDesignationAsync(utblMstDesignation designation)
        {
            try
            {
                if (designation.DesignationID == 0)
                {
                    _context.utblMstDesignations.Add(designation);
                    await _context.SaveChangesAsync();

                    return Result.Succeed("New designation Added");
                }
                else
                {
                    var current_designation = await _context.utblMstDesignations.FindAsync(designation.DesignationID);

                    if (current_designation == null)
                    {
                        return Result.Fail("Designation details not found");
                    }

                    current_designation.DesignationName = designation.DesignationName;
                    current_designation.LastUpdatedBy = designation.LastUpdatedBy;
                    current_designation.TransDate = DateTime.Now;

                    _context.utblMstDesignations.Update(current_designation);
                    await _context.SaveChangesAsync();

                    return Result.Succeed("Designation details updated");
                }
            }
            catch (Exception ex)
            {
                return Result.Fail($"Error: {ex.Message}");
            }
        }
    }
}
