namespace ATOGRegistration.Application.DTOs
{
    /// <summary>Outcome of <c>IFileSecurityScanner.ScanAsync</c>.</summary>
    public class FileScanResultDto
    {
        public bool IsSafe { get; set; }

        /// <summary>Why the file was refused, worded for the user (null when safe).</summary>
        public string? Reason { get; set; }

        /// <summary>Type found from the content: pdf | png | jpeg | gif | ole | zip.</summary>
        public string? DetectedType { get; set; }

        /// <summary>SHA-256 of the content (hex), for the security log.</summary>
        public string Sha256 { get; set; } = string.Empty;

        /// <summary>Antivirus result when an engine is configured (e.g. "ClamAV: OK").</summary>
        public string? AntivirusResult { get; set; }

        public static FileScanResultDto Safe(string sha256, string? detectedType, string? antivirus = null) =>
            new() { IsSafe = true, Sha256 = sha256, DetectedType = detectedType, AntivirusResult = antivirus };

        public static FileScanResultDto Unsafe(string reason, string sha256, string? detectedType = null, string? antivirus = null) =>
            new() { IsSafe = false, Reason = reason, Sha256 = sha256, DetectedType = detectedType, AntivirusResult = antivirus };
    }
}
