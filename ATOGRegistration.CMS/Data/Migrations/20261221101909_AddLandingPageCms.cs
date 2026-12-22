using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.CMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLandingPageCms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LandingAssets",
                schema: "cms",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    OriginalFileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Length = table.Column<long>(type: "bigint", nullable: false),
                    PrivatePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    PublishedPath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandingAssets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LandingDetailPageRevisions",
                schema: "cms",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SectionRevisionId = table.Column<long>(type: "bigint", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Html = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandingDetailPageRevisions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LandingRevisionAssets",
                schema: "cms",
                columns: table => new
                {
                    SectionRevisionId = table.Column<long>(type: "bigint", nullable: false),
                    AssetId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandingRevisionAssets", x => new { x.SectionRevisionId, x.AssetId });
                    table.ForeignKey(
                        name: "FK_LandingRevisionAssets_LandingAssets_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "cms",
                        principalTable: "LandingAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LandingSectionRevisions",
                schema: "cms",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SectionId = table.Column<long>(type: "bigint", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Subtitle = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Eyebrow = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Layout = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ContentVersion = table.Column<int>(type: "int", nullable: false),
                    ContentJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ShowInNavigation = table.Column<bool>(type: "bit", nullable: false),
                    NavigationLabel = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DesiredOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandingSectionRevisions", x => x.Id);
                    table.UniqueConstraint("AK_LandingSectionRevisions_SectionId_Id", x => new { x.SectionId, x.Id });
                });

            migrationBuilder.CreateTable(
                name: "LandingSections",
                schema: "cms",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false),
                    PublishedOrder = table.Column<int>(type: "int", nullable: true),
                    DraftRevisionId = table.Column<long>(type: "bigint", nullable: true),
                    PublishedRevisionId = table.Column<long>(type: "bigint", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PublishedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandingSections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LandingSections_LandingSectionRevisions_Id_DraftRevisionId",
                        columns: x => new { x.Id, x.DraftRevisionId },
                        principalSchema: "cms",
                        principalTable: "LandingSectionRevisions",
                        principalColumns: new[] { "SectionId", "Id" });
                    table.ForeignKey(
                        name: "FK_LandingSections_LandingSectionRevisions_Id_PublishedRevisionId",
                        columns: x => new { x.Id, x.PublishedRevisionId },
                        principalSchema: "cms",
                        principalTable: "LandingSectionRevisions",
                        principalColumns: new[] { "SectionId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_LandingAssets_Key",
                schema: "cms",
                table: "LandingAssets",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LandingDetailPageRevisions_SectionRevisionId_Key",
                schema: "cms",
                table: "LandingDetailPageRevisions",
                columns: new[] { "SectionRevisionId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LandingRevisionAssets_AssetId",
                schema: "cms",
                table: "LandingRevisionAssets",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_LandingSections_Id_DraftRevisionId",
                schema: "cms",
                table: "LandingSections",
                columns: new[] { "Id", "DraftRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_LandingSections_Id_PublishedRevisionId",
                schema: "cms",
                table: "LandingSections",
                columns: new[] { "Id", "PublishedRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_LandingSections_IsRequired",
                schema: "cms",
                table: "LandingSections",
                column: "IsRequired",
                unique: true,
                filter: "[IsRequired] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_LandingSections_Key",
                schema: "cms",
                table: "LandingSections",
                column: "Key",
                unique: true);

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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LandingSections_LandingSectionRevisions_Id_DraftRevisionId",
                schema: "cms",
                table: "LandingSections");

            migrationBuilder.DropForeignKey(
                name: "FK_LandingSections_LandingSectionRevisions_Id_PublishedRevisionId",
                schema: "cms",
                table: "LandingSections");

            migrationBuilder.DropTable(
                name: "LandingDetailPageRevisions",
                schema: "cms");

            migrationBuilder.DropTable(
                name: "LandingRevisionAssets",
                schema: "cms");

            migrationBuilder.DropTable(
                name: "LandingAssets",
                schema: "cms");

            migrationBuilder.DropTable(
                name: "LandingSectionRevisions",
                schema: "cms");

            migrationBuilder.DropTable(
                name: "LandingSections",
                schema: "cms");
        }
    }
}
