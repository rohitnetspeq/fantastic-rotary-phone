using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblMstPensionSchemeConfiguration
    : IEntityTypeConfiguration<utblMstPensionScheme>
    {
        public void Configure(EntityTypeBuilder<utblMstPensionScheme> builder)
        {
            builder.ToTable("utblMstPensionSchemes");

            builder.HasKey(x => x.PensionSchemeID);

            builder.Property(x => x.PensionSchemeID)
                .ValueGeneratedOnAdd();

            builder.Property(x => x.Name)
                .HasMaxLength(255)
                .IsUnicode(false)
                .IsRequired();

            builder.Property(x => x.TransDate)
                .HasDefaultValueSql("sysutcdatetime()")
                .IsRequired();

            builder.Property(x => x.LastUpdatedBy)
                .HasMaxLength(450);

            builder.Property(x => x.IsActive)
                .HasDefaultValue(true)
                .IsRequired();

        }
    }
}
