using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <summary>
    /// ApplicationStatus.PaymentPending (10): a finished form whose fee collected at submission is being paid. The
    /// procedures never receive it (FormSubmissionService saves it as a draft, then sets it), so only the name and
    /// colour functions the lists use learn it. Also catches the model up with utblAppMenuItems.Url, which databases
    /// set up by script already have.
    /// </summary>
    public partial class AddPaymentPendingStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH('dbo.utblAppMenuItems', 'Url') IS NULL
                    ALTER TABLE dbo.utblAppMenuItems ADD Url nvarchar(300) NULL;
                """);

            migrationBuilder.Sql(StatusFunctions(withPaymentPending: true));
            migrationBuilder.Sql(ColorFunction(withPaymentPending: true));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(StatusFunctions(withPaymentPending: false));
            migrationBuilder.Sql(ColorFunction(withPaymentPending: false));
            // utblAppMenuItems.Url is left in place: databases set up by script had it before this migration
        }

        private static string StatusFunctions(bool withPaymentPending) => $"""
            CREATE OR ALTER FUNCTION [dbo].[udfGetApplicationStatusName]
            (
                @Status INT
            )
            RETURNS NVARCHAR(100)
            AS
            BEGIN
                RETURN CASE @Status
                    WHEN 0 THEN 'Draft'
                    WHEN 1 THEN 'Submitted'
                    WHEN 2 THEN 'Returned'
                    WHEN 4 THEN 'Approved'
                    WHEN 5 THEN 'Rejected'
                    WHEN 6 THEN 'Withdrawn'
                    {(withPaymentPending ? "WHEN 10 THEN 'Payment pending'" : string.Empty)}
                    ELSE 'Unknown'
                END;
            END
            """;

        private static string ColorFunction(bool withPaymentPending) => $"""
            CREATE OR ALTER FUNCTION [dbo].[udfGetApplicationStatusColor]
            (
                @Status INT
            )
            RETURNS NVARCHAR(20)
            AS
            BEGIN
                RETURN CASE @Status
                    WHEN 1 THEN N'warning'
                    WHEN 2 THEN N'danger'
                    WHEN 4 THEN N'success'
                    WHEN 5 THEN N'danger'
                    WHEN 6 THEN N'dark'
                    {(withPaymentPending ? "WHEN 10 THEN N'info'" : string.Empty)}
                    ELSE N'secondary'
                END;
            END
            """;
    }
}
