using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Starting point for EF migrations of ApplicationDbContext (after EFDBContext was merged into it).
    ///
    /// Intentionally empty: every table already exists (created over time by the old migrations and
    /// Data/Scripts/*.sql). The model snapshot holds the full model, so the next "migrations add" only contains real
    /// changes. Existing databases record this migration as applied with
    /// Data/Scripts/20261028_BaselineMigration.sql instead of running it.
    ///
    /// Before this baseline the model was checked against SDMISDevDB: every table, column, type, length and
    /// nullability matched.
    /// </summary>
    public partial class Baseline : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
