using ATOGRegistration.Application.DTOs;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Checks an uploaded file before it is written to disk: name, type allow-list, real content type (file
    /// signature), size, hidden scripts and polyglots, active PDF content, Office macros/ActiveX/remote templates,
    /// archive bombs and, when configured, an antivirus scan (ClamAV). Used by <see cref="IFileStorageService"/> for
    /// every upload; call it yourself only for files you store some other way.
    /// </summary>
    public interface IFileSecurityScanner
    {
        Task<FileScanResultDto> ScanAsync(byte[] content, string fileName, CancellationToken cancellationToken = default);
    }
}
