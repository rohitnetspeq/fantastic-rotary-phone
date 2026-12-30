using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Services.Security;

namespace ATOGRegistration.Infrastructure.Extensions;

public static class FileSecurityExtensions
{
    /// <summary>
    /// Upload scanning used by FileStorageService for every upload (section "FileSecurity"). ClamAV is optional
    /// (FileSecurity:ClamAv:Enabled); register another <see cref="IAntivirusScanner"/> to use a different engine.
    /// </summary>
    public static IServiceCollection AddFileSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<FileSecurityOptions>(configuration.GetSection(FileSecurityOptions.SectionName));
        services.AddSingleton<IAntivirusScanner, ClamAvScanner>();
        services.AddSingleton<IFileSecurityScanner, FileSecurityScanner>();
        return services;
    }
}
