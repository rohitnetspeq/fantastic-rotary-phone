using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.CMS;
using ATOGRegistration.CMS.Data;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class CmsFoundationTests
    {
        [Theory]
        [InlineData(null, "Server=default;Database=Default;")]
        [InlineData("Server=cms;Database=Cms;", "Server=cms;Database=Cms;")]
        public void Cms_registration_selects_configured_connection_and_migration_schema(string? cmsConnection, string expected)
        {
            var values = new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Server=default;Database=Default;",
                ["ConnectionStrings:Cms"] = cmsConnection
            };
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
            using var provider = new ServiceCollection().AddCms(configuration).BuildServiceProvider();
            using var scope = provider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<CmsDbContext>();

            Assert.Equal(expected, context.Database.GetConnectionString());
            Assert.Equal("dbo", context.Model.GetDefaultSchema());
            var sql = context.GetService<IMigrator>().GenerateScript();
            Assert.Contains("[dbo].[__CmsMigrations]", sql);
            Assert.Contains("CREATE SCHEMA [cms]", sql);
            Assert.Contains("InitialCmsSchema", sql);
            Assert.Contains("CREATE TABLE [cms].[WebsitePolicies]", sql);
            Assert.Contains("[RowVersion] rowversion NOT NULL", sql);
            Assert.Contains("CREATE UNIQUE INDEX [IX_WebsitePolicies_Key]", sql);
            Assert.Contains("Duplicate website policy keys must be resolved", sql);
            Assert.True(sql.IndexOf("Duplicate website policy keys must be resolved", StringComparison.Ordinal) <
                sql.IndexOf("DROP COLUMN [ServiceId]", StringComparison.Ordinal));
            var policyType = context.Model.FindEntityType(typeof(ATOGRegistration.CMS.Models.WebsitePolicy))!;
            Assert.Null(policyType.FindProperty("ServiceId"));
            Assert.Contains(policyType.GetIndexes(), index => index.IsUnique && index.Properties.Select(p => p.Name).SequenceEqual(new[] { "Key" }));
        }

        [Fact]
        public void Cms_registration_requires_a_connection_string()
        {
            var configuration = new ConfigurationBuilder().Build();
            Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddCms(configuration));
        }

        [Fact]
        public void Cms_accepts_a_custom_database_configuration()
        {
            using var provider = new ServiceCollection()
                .AddCms(options => options.UseInMemoryDatabase(Guid.NewGuid().ToString()))
                .BuildServiceProvider();
            using var scope = provider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<CmsDbContext>();
            Assert.True(context.Database.IsInMemory());
        }
    }
}
