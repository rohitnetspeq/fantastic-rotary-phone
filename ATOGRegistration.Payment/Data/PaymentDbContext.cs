using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Payment.Models.Entities;

namespace ATOGRegistration.Payment.Data
{
    /// <summary>Maps only the utblPay* tables, in the host application's database (dbo).</summary>
    public class PaymentDbContext : DbContext
    {
        public PaymentDbContext(DbContextOptions<PaymentDbContext> options)
            : base(options)
        {
        }

        public DbSet<utblPayMerchant> utblPayMerchants { get; set; } = null!;
        public DbSet<utblPayMerchantService> utblPayMerchantServices { get; set; } = null!;
        public DbSet<utblPayServiceSettings> utblPayServiceSettings { get; set; } = null!;
        public DbSet<utblPayFeeRule> utblPayFeeRules { get; set; } = null!;
        public DbSet<utblPayCollectPoint> utblPayCollectPoints { get; set; } = null!;
        public DbSet<utblPayTransaction> utblPayTransactions { get; set; } = null!;
        public DbSet<utblPayCallbackLog> utblPayCallbackLogs { get; set; } = null!;
        public DbSet<utblPayChallan> utblPayChallans { get; set; } = null!;
        public DbSet<utblPayFeeWaiver> utblPayFeeWaivers { get; set; } = null!;
        public DbSet<utblPayFeeAssessment> utblPayFeeAssessments { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ApplyConfigurationsFromAssembly(typeof(PaymentDbContext).Assembly);
        }
    }

    public class utblPayMerchantConfiguration : IEntityTypeConfiguration<utblPayMerchant>
    {
        public void Configure(EntityTypeBuilder<utblPayMerchant> entity)
        {
            entity.ToTable("utblPayMerchants");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.MerchantKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ClientId).HasMaxLength(100);
            entity.Property(x => x.SecretProtected).IsRequired();
            entity.Property(x => x.SigningKeyId).HasMaxLength(100);
            entity.Property(x => x.EncryptionKeyId).HasMaxLength(100);
            entity.Property(x => x.ItemCode).HasMaxLength(50);
            entity.Property(x => x.DefaultEmail).HasMaxLength(200);
            entity.Property(x => x.DefaultPhone).HasMaxLength(20);
            entity.Property(x => x.ApiUrl).HasMaxLength(500);
            entity.Property(x => x.PaymentPageUrl).HasMaxLength(500);
            entity.Property(x => x.StatusApiUrl).HasMaxLength(500);
            entity.Property(x => x.ReturnBaseUrl).HasMaxLength(500);
            entity.Property(x => x.WebhookBaseUrl).HasMaxLength(500);
            entity.Property(x => x.CreatedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.LastModifiedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => x.ServiceCode).IsUnique();
            entity.HasMany(x => x.Services).WithOne(x => x.Merchant).HasForeignKey(x => x.MerchantId).OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class utblPayServiceSettingsConfiguration : IEntityTypeConfiguration<utblPayServiceSettings>
    {
        public void Configure(EntityTypeBuilder<utblPayServiceSettings> entity)
        {
            entity.ToTable("utblPayServiceSettings");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.PayerNameField).HasMaxLength(200);
            entity.Property(x => x.PayerEmailField).HasMaxLength(200);
            entity.Property(x => x.PayerPhoneField).HasMaxLength(200);
            entity.Property(x => x.LastModifiedById).HasMaxLength(450);
            entity.HasIndex(x => x.ServiceCode).IsUnique();
        }
    }

    public class utblPayMerchantServiceConfiguration : IEntityTypeConfiguration<utblPayMerchantService>
    {
        public void Configure(EntityTypeBuilder<utblPayMerchantService> entity)
        {
            entity.ToTable("utblPayMerchantServices");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.HasIndex(x => x.ServiceCode).IsUnique();
        }
    }

