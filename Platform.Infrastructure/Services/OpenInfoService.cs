using Microsoft.EntityFrameworkCore;
using Platform.Infrastructure.Data;
using Platform.Application.DTOs;
using Platform.Application.Interfaces;
using Platform.Domain.Enums;
using Platform.Shared.Models;

namespace Platform.Infrastructure.Services
{
    public class OpenInfoService : IOpenInfoService
    {
        private readonly ApplicationDbContext _context;

        public OpenInfoService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Result<LoginCardInfo>> GetPublicInfo()
        {
            try
            {
                var model = new LoginCardInfo()
                {
                    DistrictCount = await _context.utblMstDistricts.Where(x => x.IsActive).CountAsync(),
                    BlockCount = await _context.utblMstBlocks.Where(x => x.IsActive).CountAsync(),
                    FormCount = await _context.utblFormBuilderFormDefinitions
                    .Where(x => x.Status == FormStatus.Published && x.Audience == FormAudience.Applicant).CountAsync()
                };

                return Result<LoginCardInfo>.Succeed(model);
            }
            catch (Exception ex)
            {
                return Result<LoginCardInfo>.Fail($"An error occurred while retrieving public information: {ex.Message}");
            }
        }
    }
}
