using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.CMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class MoveCmsTablesToDbo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LandingDetailPageRevisions_LandingSectionRevisions_SectionRevisionId",
                schema: "cms",
                table: "LandingDetailPageRevisions");

            migrationBuilder.DropForeignKey(
                name: "FK_LandingRevisionAssets_LandingAssets_AssetId",
                schema: "cms",
                table: "LandingRevisionAssets");

            migrationBuilder.DropForeignKey(
                name: "FK_LandingRevisionAssets_LandingSectionRevisions_SectionRevisionId",
                schema: "cms",
                table: "LandingRevisionAssets");

            migrationBuilder.DropForeignKey(
                name: "FK_LandingSectionRevisions_LandingSections_SectionId",
                schema: "cms",
                table: "LandingSectionRevisions");

            migrationBuilder.DropForeignKey(
                name: "FK_LandingSections_LandingSectionRevisions_Id_DraftRevisionId",
                schema: "cms",
                table: "LandingSections");

            migrationBuilder.DropForeignKey(
                name: "FK_LandingSections_LandingSectionRevisions_Id_PublishedRevisionId",
                schema: "cms",
                table: "LandingSections");

            migrationBuilder.DropPrimaryKey(
                name: "PK_WebsitePolicies",
                schema: "cms",
                table: "WebsitePolicies");

            migrationBuilder.DropPrimaryKey(
                name: "PK_LandingSections",
                schema: "cms",
                table: "LandingSections");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_LandingSectionRevisions_SectionId_Id",
                schema: "cms",
                table: "LandingSectionRevisions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_LandingSectionRevisions",
                schema: "cms",
                table: "LandingSectionRevisions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_LandingRevisionAssets",
                schema: "cms",
                table: "LandingRevisionAssets");

            migrationBuilder.DropPrimaryKey(
                name: "PK_LandingDetailPageRevisions",
                schema: "cms",
                table: "LandingDetailPageRevisions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_LandingAssets",
                schema: "cms",
                table: "LandingAssets");

            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.RenameTable(
                name: "WebsitePolicies",
                schema: "cms",
                newName: "utblWebsitePolicies",
                newSchema: "dbo");

            migrationBuilder.RenameTable(
                name: "LandingSections",
                schema: "cms",
                newName: "utblLandingSections",
                newSchema: "dbo");

            migrationBuilder.RenameTable(
                name: "LandingSectionRevisions",
                schema: "cms",
                newName: "utblLandingSectionRevisions",
                newSchema: "dbo");

            migrationBuilder.RenameTable(
                name: "LandingRevisionAssets",
                schema: "cms",
                newName: "utblLandingRevisionAssets",
                newSchema: "dbo");

            migrationBuilder.RenameTable(
                name: "LandingDetailPageRevisions",
                schema: "cms",
                newName: "utblLandingDetailPageRevisions",
                newSchema: "dbo");

            migrationBuilder.RenameTable(
                name: "LandingAssets",
                schema: "cms",
                newName: "utblLandingAssets",
                newSchema: "dbo");

            migrationBuilder.RenameIndex(
                name: "IX_WebsitePolicies_Key",
                schema: "dbo",
                table: "utblWebsitePolicies",
                newName: "IX_utblWebsitePolicies_Key");

            migrationBuilder.RenameIndex(
                name: "IX_LandingSections_Key",
                schema: "dbo",
                table: "utblLandingSections",
                newName: "IX_utblLandingSections_Key");

            migrationBuilder.RenameIndex(
                name: "IX_LandingSections_IsRequired",
                schema: "dbo",
                table: "utblLandingSections",
                newName: "IX_utblLandingSections_IsRequired");

            migrationBuilder.RenameIndex(
                name: "IX_LandingSections_Id_PublishedRevisionId",
                schema: "dbo",
                table: "utblLandingSections",
                newName: "IX_utblLandingSections_Id_PublishedRevisionId");

            migrationBuilder.RenameIndex(
                name: "IX_LandingSections_Id_DraftRevisionId",
                schema: "dbo",
                table: "utblLandingSections",
                newName: "IX_utblLandingSections_Id_DraftRevisionId");

            migrationBuilder.RenameIndex(
                name: "IX_LandingRevisionAssets_AssetId",
                schema: "dbo",
                table: "utblLandingRevisionAssets",
                newName: "IX_utblLandingRevisionAssets_AssetId");

            migrationBuilder.RenameIndex(
                name: "IX_LandingDetailPageRevisions_SectionRevisionId_Key",
                schema: "dbo",
                table: "utblLandingDetailPageRevisions",
                newName: "IX_utblLandingDetailPageRevisions_SectionRevisionId_Key");

            migrationBuilder.RenameIndex(
                name: "IX_LandingAssets_Key",
                schema: "dbo",
                table: "utblLandingAssets",
                newName: "IX_utblLandingAssets_Key");

            migrationBuilder.AddPrimaryKey(
                name: "PK_utblWebsitePolicies",
                schema: "dbo",
                table: "utblWebsitePolicies",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_utblLandingSections",
                schema: "dbo",
                table: "utblLandingSections",
                column: "Id");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_utblLandingSectionRevisions_SectionId_Id",
                schema: "dbo",
                table: "utblLandingSectionRevisions",
                columns: new[] { "SectionId", "Id" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_utblLandingSectionRevisions",
                schema: "dbo",
                table: "utblLandingSectionRevisions",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_utblLandingRevisionAssets",
                schema: "dbo",
                table: "utblLandingRevisionAssets",
                columns: new[] { "SectionRevisionId", "AssetId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_utblLandingDetailPageRevisions",
                schema: "dbo",
                table: "utblLandingDetailPageRevisions",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_utblLandingAssets",
                schema: "dbo",
                table: "utblLandingAssets",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_utblLandingDetailPageRevisions_utblLandingSectionRevisions_SectionRevisionId",
                schema: "dbo",
                table: "utblLandingDetailPageRevisions",
                column: "SectionRevisionId",
                principalSchema: "dbo",
                principalTable: "utblLandingSectionRevisions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_utblLandingRevisionAssets_utblLandingAssets_AssetId",
                schema: "dbo",
                table: "utblLandingRevisionAssets",
                column: "AssetId",
                principalSchema: "dbo",
                principalTable: "utblLandingAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_utblLandingRevisionAssets_utblLandingSectionRevisions_SectionRevisionId",
                schema: "dbo",
                table: "utblLandingRevisionAssets",
                column: "SectionRevisionId",
                principalSchema: "dbo",
                principalTable: "utblLandingSectionRevisions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_utblLandingSectionRevisions_utblLandingSections_SectionId",
                schema: "dbo",
                table: "utblLandingSectionRevisions",
                column: "SectionId",
                principalSchema: "dbo",
                principalTable: "utblLandingSections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_utblLandingSections_utblLandingSectionRevisions_Id_DraftRevisionId",
                schema: "dbo",
                table: "utblLandingSections",
                columns: new[] { "Id", "DraftRevisionId" },
                principalSchema: "dbo",
                principalTable: "utblLandingSectionRevisions",
                principalColumns: new[] { "SectionId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_utblLandingSections_utblLandingSectionRevisions_Id_PublishedRevisionId",
                schema: "dbo",
                table: "utblLandingSections",
                columns: new[] { "Id", "PublishedRevisionId" },
                principalSchema: "dbo",
                principalTable: "utblLandingSectionRevisions",
                principalColumns: new[] { "SectionId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_utblLandingDetailPageRevisions_utblLandingSectionRevisions_SectionRevisionId",
                schema: "dbo",
                table: "utblLandingDetailPageRevisions");

            migrationBuilder.DropForeignKey(
                name: "FK_utblLandingRevisionAssets_utblLandingAssets_AssetId",
                schema: "dbo",
                table: "utblLandingRevisionAssets");

            migrationBuilder.DropForeignKey(
                name: "FK_utblLandingRevisionAssets_utblLandingSectionRevisions_SectionRevisionId",
                schema: "dbo",
                table: "utblLandingRevisionAssets");

            migrationBuilder.DropForeignKey(
                name: "FK_utblLandingSectionRevisions_utblLandingSections_SectionId",
                schema: "dbo",
                table: "utblLandingSectionRevisions");

            migrationBuilder.DropForeignKey(
                name: "FK_utblLandingSections_utblLandingSectionRevisions_Id_DraftRevisionId",
                schema: "dbo",
                table: "utblLandingSections");

            migrationBuilder.DropForeignKey(
                name: "FK_utblLandingSections_utblLandingSectionRevisions_Id_PublishedRevisionId",
                schema: "dbo",
                table: "utblLandingSections");

            migrationBuilder.DropPrimaryKey(
                name: "PK_utblWebsitePolicies",
                schema: "dbo",
                table: "utblWebsitePolicies");

            migrationBuilder.DropPrimaryKey(
                name: "PK_utblLandingSections",
                schema: "dbo",
                table: "utblLandingSections");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_utblLandingSectionRevisions_SectionId_Id",
                schema: "dbo",
                table: "utblLandingSectionRevisions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_utblLandingSectionRevisions",
                schema: "dbo",
                table: "utblLandingSectionRevisions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_utblLandingRevisionAssets",
                schema: "dbo",
                table: "utblLandingRevisionAssets");

            migrationBuilder.DropPrimaryKey(
                name: "PK_utblLandingDetailPageRevisions",
                schema: "dbo",
                table: "utblLandingDetailPageRevisions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_utblLandingAssets",
                schema: "dbo",
                table: "utblLandingAssets");

            migrationBuilder.EnsureSchema(
                name: "cms");

            migrationBuilder.RenameTable(
                name: "utblWebsitePolicies",
                schema: "dbo",
                newName: "WebsitePolicies",
                newSchema: "cms");

            migrationBuilder.RenameTable(
                name: "utblLandingSections",
                schema: "dbo",
                newName: "LandingSections",
                newSchema: "cms");

            migrationBuilder.RenameTable(
                name: "utblLandingSectionRevisions",
                schema: "dbo",
                newName: "LandingSectionRevisions",
                newSchema: "cms");

            migrationBuilder.RenameTable(
                name: "utblLandingRevisionAssets",
                schema: "dbo",
                newName: "LandingRevisionAssets",
                newSchema: "cms");

            migrationBuilder.RenameTable(
                name: "utblLandingDetailPageRevisions",
                schema: "dbo",
                newName: "LandingDetailPageRevisions",
                newSchema: "cms");

            migrationBuilder.RenameTable(
                name: "utblLandingAssets",
                schema: "dbo",
                newName: "LandingAssets",
                newSchema: "cms");

            migrationBuilder.RenameIndex(
                name: "IX_utblWebsitePolicies_Key",
                schema: "cms",
                table: "WebsitePolicies",
                newName: "IX_WebsitePolicies_Key");

            migrationBuilder.RenameIndex(
                name: "IX_utblLandingSections_Key",
                schema: "cms",
                table: "LandingSections",
                newName: "IX_LandingSections_Key");

            migrationBuilder.RenameIndex(
                name: "IX_utblLandingSections_IsRequired",
                schema: "cms",
                table: "LandingSections",
                newName: "IX_LandingSections_IsRequired");

            migrationBuilder.RenameIndex(
                name: "IX_utblLandingSections_Id_PublishedRevisionId",
                schema: "cms",
                table: "LandingSections",
                newName: "IX_LandingSections_Id_PublishedRevisionId");

            migrationBuilder.RenameIndex(
                name: "IX_utblLandingSections_Id_DraftRevisionId",
                schema: "cms",
                table: "LandingSections",
                newName: "IX_LandingSections_Id_DraftRevisionId");

            migrationBuilder.RenameIndex(
                name: "IX_utblLandingRevisionAssets_AssetId",
                schema: "cms",
                table: "LandingRevisionAssets",
                newName: "IX_LandingRevisionAssets_AssetId");

            migrationBuilder.RenameIndex(
                name: "IX_utblLandingDetailPageRevisions_SectionRevisionId_Key",
                schema: "cms",
                table: "LandingDetailPageRevisions",
                newName: "IX_LandingDetailPageRevisions_SectionRevisionId_Key");

            migrationBuilder.RenameIndex(
                name: "IX_utblLandingAssets_Key",
                schema: "cms",
                table: "LandingAssets",
                newName: "IX_LandingAssets_Key");

            migrationBuilder.AddPrimaryKey(
                name: "PK_WebsitePolicies",
                schema: "cms",
                table: "WebsitePolicies",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_LandingSections",
                schema: "cms",
                table: "LandingSections",
                column: "Id");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_LandingSectionRevisions_SectionId_Id",
                schema: "cms",
                table: "LandingSectionRevisions",
                columns: new[] { "SectionId", "Id" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_LandingSectionRevisions",
                schema: "cms",
                table: "LandingSectionRevisions",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_LandingRevisionAssets",
                schema: "cms",
                table: "LandingRevisionAssets",
                columns: new[] { "SectionRevisionId", "AssetId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_LandingDetailPageRevisions",
                schema: "cms",
                table: "LandingDetailPageRevisions",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_LandingAssets",
                schema: "cms",
                table: "LandingAssets",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_LandingDetailPageRevisions_LandingSectionRevisions_SectionRevisionId",
                schema: "cms",
                table: "LandingDetailPageRevisions",
                column: "SectionRevisionId",
                principalSchema: "cms",
                principalTable: "LandingSectionRevisions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_LandingRevisionAssets_LandingAssets_AssetId",
                schema: "cms",
                table: "LandingRevisionAssets",
                column: "AssetId",
                principalSchema: "cms",
                principalTable: "LandingAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LandingRevisionAssets_LandingSectionRevisions_SectionRevisionId",
                schema: "cms",
                table: "LandingRevisionAssets",
                column: "SectionRevisionId",
                principalSchema: "cms",
                principalTable: "LandingSectionRevisions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_LandingSectionRevisions_LandingSections_SectionId",
                schema: "cms",
                table: "LandingSectionRevisions",
                column: "SectionId",
                principalSchema: "cms",
                principalTable: "LandingSections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_LandingSections_LandingSectionRevisions_Id_DraftRevisionId",
                schema: "cms",
                table: "LandingSections",
                columns: new[] { "Id", "DraftRevisionId" },
                principalSchema: "cms",
                principalTable: "LandingSectionRevisions",
                principalColumns: new[] { "SectionId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_LandingSections_LandingSectionRevisions_Id_PublishedRevisionId",
                schema: "cms",
                table: "LandingSections",
                columns: new[] { "Id", "PublishedRevisionId" },
                principalSchema: "cms",
                principalTable: "LandingSectionRevisions",
                principalColumns: new[] { "SectionId", "Id" });
        }
    }
}
