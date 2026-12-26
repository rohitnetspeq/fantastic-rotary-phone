using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Licensing.Models.Entities;
using ATOGRegistration.Licensing.Models.Enums;

namespace ATOGRegistration.Licensing.Data
{
    /// <summary>Licensing tables (utblLic*) in the host's database.</summary>
    public class LicensingDbContext : DbContext
    {
        public LicensingDbContext(DbContextOptions<LicensingDbContext> options) : base(options)
        {
        }

        public DbSet<utblLicSettings> utblLicSettings { get; set; } = null!;
        public DbSet<utblLicLicence> utblLicLicences { get; set; } = null!;
        public DbSet<utblLicSequence> utblLicSequences { get; set; } = null!;
        public DbSet<utblLicTemplate> utblLicTemplates { get; set; } = null!;
        public DbSet<utblLicDocumentType> utblLicDocumentTypes { get; set; } = null!;
        public DbSet<utblLicDocument> utblLicDocuments { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ApplyConfigurationsFromAssembly(typeof(LicensingDbContext).Assembly);
        }
    }

    public class utblLicSettingsConfiguration : IEntityTypeConfiguration<utblLicSettings>
    {
        public void Configure(EntityTypeBuilder<utblLicSettings> entity)
        {
            entity.ToTable("utblLicSettings");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.NumberPattern).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ReminderDays).HasMaxLength(100);
            entity.Property(x => x.RenewalMode).HasDefaultValue(LicenceRenewalMode.SameForm);
            entity.Property(x => x.RenewalFormId).HasMaxLength(64);
            entity.Property(x => x.RenewalFeePurpose).HasMaxLength(50);
            entity.Property(x => x.IssueFeePurpose).HasMaxLength(50);
            entity.Property(x => x.RenewalEditableFields).HasMaxLength(2000);
            entity.Property(x => x.AmendmentFields).HasMaxLength(2000);
            entity.Property(x => x.AmendmentTypeField).HasMaxLength(100);
            entity.Property(x => x.ExistingNumberField).HasMaxLength(100);
            entity.Property(x => x.RenewalNumbering).HasDefaultValue(LicenceNumbering.New);
            entity.Property(x => x.EarlierNumbering).HasDefaultValue(LicenceNumbering.Keep);
            entity.Property(x => x.MigratedNumbering).HasDefaultValue(LicenceNumbering.Keep);
            entity.Property(x => x.ReformatPattern).HasMaxLength(100);
            entity.Property(x => x.OldSerialPattern).HasMaxLength(200);
            entity.Property(x => x.DocumentView).HasMaxLength(300);
            entity.Property(x => x.DocumentPageSize).HasMaxLength(10);
            entity.Property(x => x.DocumentLabel).HasMaxLength(100);
            entity.Property(x => x.ApplicantCanDownload).HasDefaultValue(true).HasSentinel(true); // an unticked box is saved, not the default
            entity.Property(x => x.IssueActionKey).HasMaxLength(100);
            entity.Property(x => x.TemplateCode).HasMaxLength(50);
            entity.Property(x => x.ValidFromField).HasMaxLength(100);
            entity.Property(x => x.ValidToField).HasMaxLength(100);
            entity.Property(x => x.DurationField).HasMaxLength(100);
            entity.Property(x => x.ValidityRulesJson).HasMaxLength(4000);
            entity.Property(x => x.ExtensionFields).HasMaxLength(2000);
            entity.Property(x => x.ExtensionToField).HasMaxLength(100);
            entity.Property(x => x.ExtensionDaysField).HasMaxLength(100);
            entity.Property(x => x.ExtensionMaxField).HasMaxLength(100);
            entity.Property(x => x.ExtensionRulesJson).HasMaxLength(4000);
            entity.Property(x => x.CreatedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.LastModifiedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.HasIndex(x => x.ServiceCode).IsUnique();
        }
    }

    public class utblLicLicenceConfiguration : IEntityTypeConfiguration<utblLicLicence>
    {
        public void Configure(EntityTypeBuilder<utblLicLicence> entity)
        {
            entity.ToTable("utblLicLicences");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.SubjectId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.SubjectNumber).HasMaxLength(100);
            entity.Property(x => x.LicenceNumber).HasMaxLength(100).IsRequired();
            entity.Property(x => x.HolderUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.IssuedById).HasMaxLength(450);
            entity.Property(x => x.ValidFrom).HasColumnType("date");
            entity.Property(x => x.ValidTo).HasColumnType("date");
            entity.Property(x => x.RevokedReason).HasMaxLength(500);
            entity.Property(x => x.RenewalSubjectId).HasMaxLength(450);
            entity.Property(x => x.AmendmentSubjectId).HasMaxLength(450);
            entity.Property(x => x.Version).HasDefaultValue(1);
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.TemplateCode).HasMaxLength(50);
            entity.Property(x => x.DocumentView).HasMaxLength(300);
            entity.Property(x => x.EarlierNumber).HasMaxLength(100);
            entity.Property(x => x.HolderName).HasMaxLength(200);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => x.SubjectId).IsUnique();
            entity.HasIndex(x => x.EarlierNumber);
            // A number is shared by the versions of one licence (renewals keeping it, change requests)
            entity.HasIndex(x => new { x.LicenceNumber, x.Version }).IsUnique();
            entity.HasIndex(x => x.AmendmentSubjectId);
            entity.HasIndex(x => x.HolderUserId);
            entity.HasIndex(x => x.RenewalSubjectId);
            entity.HasIndex(x => new { x.Status, x.ValidTo });
        }
    }

    public class utblLicSequenceConfiguration : IEntityTypeConfiguration<utblLicSequence>
    {
        public void Configure(EntityTypeBuilder<utblLicSequence> entity)
        {
            entity.ToTable("utblLicSequences");
            entity.HasKey(x => new { x.ServiceCode, x.Period });
            // A service's code, or "service#document" for a document's own numbers
            entity.Property(x => x.ServiceCode).HasMaxLength(110);
            entity.Property(x => x.Period).HasMaxLength(20);
            // Two officers issuing at once: the second save fails and takes the next number
            entity.Property(x => x.LastValue).IsConcurrencyToken();
        }
    }

    public class utblLicTemplateConfiguration : IEntityTypeConfiguration<utblLicTemplate>
    {
        public void Configure(EntityTypeBuilder<utblLicTemplate> entity)
        {
            entity.ToTable("utblLicTemplates");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Body).IsRequired();
            entity.Property(x => x.PageSize).HasMaxLength(10);
            entity.Property(x => x.CreatedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.LastModifiedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.HasIndex(x => x.Code).IsUnique();
        }
    }

    public class utblLicDocumentTypeConfiguration : IEntityTypeConfiguration<utblLicDocumentType>
    {
        public void Configure(EntityTypeBuilder<utblLicDocumentType> entity)
        {
            entity.ToTable("utblLicDocumentTypes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Key).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.IssueFeePurpose).HasMaxLength(50);
            entity.Property(x => x.IssueActionKey).HasMaxLength(100);
            entity.Property(x => x.ConditionJson).HasMaxLength(2000);
            entity.Property(x => x.NumberPattern).HasMaxLength(100);
            entity.Property(x => x.TemplateCode).HasMaxLength(50);
            entity.Property(x => x.DocumentView).HasMaxLength(300);
            entity.Property(x => x.PageSize).HasMaxLength(10);
            entity.Property(x => x.DownloadLabel).HasMaxLength(100);
            entity.Property(x => x.ValidFromField).HasMaxLength(100);
            entity.Property(x => x.ValidToField).HasMaxLength(100);
            entity.Property(x => x.DurationField).HasMaxLength(100);
            entity.Property(x => x.ValidityRulesJson).HasMaxLength(4000);
            entity.Property(x => x.ApplicantCanDownload).HasDefaultValue(true).HasSentinel(true); // an unticked box is saved, not the default
            entity.Property(x => x.CreatedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.LastModifiedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.HasIndex(x => new { x.ServiceCode, x.Key }).IsUnique();
        }
    }

    public class utblLicDocumentConfiguration : IEntityTypeConfiguration<utblLicDocument>
    {
        public void Configure(EntityTypeBuilder<utblLicDocument> entity)
        {
            entity.ToTable("utblLicDocuments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.DocumentKey).HasMaxLength(50).IsRequired();
            entity.Property(x => x.SubjectId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.SubjectNumber).HasMaxLength(100);
            entity.Property(x => x.HolderUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.Number).HasMaxLength(100);
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.TemplateCode).HasMaxLength(50);
            entity.Property(x => x.DocumentView).HasMaxLength(300);
            entity.Property(x => x.IssuedById).HasMaxLength(450);
            entity.Property(x => x.ValidFrom).HasColumnType("date");
            entity.Property(x => x.ValidTo).HasColumnType("date");
            entity.Property(x => x.RevokedReason).HasMaxLength(500);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.HasIndex(x => new { x.SubjectId, x.DocumentKey }).IsUnique();
            entity.HasIndex(x => x.Number);
            entity.HasIndex(x => x.LicenceId);
        }
    }

    /// <summary>
    /// Used only by "dotnet ef" so migrations can be generated without starting a host app. To apply migrations from
    /// the CLI, pass the target: dotnet ef database update --project ATOGRegistration.Licensing --startup-project ATOGRegistration.Api
    /// --context LicensingDbContext --connection "..."
    /// </summary>
    public class LicensingDbContextDesignTimeFactory : IDesignTimeDbContextFactory<LicensingDbContext>
    {
        public LicensingDbContext CreateDbContext(string[] args)
        {
            var connectionString = Environment.GetEnvironmentVariable("LICENSING_DESIGNTIME_CONNECTION")
                ?? "Server=.;Database=LicensingDesignTime;Trusted_Connection=True;TrustServerCertificate=True";
            return new LicensingDbContext(new DbContextOptionsBuilder<LicensingDbContext>().UseSqlServer(connectionString).Options);
        }
    }
}
