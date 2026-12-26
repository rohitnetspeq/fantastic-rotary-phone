using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    public interface IOpenInfoService
    {
        Task<Result<LoginCardInfo>> GetPublicInfo();
    }
}
