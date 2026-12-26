using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ATOGRegistration.CMS.Data
{
    public class CmsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<CmsDbContext>
    {
        public CmsDbContext CreateDbContext(string[] args)
        {
            var connectionString = Environment.GetEnvironmentVariable("CMS_DESIGNTIME_CONNECTION")
                ?? "Server=.;Database=ATOGRegistrationDevDB;Trusted_Connection=True;TrustServerCertificate=True";
            var options = new DbContextOptionsBuilder<CmsDbContext>();
            DependencyInjection.ConfigureDatabase(options, connectionString);
            return new CmsDbContext(options.Options);
        }
    }
}
