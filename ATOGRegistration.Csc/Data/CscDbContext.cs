using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Csc.Models;

namespace ATOGRegistration.Csc.Data
{
    /// <summary>Maps only the utblCsc* tables, in the host application's database (dbo).</summary>
    public class CscDbContext : DbContext
    {
        public CscDbContext(DbContextOptions<CscDbContext> options)
            : base(options)
        {
        }

        public DbSet<utblCscPayment> utblCscPayments { get; set; } = null!;
        public DbSet<utblCscPaymentLog> utblCscPaymentLogs { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ApplyConfigurationsFromAssembly(typeof(CscDbContext).Assembly);
        }
    }

    public class utblCscPaymentConfiguration : IEntityTypeConfiguration<utblCscPayment>
    {
        public void Configure(EntityTypeBuilder<utblCscPayment> entity)
        {
            entity.ToTable("utblCscPayments");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.MerchantTxn).HasMaxLength(50).IsRequired();
            entity.Property(x => x.SubjectId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.SubjectNumber).HasMaxLength(100);
            entity.Property(x => x.ServiceCode).HasMaxLength(100);
            entity.Property(x => x.VleUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CscId).HasMaxLength(50).IsRequired();
            entity.Property(x => x.VleName).HasMaxLength(200);
            entity.Property(x => x.Kind).HasConversion<byte>();
            entity.Property(x => x.Amount).HasColumnType("decimal(18,2)");
            entity.Property(x => x.Status).HasConversion<byte>();
            entity.Property(x => x.CscTxn).HasMaxLength(100);
            entity.Property(x => x.StatusMessage).HasMaxLength(500);
            entity.Property(x => x.ContinueUrl).HasMaxLength(500);

            entity.HasIndex(x => x.MerchantTxn).IsUnique();
            entity.HasIndex(x => new { x.SubjectId, x.VleUserId, x.Status });
            entity.HasIndex(x => new { x.Status, x.CreatedOn });
        }
    }

    public class utblCscPaymentLogConfiguration : IEntityTypeConfiguration<utblCscPaymentLog>
    {
        public void Configure(EntityTypeBuilder<utblCscPaymentLog> entity)
        {
            entity.ToTable("utblCscPaymentLogs");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.MerchantTxn).HasMaxLength(50);
            entity.Property(x => x.Source).HasConversion<byte>();
            entity.Property(x => x.TxnStatus).HasMaxLength(20);
            entity.Property(x => x.StatusMessage).HasMaxLength(500);
            entity.Property(x => x.CscTxn).HasMaxLength(100);
            entity.Property(x => x.CscId).HasMaxLength(50);
            entity.Property(x => x.TxnAmount).HasMaxLength(30);
            entity.Property(x => x.Problem).HasMaxLength(500);

            entity.HasIndex(x => x.PaymentId);
            entity.HasIndex(x => x.MerchantTxn);
        }
    }

    /// <summary>
    /// Used only by "dotnet ef". To apply migrations from the CLI: dotnet ef database update --project ATOGRegistration.Csc
    /// --startup-project ATOGRegistration.Api --context CscDbContext --connection "..." (or run Data/Scripts/…_CscPayments.sql).
    /// </summary>
    public class CscDbContextDesignTimeFactory : IDesignTimeDbContextFactory<CscDbContext>
    {
        public CscDbContext CreateDbContext(string[] args)
        {
            var connectionString = Environment.GetEnvironmentVariable("CSC_DESIGNTIME_CONNECTION")
                ?? "Server=.;Database=CscDesignTime;Trusted_Connection=True;TrustServerCertificate=True";

            return new CscDbContext(new DbContextOptionsBuilder<CscDbContext>().UseSqlServer(connectionString).Options);
        }
    }
}
