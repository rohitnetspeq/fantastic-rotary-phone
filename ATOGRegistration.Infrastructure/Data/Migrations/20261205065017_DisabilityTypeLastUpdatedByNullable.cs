using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DisabilityTypeLastUpdatedByNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Model only: LastUpdatedBy is nullable on databases that hold rows without it (and NOT NULL on ones built
            // from the baseline script); a nullable model reads both. The column is left as it is: a foreign key on it
            // (FK_DisabilityTypes_LastUpdatedBy) would block the change.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing was changed in the database.
        }
    }
}
