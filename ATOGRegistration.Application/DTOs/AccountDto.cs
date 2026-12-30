namespace ATOGRegistration.Application.DTOs
{
    /// <summary>A person of the synced directory (Sikkim GO), for the permission screens.</summary>
    public class UserViewDto
    {
        public string UserId { get; set; } = string.Empty;
        public string? UserName { get; set; } = string.Empty;
        public string? Email { get; set; } = string.Empty;
        public string? Role { get; set; } = string.Empty;
    }
}
