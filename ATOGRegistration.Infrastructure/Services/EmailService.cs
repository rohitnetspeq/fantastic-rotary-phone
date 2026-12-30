using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.Interfaces;
using System.Net;
using System.Net.Mail;

namespace ATOGRegistration.Infrastructure.Services
{
    public class EmailService : IEmailService
    {
        private readonly EmailSettings _emailSettings;
        private readonly ILogger<EmailService> _logger;

        public EmailService(IOptions<EmailSettings> emailSettings, ILogger<EmailService> logger)
        {
            _emailSettings = emailSettings.Value;
            _logger = logger;
        }

        public async Task<bool> SendPasswordResetEmailAsync(string email, string username, string resetToken, string resetLink)
        {
            try
            {
                var subject = "Password Reset Request - SDMIS";
                var body = BuildPasswordResetEmailBody(username, email, resetLink);

                return await SendEmailAsync(email, subject, body);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error sending password reset email to {email}");
                return false;
            }
        }

        public async Task<bool> SendWelcomeEmailAsync(string email, string username, string appLink)
        {
            try
            {
                var subject = "Welcome to SDMIS";
                var body = BuildWelcomeEmailBody(username, email, appLink);

                return await SendEmailAsync(email, subject, body);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error sending welcome email to {email}");
                return false;
            }
        }

        public async Task<bool> SendEmailAsync(string toEmail, string subject, string body)
        {
            try
            {
                using (var client = new SmtpClient(_emailSettings.SmtpServer, _emailSettings.SmtpPort))
                {
                    client.EnableSsl = _emailSettings.EnableSSL;
                    client.Timeout = _emailSettings.TimeoutMilliseconds;

                    if (!string.IsNullOrEmpty(_emailSettings.SmtpUsername))
                    {
                        client.Credentials = new NetworkCredential(
                            _emailSettings.SmtpUsername,
                            _emailSettings.SmtpPassword
                        );
                    }

                    using (var message = new MailMessage())
                    {
                        message.From = new MailAddress(_emailSettings.SenderEmail, _emailSettings.SenderName);
                        message.To.Add(new MailAddress(toEmail));
                        message.Subject = subject;
                        message.Body = body;
                        message.IsBodyHtml = true;

                        await client.SendMailAsync(message);

                        _logger.LogInformation($"Email sent successfully to {toEmail}");
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to send email to {toEmail}");
                return false;
            }
        }

        private string BuildPasswordResetEmailBody(string username, string email, string resetLink)
        {
            return $@"
                <!DOCTYPE html>
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                        .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                        .header {{ background-color: #007bff; color: white; padding: 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                        .content {{ background-color: #f9f9f9; padding: 20px; border: 1px solid #ddd; border-radius: 0 0 5px 5px; }}
                        .button {{ background-color: #007bff; color: white; padding: 12px 30px; text-decoration: none; border-radius: 5px; display: inline-block; margin: 20px 0; }}
                        .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #666; }}
                        .warning {{ background-color: #fff3cd; padding: 10px; border-radius: 5px; margin: 10px 0; }}
                    </style>
                </head>
                <body>
                    <div class=""container"">
                        <div class=""header"">
                            <h1>Password Reset Request</h1>
                        </div>
                        <div class=""content"">
                            <p>Hello <strong>{username}</strong>,</p>
                            
                            <p>We received a request to reset the password for your SDMIS account associated with this email address ({email}).</p>
                            
                            <p>To reset your password, click the button below:</p>
                            
                            <a href=""{resetLink}"" class=""button"">Reset Password</a>
                            
                            <p>Or copy and paste this link in your browser:</p>
                            <p><small>{resetLink}</small></p>
                            
                            <div class=""warning"">
                                <strong>?? Security Notice:</strong> This link will expire in 24 hours. If you didn't request a password reset, please ignore this email or contact support immediately.
                            </div>
                            
                            <p>Best regards,<br>
                            The SDMIS Team</p>
                        </div>
                        <div class=""footer"">
                            <p>This is an automated email. Please do not reply to this message.</p>
                            <p>&copy; 2025 SDMIS. All rights reserved.</p>
                        </div>
                    </div>
                </body>
                </html>";
        }

        private string BuildWelcomeEmailBody(string username, string email, string appLink)
        {
            return $@"
                <!DOCTYPE html>
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                        .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                        .header {{ background-color: #28a745; color: white; padding: 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                        .content {{ background-color: #f9f9f9; padding: 20px; border: 1px solid #ddd; border-radius: 0 0 5px 5px; }}
                        .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #666; }}
                        ul {{ margin: 15px 0; }}
                        li {{ margin: 10px 0; }}
                    </style>
                </head>
                <body>
                    <div class=""container"">
                        <div class=""header"">
                            <h1>Welcome to SDMIS!</h1>
                        </div>
                        <div class=""content"">
                            <p>Hello <strong>{username}</strong>,</p>
                            
                            <p>Your account has been successfully created. You can now log in using your credentials:</p>
                            
                            <ul>
                                <li><strong>Username:</strong> {username}</li>
                                <li><strong>Password:</strong> {email}</li>
                            </ul>
                            
                            <p>To get started:</p>
                            <ul>
                                <li style=""list-style-type: none;"">Log in to your account at {appLink}</li>
                            </ol>
                            
                            <p>If you have any questions or need assistance, please don't hesitate to contact our support team.</p>
                            
                            <p>Best regards,<br>
                            The SDMIS Team</p>
                        </div>
                        <div class=""footer"">
                            <p>This is an automated email. Please do not reply to this message.</p>
                            <p>&copy; 2025 SDMIS. All rights reserved.</p>
                        </div>
                    </div>
                </body>
                </html>";
        }
    }
}
