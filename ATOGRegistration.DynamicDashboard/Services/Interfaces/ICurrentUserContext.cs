namespace ATOGRegistration.DynamicDashboard.Services.Interfaces
{
    public interface ICurrentUserContext
    {
        bool IsAuthenticated { get; }
        string UserID { get; }
        IReadOnlyCollection<string> Roles { get; }
    }
}
