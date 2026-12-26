using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.DynamicDashboard.Data.Entities;
using System.Text.Json;

namespace ATOGRegistration.DynamicDashboard.Data.Configurations
{
    internal class DataProviderConfiguration : IEntityTypeConfiguration<DataProvider>
    {
        public void Configure(EntityTypeBuilder<DataProvider> builder)
        {
            builder.ToTable("DataProviders", "dashboard", table =>
            {
                table.HasCheckConstraint(
                    "CK_DataProviders_SupportedFilters_IsJson",
                    "ISJSON([SupportedFilters]) = 1");
            });

            builder.HasKey(x => x.DataProviderID);

            builder.Property(x => x.DataProviderKey)
                .HasMaxLength(100)
                .IsRequired();

            builder.HasAlternateKey(x => x.DataProviderKey)
                .HasName("UQ_DataProviders_DataProviderKey");

            builder.Property(x => x.Name)
                .HasMaxLength(200)
                .IsRequired();

            builder.Property(x => x.Description)
                .HasMaxLength(1000);

            builder.Property(x => x.DataSource)
                .HasMaxLength(500)
                .IsRequired();

            builder.HasIndex(x => x.DataSource)
                .IsUnique()
                .HasDatabaseName("UQ_DataProviders_DataSource");

            builder.Property(x => x.IsActive)
                .HasDefaultValue(true);

            builder.Property(x => x.TransDate)
                .HasColumnType("datetime2(7)")
                .HasDefaultValueSql("GETUTCDATE()");

            builder.Property(x => x.LastUpdatedBy)
                .HasMaxLength(450);

            var supportedFilters = builder.Property(x => x.SupportedFilters);

            supportedFilters
                .HasColumnType("nvarchar(max)")
                .HasDefaultValueSql("(N'[]')")
                .HasConversion(
                    value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
                    value => JsonSerializer.Deserialize<List<string>>(
                        value, (JsonSerializerOptions?)null) ?? new List<string>());

            supportedFilters.Metadata.SetValueComparer(
                new ValueComparer<List<string>>(
                    (a, b) => a != null && b != null
                        ? a.SequenceEqual(b)
                        : a == b,

                    value => value == null
                        ? 0
                        : value.Aggregate(
                            0,
                            (hash, item) => HashCode.Combine(hash, item.GetHashCode())),

                    value => value == null
                        ? new List<string>()
                        : value.ToList()));
        }
    }
}
