/*
    EFDBContext was merged into ApplicationDbContext, and both old migration sets were replaced by one empty
    "Baseline" migration (Data/Migrations/20261028084138_Baseline). Run this once on every existing database so EF
    treats the baseline as applied and never tries to recreate tables that already exist.

    - Records the baseline in __EFMigrationsHistory.
    - Removes the history rows of the deleted EFDBContext / ApplicationDBContext migrations.
    - Leaves the Workflow and Payment module migrations (same history table) untouched.

    New, empty databases: run 20261028_BaselineSchema.sql instead (it creates the tables and records the baseline).

    Rerunnable.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261028084138_Baseline')
    INSERT INTO dbo.__EFMigrationsHistory (MigrationId, ProductVersion)
    VALUES (N'20261028084138_Baseline', N'8.0.28');

DELETE FROM dbo.__EFMigrationsHistory
WHERE MigrationId IN (
    N'20260701095957_template first migration',            -- EFDBContext
    N'20260703071928_AppDBContext migratio',                -- ApplicationDBContext
    N'20260825072422_ExtendIdentityUser',                   -- ApplicationDBContext (never applied)
    N'20260825103152_AddProfileNameAndIsActiveToAspNetUsers' -- ApplicationDBContext
);

COMMIT TRANSACTION;

SELECT MigrationId, ProductVersion FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
