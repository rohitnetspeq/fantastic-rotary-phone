/* SSO-only database upgrade. Back up first.
   Select the target database in SSMS, set its exact name below.
   Preview by default. Enable other modules only after reviewing dependencies.
   Do not run on Identity/Hybrid databases. */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @ExpectedDatabase sysname = N'YOUR_SERVICE_DATABASE';
DECLARE @Apply bit = 0;
DECLARE @IncludeOtherModules bit = 0;

IF DB_NAME() <> @ExpectedDatabase
    THROW 50001, 'Wrong database: set @ExpectedDatabase and select the target database.', 1;
IF @@TRANCOUNT <> 0
    THROW 50002, 'Run this script outside an existing transaction.', 1;

DECLARE @Targets TABLE (TableName sysname, ConstraintName sysname, IsPermission bit);
INSERT INTO @Targets VALUES
(N'utblAppUserPermissionGroups', N'FK_UserPermissionGroups_Users', 1),
(N'utblGenAuditLogs', N'FK_utblGenAuditLogs_AspNetUsers', 0),
(N'utblZoneMappings', N'FK_utblZoneMappings_AspNetUsers_OfficialID', 0),
(N'utblOfficialZoneMappings', N'FK_utblOfficialZoneMappings_AspNetUsers_OfficialID', 0),
(N'utblDashWidgetPlacements', N'FK_utblDashboardWidgetPlacementV2_User', 0),
(N'utblDashboardWidgetPlacements', N'FK_utblDashboardWidgetPlacement_User', 0),
(N'utblFormBuilderApplications', N'FK_utblFormBuilderApplications_AspNetUsers_CreatedById', 0),
(N'utblFormBuilderApplications', N'FK_utblFormBuilderApplications_AspNetUsers_LastModifiedById', 0),
(N'utblFormBuilderFileAttachments', N'FK_utblFormBuilderFileAttachments_AspNetUsers_UploadedById', 0),
(N'utblFormBuilderFormDefinitions', N'FK_utblFormBuilderFormDefinitions_AspNetUsers_CreatedById', 0),
(N'utblFormBuilderFormDefinitions', N'FK_utblFormBuilderFormDefinitions_AspNetUsers_LastModifiedById', 0),
(N'utblFormBuilderFormSubmissions', N'FK_utblFormBuilderFormSubmissions_AspNetUsers_LastModifiedById', 0),
(N'utblFormBuilderFormSubmissions', N'FK_utblFormBuilderFormSubmissions_AspNetUsers_SubmittedById', 0),
(N'utblFormBuilderFormVersions', N'FK_utblFormBuilderFormVersions_AspNetUsers_CreatedById', 0),
(N'utblMstSurveys', N'FK_utblMstSurveys_LastUpdatedBy', 0),
(N'utblMstDisabilityTypes', N'FK_DisabilityTypes_LastUpdatedBy', 0),
(N'utblMstAidsAppliances', N'FK_AidsAppliances_LastUpdatedBy', 0),
(N'utblMstPensionSchemes', N'FK_PensionSchemes_LastUpdatedBy', 0),
(N'utblMstServices', N'FK_DisabilityServices_LastUpdatedBy', 0),
(N'utblMstCaregiverTypes', N'FK_CaregiverTypes_LastUpdatedBy', 0),
(N'utblMstEducation', N'FK_Education_LastUpdatedBy', 0),
(N'utblMstOccupations', N'FK_Occupations_LastUpdatedBy', 0),
(N'utblMstAnnualIncomeRanges', N'FK_AnnualIncomeRanges_LastUpdatedBy', 0),
(N'utblMstHouseTypes', N'FK_HouseTypes_LastUpdatedBy', 0),
(N'utblMstHomeFacilities', N'FK_HomeFacilities_LastUpdatedBy', 0),
(N'utblMstMaritalStatuses', N'FK_MaritalStatuses_LastUpdatedBy', 0);

DECLARE @Plan TABLE (TableName sysname, ConstraintName sysname, DeleteAction nvarchar(60), UpdateAction nvarchar(60), DropStatement nvarchar(max));
INSERT INTO @Plan
SELECT t.TableName, fk.name, fk.delete_referential_action_desc,
       fk.update_referential_action_desc,
       N'ALTER TABLE dbo.' + QUOTENAME(t.TableName) + N' DROP CONSTRAINT ' + QUOTENAME(fk.name) + N';'
FROM @Targets t
JOIN sys.foreign_keys fk ON fk.name = t.ConstraintName
    AND fk.parent_object_id = OBJECT_ID(N'dbo.' + QUOTENAME(t.TableName))
WHERE fk.referenced_object_id = OBJECT_ID(N'dbo.AspNetUsers')
  AND (t.IsPermission = 1 OR @IncludeOtherModules = 1);

SELECT * FROM @Plan ORDER BY TableName, ConstraintName;

IF @Apply = 1
BEGIN
    DECLARE @Sql nvarchar(max);
    SELECT @Sql = STRING_AGG(DropStatement, NCHAR(10)) WITHIN GROUP (ORDER BY TableName, ConstraintName) FROM @Plan;
    IF @Sql IS NOT NULL
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC sys.sp_executesql @Sql;
        COMMIT TRANSACTION;
        PRINT 'Selected foreign keys removed successfully.';
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
    ELSE PRINT 'No matching constraints to remove.';
END
ELSE PRINT 'Preview only. No changes made.';

-- Remaining application-level Identity foreign keys; review any unlisted dependencies.
SELECT fk.name AS ForeignKeyName,
       OBJECT_SCHEMA_NAME(fk.parent_object_id) AS SchemaName,
       OBJECT_NAME(fk.parent_object_id) AS TableName,
       fk.delete_referential_action_desc AS DeleteAction
FROM sys.foreign_keys fk
WHERE fk.referenced_object_id = OBJECT_ID(N'dbo.AspNetUsers')
  AND OBJECT_NAME(fk.parent_object_id) NOT LIKE N'AspNet%'
ORDER BY SchemaName, TableName, ForeignKeyName;