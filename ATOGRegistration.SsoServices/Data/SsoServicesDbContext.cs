using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.SsoServices.Models;

namespace ATOGRegistration.SsoServices.Data
{
    /// <summary>Maps only the utblSso* tables, in the host application's database (dbo).</summary>
    public class SsoServicesDbContext : DbContext
    {
        public SsoServicesDbContext(DbContextOptions<SsoServicesDbContext> options)
            : base(options)
        {
        }

        public DbSet<utblSsoNotification> utblSsoNotifications { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ApplyConfigurationsFromAssembly(typeof(SsoServicesDbContext).Assembly);
        }
    }

    public class utblSsoNotificationConfiguration : IEntityTypeConfiguration<utblSsoNotification>
    {
        public void Configure(EntityTypeBuilder<utblSsoNotification> entity)
        {
            entity.ToTable("utblSsoNotifications");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.IdempotencyKey).HasMaxLength(200).IsRequired();
            entity.Property(x => x.CitizenId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Message).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(100);
            entity.Property(x => x.ClientName).HasMaxLength(200);
            entity.Property(x => x.ApplicationReferenceNumber).HasMaxLength(100);
            entity.Property(x => x.Category).HasMaxLength(100);
            entity.Property(x => x.NotificationType).HasMaxLength(100);
            entity.Property(x => x.RedirectLink).HasMaxLength(1000);
            entity.Property(x => x.DeepLink).HasMaxLength(1000);
            entity.Property(x => x.State).HasConversion<byte>();
            entity.Property(x => x.LastError).HasMaxLength(2000);
            entity.Property(x => x.SsoNotificationId).HasMaxLength(100);
            entity.Property(x => x.CorrelationId).HasMaxLength(64).IsRequired();

            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.HasIndex(x => new { x.State, x.NextAttemptOn });
        }
    }

    /// <summary>
    /// Used only by "dotnet ef" so migrations can be generated without starting a host app. To apply migrations from the
    /// CLI, pass the target: dotnet ef database update --project ATOGRegistration.SsoServices --startup-project ATOGRegistration.Api
    /// --context SsoServicesDbContext --connection "..." (or run Data/Scripts/SsoServices.sql).
    /// </summary>
    public class SsoServicesDbContextDesignTimeFactory : IDesignTimeDbContextFactory<SsoServicesDbContext>
    {
        public SsoServicesDbContext CreateDbContext(string[] args)
        {
            var connectionString = Environment.GetEnvironmentVariable("SSOSERVICES_DESIGNTIME_CONNECTION")
                ?? "Server=.;Database=SsoServicesDesignTime;Trusted_Connection=True;TrustServerCertificate=True";

            return new SsoServicesDbContext(new DbContextOptionsBuilder<SsoServicesDbContext>().UseSqlServer(connectionString).Options);
        }
    }
}
