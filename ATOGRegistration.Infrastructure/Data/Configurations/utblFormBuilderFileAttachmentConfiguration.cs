using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    /// <summary>Matches the existing utblFormBuilderFileAttachments table.</summary>
    public class utblFormBuilderFileAttachmentConfiguration : IEntityTypeConfiguration<utblFormBuilderFileAttachment>
    {
        public void Configure(EntityTypeBuilder<utblFormBuilderFileAttachment> builder)
        {
            builder.Property(x => x.FieldName).HasMaxLength(100);
            builder.Property(x => x.OriginalFileName).HasMaxLength(255);
            builder.Property(x => x.StoredFileName).HasMaxLength(255);
            builder.Property(x => x.FilePath).HasMaxLength(500);
            builder.Property(x => x.FileUrl).HasMaxLength(500);
            builder.Property(x => x.ContentType).HasMaxLength(100);
        }
    }
}
