namespace ATOGRegistration.DynamicDashboard.Services.Interfaces
{
    public interface IReportAccessService
    {
        Task<bool> HasAccessAsync(long reportID, CancellationToken cancellationToken = default);
    }
}
