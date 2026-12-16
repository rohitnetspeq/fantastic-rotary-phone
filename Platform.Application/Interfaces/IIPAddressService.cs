using Platform.Application.DTOs;
using Platform.Shared.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Platform.Application.Interfaces
{
    public interface IIPAddressService
    {
        Task<Result<string>> GetIPAddress();
        Task<Result<string>> GetProfileNameByUserIdAsync(string userId);
        List<FormValidationErrorDto> Validate(string schemaJson, Dictionary<string, object> formData);

    }
}
