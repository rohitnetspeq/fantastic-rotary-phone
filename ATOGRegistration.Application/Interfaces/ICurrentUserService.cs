namespace ATOGRegistration.Application.Interfaces
{
    public interface ICurrentUserService
    {
        string? UserID { get; }
        string? Role { get; }
        IReadOnlyList<string> Roles { get; }
    }
}
