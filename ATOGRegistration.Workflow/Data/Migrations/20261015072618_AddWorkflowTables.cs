using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkflowTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utblWfDefinitions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    IsLatestPublished = table.Column<bool>(type: "bit", nullable: false),
                    SchemaVersion = table.Column<int>(type: "int", nullable: false),
                    DefinitionJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    LayoutJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastModifiedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LastModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PublishedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    PublishedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfDefinitions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblWfOutbox",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InstanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EventType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LockedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    ProcessedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfOutbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblWfServices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    FormId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    WorkflowCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ApplicantType = table.Column<byte>(type: "tinyint", nullable: false),
                    RoutingMapJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UseWorkflowEngine = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastModifiedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LastModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfServices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblWfInstances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    SubjectNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ApplicantUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ApplicantType = table.Column<byte>(type: "tinyint", nullable: false),
                    DistrictID = table.Column<long>(type: "bigint", nullable: true),
                    BlockID = table.Column<long>(type: "bigint", nullable: true),
                    GPUID = table.Column<long>(type: "bigint", nullable: true),
                    CurrentNodeId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CurrentNodeName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    IsApproved = table.Column<bool>(type: "bit", nullable: false),
                    ApprovedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    StateJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    StartedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    StartedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    CompletedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastActionOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfInstances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfInstances_utblWfDefinitions_DefinitionId",
                        column: x => x.DefinitionId,
                        principalTable: "utblWfDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_utblWfInstances_utblWfServices_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "utblWfServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "utblWfAuditLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InstanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EventType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    FromNodeId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ToNodeId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ActionKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ActionLabel = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    StatusAfter = table.Column<byte>(type: "tinyint", nullable: true),
                    ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ActorName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ActorType = table.Column<byte>(type: "tinyint", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IPAddress = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    DataJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PerformedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfAuditLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfAuditLogs_utblWfInstances_InstanceId",
                        column: x => x.InstanceId,
                        principalTable: "utblWfInstances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "utblWfTasks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InstanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NodeId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NodeName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TaskType = table.Column<byte>(type: "tinyint", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    AssignedToId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    AssignedRoles = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    AssignedPermission = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ZoneLevel = table.Column<byte>(type: "tinyint", nullable: false),
                    DistrictID = table.Column<long>(type: "bigint", nullable: true),
                    BlockID = table.Column<long>(type: "bigint", nullable: true),
                    GPUID = table.Column<long>(type: "bigint", nullable: true),
                    ClaimedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ClaimedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ParentTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    DueOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ActionKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TargetNodeId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ReturnedFieldsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ExternalRef = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfTasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfTasks_utblWfInstances_InstanceId",
                        column: x => x.InstanceId,
                        principalTable: "utblWfInstances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_utblWfTasks_utblWfTasks_ParentTaskId",
                        column: x => x.ParentTaskId,
                        principalTable: "utblWfTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfAuditLogs_ActorId",
                table: "utblWfAuditLogs",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfAuditLogs_InstanceId_PerformedOn",
                table: "utblWfAuditLogs",
                columns: new[] { "InstanceId", "PerformedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfDefinitions_Code_Version",
                table: "utblWfDefinitions",
                columns: new[] { "Code", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_utblWfDefinitions_Code_LatestPublished",
                table: "utblWfDefinitions",
                column: "Code",
                unique: true,
                filter: "[IsLatestPublished] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfInstances_ApplicantUserId",
                table: "utblWfInstances",
                column: "ApplicantUserId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfInstances_DefinitionId",
                table: "utblWfInstances",
                column: "DefinitionId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfInstances_ServiceId_Status",
                table: "utblWfInstances",
                columns: new[] { "ServiceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfInstances_SubjectId",
                table: "utblWfInstances",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfOutbox_Status_NextAttemptOn",
                table: "utblWfOutbox",
                columns: new[] { "Status", "NextAttemptOn" });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfServices_Code",
                table: "utblWfServices",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfServices_FormId",
                table: "utblWfServices",
                column: "FormId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfTasks_IdempotencyKey",
                table: "utblWfTasks",
                column: "IdempotencyKey",
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfTasks_Inbox_User",
                table: "utblWfTasks",
                columns: new[] { "AssignedToId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfTasks_Inbox_Zone",
                table: "utblWfTasks",
                columns: new[] { "Status", "ZoneLevel", "DistrictID", "BlockID", "GPUID" });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfTasks_InstanceId_Status",
                table: "utblWfTasks",
                columns: new[] { "InstanceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfTasks_ParentTaskId",
                table: "utblWfTasks",
                column: "ParentTaskId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblWfAuditLogs");

            migrationBuilder.DropTable(
                name: "utblWfOutbox");

            migrationBuilder.DropTable(
                name: "utblWfTasks");

            migrationBuilder.DropTable(
                name: "utblWfInstances");

            migrationBuilder.DropTable(
                name: "utblWfDefinitions");

            migrationBuilder.DropTable(
                name: "utblWfServices");
        }
    }
}
