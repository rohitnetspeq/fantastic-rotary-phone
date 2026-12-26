namespace ATOGRegistration.Application.Interfaces
{
    public interface IEmailService
    {
        Task<bool> SendPasswordResetEmailAsync(string email, string username, string resetToken, string resetLink);
        Task<bool> SendWelcomeEmailAsync(string email, string username, string appLink);

        /// <summary>Sends an HTML email. Returns false (and logs) when it could not be sent.</summary>
        Task<bool> SendEmailAsync(string toEmail, string subject, string body);
    }
}