    public class utblPayFeeRuleConfiguration : IEntityTypeConfiguration<utblPayFeeRule>
    {
        public void Configure(EntityTypeBuilder<utblPayFeeRule> entity)
        {
            entity.ToTable("utblPayFeeRules");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Purpose).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Label).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.MinAmount).HasPrecision(18, 2);
            entity.Property(x => x.MaxAmount).HasPrecision(18, 2);
            entity.Property(x => x.FieldPath).HasMaxLength(200);
            entity.Property(x => x.Code).HasMaxLength(50);
            entity.Property(x => x.AppliesWhen).HasMaxLength(2000);
            entity.Property(x => x.Formula).HasMaxLength(4000);
            entity.Property(x => x.RowsPath).HasMaxLength(200);
            entity.Property(x => x.SourceFormId).HasMaxLength(100);
            entity.Property(x => x.AmountFormula).HasMaxLength(2000);
            entity.Property(x => x.MinFormula).HasMaxLength(2000);
            entity.Property(x => x.MaxFormula).HasMaxLength(2000);
            entity.Property(x => x.CreatedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.LastModifiedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => new { x.ServiceCode, x.Purpose, x.DistrictID });
        }
    }

    public class utblPayCollectPointConfiguration : IEntityTypeConfiguration<utblPayCollectPoint>
    {
        public void Configure(EntityTypeBuilder<utblPayCollectPoint> entity)
        {
            entity.ToTable("utblPayCollectPoints");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.StageKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Purpose).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Label).HasMaxLength(200);
            entity.Property(x => x.ChallanDetails).HasMaxLength(2000);
            entity.Property(x => x.ChallanValidDays).HasDefaultValue(15);
            entity.Property(x => x.ChallanEndsOn).HasMaxLength(5);
            entity.Property(x => x.CreatedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.LastModifiedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => new { x.ServiceCode, x.StageKey }).IsUnique();
        }
    }

    public class utblPayFeeWaiverConfiguration : IEntityTypeConfiguration<utblPayFeeWaiver>
    {
        public void Configure(EntityTypeBuilder<utblPayFeeWaiver> entity)
        {
            entity.ToTable("utblPayFeeWaivers");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.SubjectId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.Purpose).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Label).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            entity.Property(x => x.WaivedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.RevokedById).HasMaxLength(450);
            entity.Property(x => x.WaivedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => new { x.SubjectId, x.Purpose });
        }
    }

    public class utblPayFeeAssessmentConfiguration : IEntityTypeConfiguration<utblPayFeeAssessment>
    {
        public void Configure(EntityTypeBuilder<utblPayFeeAssessment> entity)
        {
            entity.ToTable("utblPayFeeAssessments");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.SubjectId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.Purpose).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Total).HasPrecision(18, 2);
            entity.Property(x => x.Remarks).HasMaxLength(1000);
            entity.Property(x => x.StepName).HasMaxLength(200);
            entity.Property(x => x.Source).HasMaxLength(20).IsRequired();
            entity.Property(x => x.AssessedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.AssessedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => new { x.SubjectId, x.Purpose });
        }
    }

    public class utblPayChallanConfiguration : IEntityTypeConfiguration<utblPayChallan>
    {
        public void Configure(EntityTypeBuilder<utblPayChallan> entity)
        {
            entity.ToTable("utblPayChallans");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.ChallanNumber).HasMaxLength(30).IsRequired();
            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.SubjectId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.SubjectNumber).HasMaxLength(100);
            entity.Property(x => x.Title).HasMaxLength(300);
            entity.Property(x => x.Purpose).HasMaxLength(50).IsRequired();
            entity.Property(x => x.StageKey).HasMaxLength(100);
            entity.Property(x => x.PayerUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.PayerName).HasMaxLength(150).IsRequired();
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.BreakdownJson).IsRequired();
            entity.Property(x => x.Details).HasMaxLength(2000);
            entity.Property(x => x.CancelReason).HasMaxLength(200);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => x.ChallanNumber).IsUnique();
            entity.HasIndex(x => new { x.SubjectId, x.Purpose });
        }
    }

    public class utblPayTransactionConfiguration : IEntityTypeConfiguration<utblPayTransaction>
    {
        public void Configure(EntityTypeBuilder<utblPayTransaction> entity)
        {
            entity.ToTable("utblPayTransactions");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.OrderId).HasMaxLength(40).IsRequired();
            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.SubjectId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.SubjectNumber).HasMaxLength(100);
            entity.Property(x => x.Purpose).HasMaxLength(50).IsRequired();
            entity.Property(x => x.PayerUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.PayerName).HasMaxLength(150).IsRequired();
            entity.Property(x => x.PayerEmail).HasMaxLength(256);
            entity.Property(x => x.PayerPhone).HasMaxLength(20);
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.BreakdownJson).IsRequired();
            entity.Property(x => x.GatewayOrderId).HasMaxLength(200);
            entity.Property(x => x.GatewayPaymentId).HasMaxLength(100);
            entity.Property(x => x.BankReference).HasMaxLength(100);
            entity.Property(x => x.PaymentMode).HasMaxLength(50);
            entity.Property(x => x.StatusMessage).HasMaxLength(500);
            entity.Property(x => x.NotifyError).HasMaxLength(1000);
            entity.Property(x => x.ContinueUrl).HasMaxLength(500);
            entity.Property(x => x.StageKey).HasMaxLength(100);
            entity.Property(x => x.OfflineBank).HasMaxLength(200);
            entity.Property(x => x.ChallanNumber).HasMaxLength(30);
            entity.Property(x => x.ReceiptPath).HasMaxLength(500);
            entity.Property(x => x.ReceiptName).HasMaxLength(255);
            entity.Property(x => x.VerifiedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.Property(x => x.RowVersion).IsRowVersion();

            entity.HasOne(x => x.Merchant)
                .WithMany()
                .HasForeignKey(x => x.MerchantId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => x.OrderId).IsUnique();
            entity.Property(x => x.ExternalProvider).HasMaxLength(100);
            entity.HasIndex(x => new { x.SubjectId, x.Purpose });
            entity.HasIndex(x => new { x.Status, x.CreatedOn });
        }
    }

    public class utblPayCallbackLogConfiguration : IEntityTypeConfiguration<utblPayCallbackLog>
    {
        public void Configure(EntityTypeBuilder<utblPayCallbackLog> entity)
        {
            entity.ToTable("utblPayCallbackLogs");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.PayloadJson).IsRequired();
            entity.Property(x => x.Note).HasMaxLength(500);
            entity.Property(x => x.ReceivedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => x.TransactionId);
        }
    }
}
