/*
    Form definitions keep GUID ids.

    utblFormBuilderFormDefinitions.Id is a GUID (the Form Builder creates them so). The workflow seed scripts of
    2026-10-29 and 2026-11-02 inserted their report and demo forms with text ids (wf-inspection-report,
    demo-land-registration…). This gives each of them a fixed GUID, the same one those seed scripts now use, and moves
    everything that points at it:
      - utblFormBuilderFormVersions / FormSubmissions / ApplicationForms.FormDefinitionId (foreign keys)
      - utblWfServices.FormId
      - JSON that names the form: workflow definitions and layouts (stageFormId, formId, fieldFormId, date fields and
        conditions "reports.<id>.<field>"), audit entries (saved reports), instance state (report answers), outbox
        events, and autosave keys.
    The old row is removed once nothing points at it. One transaction; rerunnable (rows already moved are skipped).
    Restart the Web and API apps afterwards (workflow definitions are cached).
*/
-- utblWfServices has a filtered index: updates need these on (sqlcmd turns QUOTED_IDENTIFIER off by default)
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Map TABLE (OldId nvarchar(450) PRIMARY KEY, NewId nvarchar(450) NOT NULL);
INSERT @Map (OldId, NewId) VALUES
    (N'demo-land-registration',    N'ae86205e-99b0-4a76-b820-56684933ac7f'),
    (N'demo-marriage-certificate', N'f2d7ee87-725c-40e6-aff1-0e9fbf1f41df'),
    (N'demo-teaching-staff-leave', N'c041d3f4-97ff-4b1a-a690-5595ec309cb9'),
    (N'wf-district-verification',  N'0beb5a83-7c2c-4deb-b5fe-1b56aeb6a5e5'),
    (N'wf-inspection-report',      N'de2aa22f-0c44-4ac5-94ed-73ff18f17bee'),
    (N'wf-land-notice',            N'300f2125-8e4e-43ca-851e-274d1c344f8d'),
    (N'wf-land-property-details',  N'2eae29d2-787c-4417-8e36-9a254d9f62f4'),
    (N'wf-leave-balance',          N'd38c7377-2371-46cb-baec-df4eb897bf72'),
    (N'wf-marriage-execution',     N'4f80fbaa-0255-4917-89f1-bb650f4ce72b'),
    (N'wf-marriage-pvr-letter',    N'e5e7510f-3eb2-4785-b281-248fac2357b4'),
    (N'wf-marriage-verification',  N'8bf6fd71-b25a-44a5-98af-929c7929e8fd'),
    (N'wf-objection',              N'2660a0c7-ae99-4c6f-9c53-d7213cfcecae'),
    (N'wf-officer-note',           N'97ded0c3-daa7-43d5-95ee-aff8776a7c6b');

-- Any other text id would be left as it is: report it
IF EXISTS (SELECT 1 FROM utblFormBuilderFormDefinitions d
           WHERE TRY_CONVERT(uniqueidentifier, d.Id) IS NULL AND NOT EXISTS (SELECT 1 FROM @Map m WHERE m.OldId = d.Id))
BEGIN
    SELECT d.Id AS UnmappedTextId, d.Name FROM utblFormBuilderFormDefinitions d
    WHERE TRY_CONVERT(uniqueidentifier, d.Id) IS NULL AND NOT EXISTS (SELECT 1 FROM @Map m WHERE m.OldId = d.Id);
    PRINT 'Some form definitions have text ids this script does not know: add them to @Map. Nothing changed.';
    RETURN;
END

BEGIN TRANSACTION;

DECLARE @Old nvarchar(450), @New nvarchar(450), @Moved int = 0;
DECLARE forms CURSOR LOCAL FAST_FORWARD FOR
    SELECT m.OldId, m.NewId FROM @Map m WHERE EXISTS (SELECT 1 FROM utblFormBuilderFormDefinitions d WHERE d.Id = m.OldId);
OPEN forms;
FETCH NEXT FROM forms INTO @Old, @New;
WHILE @@FETCH_STATUS = 0
BEGIN
    -- 1. The definition under its GUID (unless an earlier, interrupted run already added it)
    IF NOT EXISTS (SELECT 1 FROM utblFormBuilderFormDefinitions WHERE Id = @New)
        INSERT INTO utblFormBuilderFormDefinitions
            (Id, [Name], [Description], [Version], [Status], [SchemaJson], [CreatedById], [CreatedOn], [LastModifiedById],
             [LastModifiedOn], [PublishedOn], [Category], [Audience], [OfficerRoles], [ApplicantCanView])
        SELECT @New, [Name], [Description], [Version], [Status], [SchemaJson], [CreatedById], [CreatedOn], [LastModifiedById],
               [LastModifiedOn], [PublishedOn], [Category], [Audience], [OfficerRoles], [ApplicantCanView]
        FROM utblFormBuilderFormDefinitions WHERE Id = @Old;

    -- 2. Rows that point at it
    UPDATE utblFormBuilderFormVersions     SET FormDefinitionId = @New WHERE FormDefinitionId = @Old;
    UPDATE utblFormBuilderFormSubmissions  SET FormDefinitionId = @New WHERE FormDefinitionId = @Old;
    UPDATE utblFormBuilderApplicationForms SET FormDefinitionId = @New WHERE FormDefinitionId = @Old;
    UPDATE utblWfServices                  SET FormId = @New           WHERE FormId = @Old;

    -- 3. JSON that names it: as a value ("<id>") and in report paths (reports.<id>.<field>)
    DECLARE @Quoted nvarchar(460) = N'"' + @Old + N'"', @QuotedNew nvarchar(460) = N'"' + @New + N'"';
    DECLARE @Path nvarchar(470) = N'reports.' + @Old + N'.', @PathNew nvarchar(470) = N'reports.' + @New + N'.';

    UPDATE utblWfDefinitions SET DefinitionJson = REPLACE(REPLACE(DefinitionJson, @Quoted, @QuotedNew), @Path, @PathNew)
    WHERE DefinitionJson LIKE N'%' + @Old + N'%';
    UPDATE utblWfDefinitions SET LayoutJson = REPLACE(LayoutJson, @Quoted, @QuotedNew)
    WHERE LayoutJson LIKE N'%' + @Old + N'%';
    UPDATE utblWfAuditLogs SET DataJson = REPLACE(DataJson, @Quoted, @QuotedNew)
    WHERE DataJson LIKE N'%' + @Old + N'%';
    UPDATE utblWfInstances SET StateJson = REPLACE(StateJson, @Quoted, @QuotedNew)
    WHERE StateJson LIKE N'%' + @Old + N'%';
    UPDATE utblWfOutbox SET PayloadJson = REPLACE(PayloadJson, @Quoted, @QuotedNew)
    WHERE PayloadJson LIKE N'%' + @Old + N'%';
    IF OBJECT_ID('dbo.utblFormAutosaves', 'U') IS NOT NULL
        UPDATE utblFormAutosaves SET Scope = LEFT(REPLACE(Scope, N':' + @Old, N':' + @New), 200)
        WHERE Scope LIKE N'%:' + @Old + N'%';

    -- 4. The text-id row, now unused (its versions moved above)
    DELETE FROM utblFormBuilderFormDefinitions WHERE Id = @Old;

    SET @Moved += 1;
    PRINT 'Moved ' + @Old + ' to ' + @New;
    FETCH NEXT FROM forms INTO @Old, @New;
END
CLOSE forms;
DEALLOCATE forms;

COMMIT TRANSACTION;
PRINT CONCAT(@Moved, ' form definition(s) moved to GUID ids.');
