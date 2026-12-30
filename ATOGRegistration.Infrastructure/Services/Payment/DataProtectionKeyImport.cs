using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Infrastructure.Data;
using System.Xml.Linq;

namespace ATOGRegistration.Infrastructure.Services.Payment
{
    /// <summary>
    /// The Data Protection key store ("Payment:KeysStore": Database | FileSystem) and, with the database store, a copy of
    /// the keys this machine kept in its key folder before (key-*.xml), so the gateway secrets they encrypted stay
    /// readable everywhere. Keys already in the database are left as they are; run before the first request.
    /// </summary>
    public static class DataProtectionKeyImport
    {
        public static bool UsesFileSystem(IConfiguration configuration) =>
            string.Equals(configuration["Payment:KeysStore"], "FileSystem", StringComparison.OrdinalIgnoreCase);

        public static string KeysPath(IConfiguration configuration)
        {
            var path = configuration["Payment:KeysPath"];
            return string.IsNullOrWhiteSpace(path) ? Path.Combine(AppContext.BaseDirectory, "App_Data", "keys") : path;
        }

        public static async Task ImportAsync(IServiceProvider services, IConfiguration configuration, CancellationToken cancellationToken = default)
        {
            if (UsesFileSystem(configuration))
                return;
            var folder = new DirectoryInfo(KeysPath(configuration));
            if (!folder.Exists)
                return;

            using var scope = services.CreateScope();
            var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DataProtectionKeyImport));
            try
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var known = (await db.DataProtectionKeys.AsNoTracking().Select(k => k.FriendlyName).ToListAsync(cancellationToken))
                    .Where(n => n != null)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                var added = 0;
                foreach (var file in folder.GetFiles("*.xml"))
                {
                    var name = Path.GetFileNameWithoutExtension(file.Name);
                    if (known.Contains(name))
                        continue;
                    var xml = XElement.Load(file.FullName);
                    db.DataProtectionKeys.Add(new DataProtectionKey { FriendlyName = name, Xml = xml.ToString(SaveOptions.DisableFormatting) });
                    added++;
                }
                if (added > 0)
                {
                    await db.SaveChangesAsync(cancellationToken);
                    logger.LogInformation("Copied {Count} Data Protection key(s) from {Folder} to the database.", added, folder.FullName);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // E.g. the migration adding utblDataProtectionKeys is not applied yet: secrets fail with a clear message
                logger.LogWarning(ex, "The Data Protection keys in {Folder} could not be copied to the database.", folder.FullName);
            }
        }
    }
}
