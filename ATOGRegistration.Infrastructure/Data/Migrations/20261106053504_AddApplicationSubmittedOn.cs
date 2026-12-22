using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddApplicationSubmittedOn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "SubmittedOn",
                table: "utblFormBuilderApplications",
                type: "datetime2",
                nullable: true);

            // Applications already past draft: the first "Submitted" entry of their audit log (the procedures' own
            // GETDATE() time), else when they were created
            migrationBuilder.Sql("""
                UPDATE a SET SubmittedOn = COALESCE(
                    (SELECT MIN(l.TimeStamp) FROM utblGenAuditLogs l
                     WHERE l.IDCode = a.Id AND l.SourceName = 'utblFormBuilderFormSubmissions' AND l.Status = 'Submitted'),
                    a.CreatedOn)
                FROM utblFormBuilderApplications a
                WHERE a.Status <> 0 AND a.SubmittedOn IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SubmittedOn",
                table: "utblFormBuilderApplications");
        }
    }
}
