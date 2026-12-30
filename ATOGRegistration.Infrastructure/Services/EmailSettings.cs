namespace ATOGRegistration.Infrastructure.Services
{
    public class EmailSettings
    {
        public string SmtpServer { get; set; } = string.Empty;
        public int SmtpPort { get; set; } = 587;
        public string SenderEmail { get; set; } = string.Empty;
        public string SenderName { get; set; } = "SDMIS System";
        public string SmtpUsername { get; set; } = string.Empty;
        public string SmtpPassword { get; set; } = string.Empty;
        public bool EnableSSL { get; set; } = true;
        public int TimeoutMilliseconds { get; set; } = 30000;
    }
}
