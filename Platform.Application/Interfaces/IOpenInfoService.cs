using Platform.Application.DTOs;
using Platform.Shared.Models;

namespace Platform.Application.Interfaces
{
    public interface IOpenInfoService
    {
        Task<Result<LoginCardInfo>> GetPublicInfo();
    }
}
