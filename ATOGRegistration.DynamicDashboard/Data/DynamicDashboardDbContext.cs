using Microsoft.EntityFrameworkCore;
using ATOGRegistration.DynamicDashboard.Data.Entities;

namespace ATOGRegistration.DynamicDashboard.Data
{
    internal class DynamicDashboardDbContext : DbContext
    {
        public DynamicDashboardDbContext(DbContextOptions options) : base(options)
        {
        }
        internal DbSet<Dashboard> Dashboards => Set<Dashboard>();
        internal DbSet<DashboardRole> Roles => Set<DashboardRole>();
        internal DbSet<Widget> Widgets => Set<Widget>();
        internal DbSet<DashboardWidget> WidgetInstances => Set<DashboardWidget>();
        internal DbSet<DashboardWidgetPlacement> WidgetPlacements => Set<DashboardWidgetPlacement>();
        internal DbSet<DataProvider> DataProviders => Set<DataProvider>();

        // Reports
        internal DbSet<ReportDefinition> Reports => Set<ReportDefinition>();
        internal DbSet<ReportAccess> ReportAccesses => Set<ReportAccess>();

        internal DbSet<DatasetDefinition> Datasets => Set<DatasetDefinition>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.ApplyConfigurationsFromAssembly(typeof(DynamicDashboardDbContext).Assembly);

            modelBuilder.Entity<DatasetDefinition>(entity =>
            {
                entity.HasIndex(x => x.DatasetKey).IsUnique();
            });
        }
    }
}
