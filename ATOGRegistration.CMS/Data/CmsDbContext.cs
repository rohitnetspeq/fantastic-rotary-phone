using Microsoft.EntityFrameworkCore;
using ATOGRegistration.CMS.Models;

namespace ATOGRegistration.CMS.Data
{
    public class CmsDbContext : DbContext
    {
        public CmsDbContext(DbContextOptions<CmsDbContext> options) : base(options)
        {
        }

        public DbSet<WebsitePolicy> WebsitePolicies => Set<WebsitePolicy>();
        public DbSet<LandingSection> LandingSections => Set<LandingSection>();
        public DbSet<LandingSectionRevision> LandingSectionRevisions => Set<LandingSectionRevision>();
        public DbSet<LandingDetailPageRevision> LandingDetailPageRevisions => Set<LandingDetailPageRevision>();
        public DbSet<LandingAsset> LandingAssets => Set<LandingAsset>();
        public DbSet<LandingRevisionAsset> LandingRevisionAssets => Set<LandingRevisionAsset>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.HasDefaultSchema("dbo");
            builder.ApplyConfigurationsFromAssembly(typeof(CmsDbContext).Assembly);
        }
    }
}
