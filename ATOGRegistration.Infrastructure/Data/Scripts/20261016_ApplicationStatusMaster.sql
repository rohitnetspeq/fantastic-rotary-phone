/*
    Application status master.

    utblFormBuilderApplications.Status stays the built-in status (ApplicationStatus enum) that code and procedures
    use for logic. utblMstApplicationStatuses lists every status shown to users: the six built-in ones (StatusID =
    enum value, cannot be deleted) plus custom ones (StatusID >= 100), each tied to a built-in Category.
    utblFormBuilderApplications.StatusDetailID optionally points at a custom status (set by the workflow); it is
    shown only while its Category equals Status, so a later status change never shows a stale custom status.

    Rerunnable.
*/
SET NOCOUNT ON;

IF OBJECT_ID('dbo.utblMstApplicationStatuses', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.utblMstApplicationStatuses
    (
        StatusID         INT IDENTITY(100, 1) NOT NULL CONSTRAINT PK_utblMstApplicationStatuses PRIMARY KEY,
        Name             NVARCHAR(100) NOT NULL,
        Category         INT NOT NULL,
        Color            NVARCHAR(20) NOT NULL CONSTRAINT DF_utblMstApplicationStatuses_Color DEFAULT ('secondary'),
        SortOrder        INT NOT NULL CONSTRAINT DF_utblMstApplicationStatuses_SortOrder DEFAULT (0),
        IsSystem         BIT NOT NULL CONSTRAINT DF_utblMstApplicationStatuses_IsSystem DEFAULT (0),
        IsActive         BIT NOT NULL CONSTRAINT DF_utblMstApplicationStatuses_IsActive DEFAULT (1),
        CreatedById      NVARCHAR(450) NULL,
        CreatedOn        DATETIME2 NOT NULL CONSTRAINT DF_utblMstApplicationStatuses_CreatedOn DEFAULT (SYSUTCDATETIME()),
        LastModifiedById NVARCHAR(450) NULL,
        LastModifiedOn   DATETIME2 NULL
    );
    CREATE UNIQUE INDEX UX_utblMstApplicationStatuses_Name ON dbo.utblMstApplicationStatuses (Name);
END
GO

-- Built-in statuses: StatusID = ApplicationStatus value, Category = itself
SET IDENTITY_INSERT dbo.utblMstApplicationStatuses ON;
MERGE dbo.utblMstApplicationStatuses AS t
USING (VALUES
    (0, N'Draft',     0, N'secondary', 10),
    (1, N'Submitted', 1, N'warning',   20),
    (2, N'Returned',  2, N'danger',    30),
    (4, N'Approved',  4, N'success',   40),
    (5, N'Rejected',  5, N'danger',    50),
    (6, N'Withdrawn', 6, N'dark',      60)
) AS s (StatusID, Name, Category, Color, SortOrder)
ON t.StatusID = s.StatusID
WHEN NOT MATCHED THEN
    INSERT (StatusID, Name, Category, Color, SortOrder, IsSystem, IsActive)
    VALUES (s.StatusID, s.Name, s.Category, s.Color, s.SortOrder, 1, 1)
WHEN MATCHED AND t.IsSystem = 0 THEN
    UPDATE SET IsSystem = 1, Category = s.Category;
SET IDENTITY_INSERT dbo.utblMstApplicationStatuses OFF;
GO

IF COL_LENGTH('dbo.utblFormBuilderApplications', 'StatusDetailID') IS NULL
BEGIN
    ALTER TABLE dbo.utblFormBuilderApplications ADD StatusDetailID INT NULL;
    ALTER TABLE dbo.utblFormBuilderApplications ADD CONSTRAINT FK_utblFormBuilderApplications_StatusDetail
        FOREIGN KEY (StatusDetailID) REFERENCES dbo.utblMstApplicationStatuses (StatusID);
END
GO

/* Fixed English names used by procedures for logic (e.g. 'Submitted', 'Approved'); never renamed by admins. */
ALTER FUNCTION [dbo].[udfGetApplicationStatusName]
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
        ELSE 'Unknown'
    END;
END
GO

/* The status master entry shown for an application: its custom status while that matches Status, else Status. */
CREATE OR ALTER FUNCTION [dbo].[udfGetApplicationStatusDisplayId]
(
    @Status INT,
    @StatusDetailID INT
)
RETURNS INT
AS
BEGIN
    DECLARE @Id INT = @Status;
    IF @StatusDetailID IS NOT NULL
        AND EXISTS (SELECT 1 FROM dbo.utblMstApplicationStatuses WHERE StatusID = @StatusDetailID AND Category = @Status)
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
        ISNULL(st.Color, N'secondary') AS StatusColor,
        app.Name AS Beneficiary, DistrictName, BlockName, GPUName, SurveyName, app.ApplicationNumber
    FROM utblFormBuilderFormSubmissions a
    LEFT JOIN utblFormBuilderApplications app ON a.ApplicationId = app.Id
    LEFT JOIN utblMstApplicationStatuses st ON st.StatusID = [dbo].[udfGetApplicationStatusDisplayId](app.Status, app.StatusDetailID)
    LEFT JOIN utblFormBuilderFormDefinitions form ON a.FormDefinitionId = form.Id
    LEFT JOIN utblMstDistricts d ON app.DistrictID = d.DistrictID
    LEFT JOIN utblMstBlocks b ON app.BlockID = b.BlockID
    LEFT JOIN utblMstGPUs g ON app.GPUID = g.GPUID
    LEFT JOIN utblMstDisabilityTypes dt ON app.DisabilityTypeID = dt.DisabilityTypeID
    LEFT JOIN utblMstSurveys s ON app.SurveyID = s.SurveyID
    WHERE a.ApplicationId = @AppId AND a.FormDefinitionId = @FormDefinitionID
END
GO
