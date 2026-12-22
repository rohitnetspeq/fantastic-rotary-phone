using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAppointments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utblWfAppointments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InstanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SubjectNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    NodeId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ActionKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    OfficerId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    OfficerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    StartsOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndsOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    WholeDay = table.Column<bool>(type: "bit", nullable: false),
                    BookedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    BookedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    BookedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CancelledOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfAppointments", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfAppointments_InstanceId",
                table: "utblWfAppointments",
                column: "InstanceId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfAppointments_OfficerId_StartsOn",
                table: "utblWfAppointments",
                columns: new[] { "OfficerId", "StartsOn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblWfAppointments");
        }
    }
}
