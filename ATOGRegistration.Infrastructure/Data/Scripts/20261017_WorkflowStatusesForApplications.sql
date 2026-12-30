/*
    Application statuses move to the workflow's status catalog (utblWfStatuses, created by the ATOGRegistration.Workflow
    migration AddStatusesDirectoryAndHold, which must run first).

    utblFormBuilderApplications.Status stays the built-in SDMIS status (ApplicationStatus enum) that code and
    procedures use for logic. StatusDetailID now holds the utblWfStatuses id the workflow shows (built-in = WfStatus
    value, custom >= 100); it is shown only while its workflow status maps to Status, so a later change outside the
    workflow never shows a stale status.

    Supersedes 20261016_ApplicationStatusMaster.sql. utblMstApplicationStatuses is no longer used; drop it once
    nothing else needs it (left in place by this script).

    Rerunnable.
*/
SET NOCOUNT ON;

IF OBJECT_ID('dbo.utblWfStatuses', 'U') IS NULL
    THROW 50000, 'Run the ATOGRegistration.Workflow migration AddStatusesDirectoryAndHold first (utblWfStatuses is missing).', 1;
GO

IF COL_LENGTH('dbo.utblFormBuilderApplications', 'StatusDetailID') IS NULL
    ALTER TABLE dbo.utblFormBuilderApplications ADD StatusDetailID INT NULL;
GO

-- The column pointed at the old status master
IF OBJECT_ID('dbo.FK_utblFormBuilderApplications_StatusDetail', 'F') IS NOT NULL
    ALTER TABLE dbo.utblFormBuilderApplications DROP CONSTRAINT FK_utblFormBuilderApplications_StatusDetail;
GO

-- Workflow-managed applications show their workflow's status (active instance, else the latest one)
UPDATE a
SET StatusDetailID = i.StatusId
FROM dbo.utblFormBuilderApplications a
CROSS APPLY (
    SELECT TOP 1 wi.StatusId
    FROM dbo.utblWfInstances wi
    WHERE wi.SubjectId = a.Id
    ORDER BY CASE WHEN wi.CompletedOn IS NULL THEN 0 ELSE 1 END, wi.StartedOn DESC
) i;

-- Anything else pointing at an id the catalog does not have (old custom statuses) falls back to the SDMIS status
UPDATE a
SET StatusDetailID = NULL
FROM dbo.utblFormBuilderApplications a
WHERE a.StatusDetailID IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM dbo.utblWfStatuses s WHERE s.Id = a.StatusDetailID);
GO

IF OBJECT_ID('dbo.FK_utblFormBuilderApplications_WfStatus', 'F') IS NULL
    ALTER TABLE dbo.utblFormBuilderApplications ADD CONSTRAINT FK_utblFormBuilderApplications_WfStatus
        FOREIGN KEY (StatusDetailID) REFERENCES dbo.utblWfStatuses (Id);
GO

/* The SDMIS status a workflow status is shown as (same mapping as WorkflowSubjectProvider.MapStatus). */
CREATE OR ALTER FUNCTION [dbo].[udfWorkflowStatusToApplicationStatus]
(
    @WfStatus INT
)
RETURNS INT
AS
BEGIN
    RETURN CASE
        WHEN @WfStatus IN (1, 2, 12) THEN 1          -- Submitted, Under review, In progress → Submitted
        WHEN @WfStatus IN (3, 13) THEN 2             -- Returned for correction, On hold → Returned
        WHEN @WfStatus IN (4, 5, 6, 7, 8) THEN 4     -- Approved … Completed → Approved
        WHEN @WfStatus = 9 THEN 5                    -- Rejected
        WHEN @WfStatus IN (10, 11) THEN 6            -- Withdrawn, Cancelled → Withdrawn
        ELSE NULL
    END;
END
GO

/* Default badge colour of an SDMIS status (when no workflow status applies). */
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
        ELSE N'secondary'
    END;
END
GO

/* The utblWfStatuses entry to show for an application, or NULL to show its SDMIS status. */
CREATE OR ALTER FUNCTION [dbo].[udfGetApplicationStatusDisplayId]
(
    @Status INT,
    @StatusDetailID INT
)
RETURNS INT
AS
BEGIN
    DECLARE @Id INT = NULL;
    IF @StatusDetailID IS NOT NULL
        AND EXISTS (SELECT 1 FROM dbo.utblWfStatuses
                    WHERE Id = @StatusDetailID AND dbo.udfWorkflowStatusToApplicationStatus(Category) = @Status)
        SET @Id = @StatusDetailID;
    RETURN @Id;
END
GO

ALTER PROCEDURE [dbo].[udspGetFormApplicationDetails]
    @AppId NVARCHAR(256),
    @FormDefinitionID NVARCHAR(256)
AS
BEGIN
    SELECT a.FormDefinitionId, ApplicationId, a.Id AS SubmissionId, form.Name, form.Description, form.SchemaJson, a.DataJson,
        app.Status, [dbo].[udfGetApplicationStatusName](app.Status) AS StatusName,
        ISNULL(st.Name, [dbo].[udfGetApplicationStatusName](app.Status)) AS StatusDisplayName,
        ISNULL(st.Color, [dbo].[udfGetApplicationStatusColor](app.Status)) AS StatusColor,
        app.Name AS Beneficiary, DistrictName, BlockName, GPUName, SurveyName, app.ApplicationNumber
    FROM utblFormBuilderFormSubmissions a
    LEFT JOIN utblFormBuilderApplications app ON a.ApplicationId = app.Id
    LEFT JOIN utblWfStatuses st ON st.Id = [dbo].[udfGetApplicationStatusDisplayId](app.Status, app.StatusDetailID)
    LEFT JOIN utblFormBuilderFormDefinitions form ON a.FormDefinitionId = form.Id
    LEFT JOIN utblMstDistricts d ON app.DistrictID = d.DistrictID
    LEFT JOIN utblMstBlocks b ON app.BlockID = b.BlockID
    LEFT JOIN utblMstGPUs g ON app.GPUID = g.GPUID
    LEFT JOIN utblMstDisabilityTypes dt ON app.DisabilityTypeID = dt.DisabilityTypeID
    LEFT JOIN utblMstSurveys s ON app.SurveyID = s.SurveyID
    WHERE a.ApplicationId = @AppId AND a.FormDefinitionId = @FormDefinitionID
END
GO
