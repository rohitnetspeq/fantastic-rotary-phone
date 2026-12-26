using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.DTOs.DynamicDashboard;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Application.Interfaces
{
    public class ApplicationQueryItem
    {
        public utblFormBuilderApplication Application { get; set; } = default!;
        public string? DataJson { get; set; }
        public string? FormDefinitionId { get; set; }
        public string? SubmittedBy { get; set; }
    }


    public interface IApplicationFilterService
    {
        Task<IQueryable<ApplicationQueryItem>> GetApplicationQueryAsync();
        IQueryable<ApplicationQueryItem> GetFilterResolvedQuery(IQueryable<ApplicationQueryItem> query, ApplicationFilter filter);
        Task<IQueryable<ApplicationQueryItem>> GetJsonFilterResolvedQuery(IQueryable<ApplicationQueryItem> query, ApplicationFilter filter);
        IQueryable<utblMstDistrict> GetDistrictQuery();
        Task<List<DeserializedBeneficiaryData>> GetDeserializedDataAsync(IQueryable<utblFormBuilderApplication> query);
        BeneficiaryMetadata? DeserializeBeneficiaryData(string? json);
    }
}
