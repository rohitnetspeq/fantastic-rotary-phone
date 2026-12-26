namespace ATOGRegistration.Infrastructure.Services.Security
{
    /// <summary>Settings of the upload scanner (appsettings section "FileSecurity").</summary>
    public class FileSecurityOptions
    {
        public const string SectionName = "FileSecurity";

        public long MaxFileBytes { get; set; } = 10 * 1024 * 1024;

        /// <summary>Extensions that may be uploaded at all (each must also match its content).</summary>
        public string[] AllowedExtensions { get; set; } = { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".pdf", ".doc", ".docx", ".xls", ".xlsx" };

        /// <summary>Refuse PDFs with JavaScript, launch actions, embedded files or rich media.</summary>
        public bool BlockPdfActiveContent { get; set; } = true;

        /// <summary>Refuse Office files with macros, ActiveX, embedded executables, DDE or remote templates.</summary>
        public bool BlockOfficeActiveContent { get; set; } = true;

        /// <summary>Images larger than this many pixels are refused (decompression bombs).</summary>
        public long MaxImagePixels { get; set; } = 100_000_000;

        /// <summary>Limits for Office (zip) files and compressed PDF streams.</summary>
        public int MaxArchiveEntries { get; set; } = 2000;
        public long MaxUncompressedBytes { get; set; } = 200L * 1024 * 1024;
        public double MaxCompressionRatio { get; set; } = 200;

        public ClamAvOptions ClamAv { get; set; } = new();
    }

    /// <summary>Optional antivirus scan through a clamd daemon (TCP, INSTREAM).</summary>
    public class ClamAvOptions
    {
        public bool Enabled { get; set; }
        public string Host { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 3310;
        public int TimeoutSeconds { get; set; } = 30;

        /// <summary>When clamd cannot be reached: true refuses the upload, false logs a warning and accepts it.</summary>
        public bool FailClosed { get; set; } = true;
    }
}
