/*
    Which applications an officer sees, from the Jurisdictions mappings (Admin → Workflows → Jurisdictions →
    Officers, utblWfUserJurisdictions) instead of the old official zone mappings (utblOfficialZoneMappings, the
    Officials → "Map Zone" dialog, now removed).

    dbo.udfApplicationsInUserJurisdiction(@UserId): the ids of the applications the officer covers.
      - Mapped to the whole state: every application.
      - Mapped to a value (of any level: District, Block, GPU, Office, Location, Range, …): the applications whose
        jurisdiction values (utblWfInstanceJurisdictions, from the form answers, changed by a transfer) are that value
        or a value under it.
      - Applications without jurisdiction values (no workflow yet, or from before the levels) by their district /
        block / GPU columns, against the mapped District / Block / GPU values and the values under them.
      - Applications with a workflow task the officer holds or held (assigned, claimed or completed).
      - Applications with an open state-wide step (no jurisdiction to check) for one of the officer's roles.
    The application list and dashboard (ApplicationFilterService) and udspFormBuilderApplicationList both use it.
    Roles that see every application (Super Admin, Admin, HQ Official by default) are decided by the caller:
    "ApplicationVisibility:AllApplicationsRoles" in the API's appsettings, @AllApplicationsRoles here.

    udspFormBuilderApplicationList: rewritten on the function. It checked the role name 'Inspector' (the role is
    'Inspectors') and read utblZoneMappings, a table nothing writes. The application list itself does not call it
    (it uses ApplicationFilterService); it is kept for reports that may. Drafts and applications being paid for are
    shown to their creator only, as in the list.

    Needs the workflow tables in this database (the default: no "Workflow" connection string). Rerunnable.
*/
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
GO

CREATE OR ALTER FUNCTION [dbo].[udfApplicationsInUserJurisdiction] (@UserId NVARCHAR(450))
RETURNS TABLE
AS
RETURN
    WITH Covered AS
    (
        -- The officer's mapped values and every value under them
        SELECT v.Id, v.LevelId, v.ExternalId
        FROM dbo.utblWfUserJurisdictions j
        INNER JOIN dbo.utblWfJurisdictionValues v ON v.Id = j.ValueId
        WHERE j.UserId = @UserId
        UNION ALL
        SELECT c.Id, c.LevelId, c.ExternalId
        FROM dbo.utblWfJurisdictionValues c
        INNER JOIN Covered p ON c.ParentId = p.Id
    ),
    CoveredZones AS
    (
        -- The covered District (1) / Block (2) / GPU (3) values as master ids
        SELECT l.LegacyLevel, TRY_CONVERT(BIGINT, c.ExternalId) AS ZoneId
        FROM Covered c
        INNER JOIN dbo.utblWfJurisdictionLevels l ON l.Id = c.LevelId
        WHERE l.LegacyLevel IN (1, 2, 3)
    )
    -- Mapped to the whole state
    SELECT A.Id AS ApplicationId
    FROM dbo.utblFormBuilderApplications A
    WHERE EXISTS (SELECT 1 FROM dbo.utblWfUserJurisdictions j WHERE j.UserId = @UserId AND j.ValueId IS NULL)

    UNION

    -- The application's jurisdiction values
    SELECT i.SubjectId
    FROM Covered c
    INNER JOIN dbo.utblWfInstanceJurisdictions ij ON ij.ValueId = c.Id
    INNER JOIN dbo.utblWfInstances i ON i.Id = ij.InstanceId

    UNION

    -- Applications without jurisdiction values: their district / block / GPU
    SELECT A.Id
    FROM dbo.utblFormBuilderApplications A
    INNER JOIN CoveredZones z
        ON (z.LegacyLevel = 1 AND z.ZoneId = A.DistrictID)
        OR (z.LegacyLevel = 2 AND z.ZoneId = A.BlockID)
        OR (z.LegacyLevel = 3 AND z.ZoneId = A.GPUID)
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.utblWfInstances i
        INNER JOIN dbo.utblWfInstanceJurisdictions ij ON ij.InstanceId = i.Id
        WHERE i.SubjectId = A.Id
    )

    UNION

    -- Workflow tasks the officer holds or held
    SELECT i.SubjectId
    FROM dbo.utblWfTasks t
    INNER JOIN dbo.utblWfInstances i ON i.Id = t.InstanceId
    WHERE t.AssignedToId = @UserId OR t.ClaimedById = @UserId OR t.CompletedById = @UserId

    UNION

    -- Open state-wide officer steps (Official 1, Generate 4) for one of the officer's roles
    SELECT i.SubjectId
    FROM dbo.utblWfTasks t
    INNER JOIN dbo.utblWfInstances i ON i.Id = t.InstanceId
    WHERE t.Status = 0
      AND t.AssignedToId IS NULL
      AND t.ClaimedById IS NULL
      AND t.TaskType IN (1, 4)
      AND t.JurisdictionLevelId IS NULL
      AND t.ZoneLevel = 0
      AND
      (
          t.AssignedRoles IS NULL
          OR EXISTS
          (
              SELECT 1
              FROM dbo.AspNetUserRoles ur
              INNER JOIN dbo.AspNetRoles r ON r.Id = ur.RoleId
              WHERE ur.UserId = @UserId
                AND t.AssignedRoles LIKE N'%|' + r.Name + N'|%'
          )
      );
