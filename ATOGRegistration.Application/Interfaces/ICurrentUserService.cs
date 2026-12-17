namespace ATOGRegistration.Application.Interfaces
{
    public interface ICurrentUserService
    {
        string? UserID { get; }
        string? Role { get; }
        IReadOnlyList<string> Roles { get; }

        /// <summary>The signed-in VLE's CSC id (csc_id claim); null for everyone else.</summary>
        string? CscId { get; }
    }
}
