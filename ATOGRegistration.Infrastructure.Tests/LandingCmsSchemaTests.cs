using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using ATOGRegistration.CMS.Data;
using ATOGRegistration.CMS.Models;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class LandingCmsSchemaTests
    {
        [Fact]
        public void Landing_schema_has_generated_ids_and_owned_revision_references()
        {
            using var db = CreateContext();
            var section = db.Model.FindEntityType(typeof(LandingSection))!;
            var id = section.FindProperty(nameof(LandingSection.Id))!;

            Assert.Equal(ValueGenerated.OnAdd, id.ValueGenerated);
            Assert.Contains(section.GetIndexes(), index => index.IsUnique &&
                index.GetFilter() == "[IsRequired] = 1");
            Assert.Equal(2, section.GetForeignKeys().Count(fk =>
                fk.PrincipalEntityType.ClrType == typeof(LandingSectionRevision) &&
                fk.Properties.Count == 2 &&
                fk.DeleteBehavior == DeleteBehavior.NoAction));

            var sql = db.GetService<IMigrator>().GenerateScript("RemoveWebsitePolicyServiceId", "AddLandingPageCms");
            Assert.Matches(@"CREATE TABLE \[cms\]\.\[LandingSections\] \(\s*\[Id\] bigint NOT NULL IDENTITY", sql);
            Assert.Contains("FOREIGN KEY ([Id], [PublishedRevisionId])", sql);
            Assert.Contains("WHERE [IsRequired] = 1", sql);
            Assert.DoesNotContain("DROP TABLE [cms].[WebsitePolicies]", sql);
        }

        [Fact]
        public void Detail_pages_and_assets_are_scoped_to_revisions()
        {
            using var db = CreateContext();
            var detail = db.Model.FindEntityType(typeof(LandingDetailPageRevision))!;
            var association = db.Model.FindEntityType(typeof(LandingRevisionAsset))!;

            Assert.Contains(detail.GetIndexes(), index => index.IsUnique &&
                index.Properties.Select(p => p.Name).SequenceEqual(
                    new[] { nameof(LandingDetailPageRevision.SectionRevisionId), nameof(LandingDetailPageRevision.Key) }));
            Assert.Equal(new[] { nameof(LandingRevisionAsset.SectionRevisionId), nameof(LandingRevisionAsset.AssetId) },
                association.FindPrimaryKey()!.Properties.Select(p => p.Name));
            Assert.Contains(association.GetForeignKeys(), fk =>
                fk.PrincipalEntityType.ClrType == typeof(LandingAsset) && fk.DeleteBehavior == DeleteBehavior.Restrict);
        }

        [Fact]
        public void Cms_tables_are_moved_to_dbo_without_recreating_them()
        {
            using var db = CreateContext();
            var tables = new (Type Entity, string OldName)[]
            {
                (typeof(WebsitePolicy), "WebsitePolicies"),
                (typeof(LandingSection), "LandingSections"),
                (typeof(LandingSectionRevision), "LandingSectionRevisions"),
                (typeof(LandingDetailPageRevision), "LandingDetailPageRevisions"),
                (typeof(LandingAsset), "LandingAssets"),
                (typeof(LandingRevisionAsset), "LandingRevisionAssets")
            };
            var assembly = db.GetService<IMigrationsAssembly>();
            var migrationId = assembly.Migrations.Keys.Single(x => x.EndsWith("_MoveCmsTablesToDbo", StringComparison.Ordinal));
            var migration = assembly.CreateMigration(assembly.Migrations[migrationId], db.Database.ProviderName!);
            var renames = migration.UpOperations.OfType<RenameTableOperation>().ToArray();
            Assert.Equal(tables.Length, renames.Length);
            Assert.DoesNotContain(migration.UpOperations, operation => operation is DropTableOperation or CreateTableOperation);
            Assert.DoesNotContain(migration.DownOperations, operation => operation is DropTableOperation or CreateTableOperation);
            foreach (var (entity, oldName) in tables)
            {
                var mapped = db.Model.FindEntityType(entity)!;
                Assert.Equal("dbo", mapped.GetSchema());
                Assert.Equal("utbl" + oldName, mapped.GetTableName());
                Assert.Contains(renames, rename => rename.Schema == "cms" && rename.Name == oldName &&
                    rename.NewSchema == "dbo" && rename.NewName == "utbl" + oldName);
                Assert.Contains(migration.DownOperations.OfType<RenameTableOperation>(), rename =>
                    rename.Schema == "dbo" && rename.Name == "utbl" + oldName &&
                    rename.NewSchema == "cms" && rename.NewName == oldName);
            }
        }

        private static CmsDbContext CreateContext() => new(new DbContextOptionsBuilder<CmsDbContext>()
            .UseSqlServer("Server=localhost;Database=CmsSchemaTests;Trusted_Connection=True;TrustServerCertificate=True")
            .Options);
    }
}