GO

-- =============================================
-- Author:		Rakib Alam
-- Create date: 31 Aug 2026
-- Description:	Get Dynamic Form Application Submit List By UserId
-- 2026-12-03:	Visibility from the Jurisdictions mappings (dbo.udfApplicationsInUserJurisdiction)
-- =============================================
CREATE OR ALTER PROCEDURE [dbo].[udspFormBuilderApplicationList]
    @userId NVARCHAR(450),
    -- Roles that see every application, comma-separated (ApplicationVisibility:AllApplicationsRoles)
    @AllApplicationsRoles NVARCHAR(MAX) = N'Super Admin,Admin,HQ Official'
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @SeesAll BIT =
        CASE WHEN EXISTS
        (
            SELECT 1
            FROM dbo.AspNetUserRoles UR
            INNER JOIN dbo.AspNetRoles R ON R.Id = UR.RoleId
            WHERE UR.UserId = @userId
              AND R.Name IN (SELECT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@AllApplicationsRoles, N','))
        ) THEN 1 ELSE 0 END;

    SELECT A.Id, af.FormDefinitionId, A.ApplicationNumber, A.ApplicationType, A.Status AS StatusID, '' AS Status, A.Name,
        A.DistrictID, d.DistrictName, A.BlockID, b.BlockName, A.GPUID, g.GPUName, A.SurveyID, s.SurveyName, A.Age, A.Gender,
        A.DisabilityTypeID, dt.Name AS DisabilityTypeName,
        A.CreatedOn, asp.ProfileName AS CreatedBy, A.LastModifiedOn, aspl.ProfileName AS LastModifiedBy,
        0 AS TotalForms, 0 AS CompletedForms
    FROM dbo.utblFormBuilderApplications A
    LEFT JOIN dbo.utblMstDistricts d ON A.DistrictID = d.DistrictID
    LEFT JOIN dbo.utblMstBlocks b ON A.BlockID = b.BlockID
    LEFT JOIN dbo.utblMstGPUs g ON A.GPUID = g.GPUID
    LEFT JOIN dbo.utblMstDisabilityTypes dt ON A.DisabilityTypeID = dt.DisabilityTypeID
    LEFT JOIN dbo.AspNetUsers asp ON A.CreatedById = asp.Id
    LEFT JOIN dbo.AspNetUsers aspl ON A.LastModifiedById = aspl.Id
    LEFT JOIN dbo.utblFormBuilderFormSubmissions af ON A.Id = af.ApplicationId
    LEFT JOIN dbo.utblMstSurveys s ON A.SurveyID = s.SurveyID
    -- Drafts (0) and applications being paid for (10): their creator only
    WHERE (A.Status NOT IN (0, 10) OR A.CreatedById = @userId)
      AND
      (
          @SeesAll = 1
          OR A.CreatedById = @userId
          OR A.Id IN (SELECT v.ApplicationId FROM dbo.udfApplicationsInUserJurisdiction(@userId) v)
      )
    ORDER BY A.CreatedOn DESC;
END
GO
