using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblMstSurveyConfiguration
    : IEntityTypeConfiguration<utblMstSurvey>
    {
        public void Configure(EntityTypeBuilder<utblMstSurvey> entity)
        {
            entity.ToTable("utblMstSurveys", "dbo");

            entity.HasKey(x => x.SurveyID);

            entity.Property(x => x.SurveyID)
                .ValueGeneratedOnAdd();

            entity.Property(x => x.SurveyName)
                .HasMaxLength(255)
                .IsUnicode(false)
                .IsRequired();

            entity.Property(x => x.Period)
                .HasMaxLength(20)
                .IsUnicode(false)
                .IsRequired();

            entity.Property(x => x.Status)
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.TransDate)
                .HasColumnType("datetime2(7)")
                .HasDefaultValueSql("SYSUTCDATETIME()")
                .IsRequired();

            entity.Property(x => x.LastUpdatedBy)
                .HasMaxLength(450);

            entity.HasOne(x => x.LastUpdatedByUser)
                .WithMany()
                .HasForeignKey(x => x.LastUpdatedBy)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
