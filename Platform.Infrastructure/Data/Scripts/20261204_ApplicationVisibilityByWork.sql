/*
    Which applications an officer sees in the application list and dashboards (replaces the 2026-12-03 version in
    20261203_ApplicationJurisdictionVisibility.sql).

    The 2026-12-03 version showed every application inside the officer's jurisdiction, of every form and workflow, and
    read roles only from AspNetUserRoles (so sign-on users, whose roles are in utblWfUserRoles, saw no state-wide work).
    Jurisdiction now narrows the officer's work instead of granting it:

    dbo.udfApplicationsInUserJurisdiction(@UserId, @Roles, @IncludeArea, @IncludeWithoutWorkflow):
      1. Work the officer holds or held: a task assigned to, claimed or completed by them.
      2. Work the officer may take now: an open, unassigned officer step (Review / Verify, Generate) for one of their
         roles, and
           - the step has no jurisdiction (everyone with the role), or
           - the officer is mapped to the application's value of the step's level, a value above it or the whole state
             (Workflows → Jurisdictions → Officers), and
           - the step's department / section and designation, if any, match one of the officer's postings
             (Jurisdictions → Postings).
      3. @IncludeArea = 1: applications in the officer's jurisdiction whose workflow has had a step for one of their
         roles (e.g. a district RC sees the district's applications that reached RCs, also those a colleague took).
      4. @IncludeWithoutWorkflow = 1: applications that follow no workflow (older SDMIS records), by their district /
         block / GPU against the officer's mapped District / Block / GPU values.
    @Roles: the officer's roles as "|A|B|" (from the sign-in); the roles in AspNetUserRoles and utblWfUserRoles are
    added, so either directory works. Roles that see everything (ApplicationVisibility:AllApplicationsRoles) are decided
    by the caller. Needs the workflow tables in this database. Rerunnable.
*/
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
GO

CREATE OR ALTER FUNCTION [dbo].[udfApplicationsInUserJurisdiction]
(
    @UserId NVARCHAR(450),
    @Roles NVARCHAR(MAX),
    @IncludeArea BIT,
    @IncludeWithoutWorkflow BIT
)
RETURNS TABLE
AS
RETURN
    WITH UserRoles AS
    (
        SELECT LTRIM(RTRIM(value)) AS Name
        FROM STRING_SPLIT(ISNULL(@Roles, N''), N'|')
        WHERE LTRIM(RTRIM(value)) <> N''
        UNION
        SELECT r.Name
        FROM dbo.AspNetUserRoles ur
        INNER JOIN dbo.AspNetRoles r ON r.Id = ur.RoleId
        WHERE ur.UserId = @UserId
        UNION
        SELECT r.Name
        FROM dbo.utblWfUserRoles ur
        INNER JOIN dbo.utblWfRoles r ON r.Id = ur.RoleId
        WHERE ur.UserId = @UserId AND r.IsActive = 1
    ),
    WholeState AS
    (
        SELECT TOP (1) 1 AS Yes FROM dbo.utblWfUserJurisdictions j WHERE j.UserId = @UserId AND j.ValueId IS NULL
    ),
    Covered AS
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

    -- 1. Work the officer holds or held
    SELECT i.SubjectId AS ApplicationId
    FROM dbo.utblWfTasks t
    INNER JOIN dbo.utblWfInstances i ON i.Id = t.InstanceId
    WHERE t.AssignedToId = @UserId OR t.ClaimedById = @UserId OR t.CompletedById = @UserId

    UNION

    -- 2. Open officer steps (Official 1, Generate 4) the officer may take
    SELECT i.SubjectId
    FROM dbo.utblWfTasks t
    INNER JOIN dbo.utblWfInstances i ON i.Id = t.InstanceId
    WHERE t.Status = 0
      AND t.AssignedToId IS NULL
      AND t.ClaimedById IS NULL
      AND t.TaskType IN (1, 4)
      -- Role
      AND
      (
          (t.AssignedRoles IS NULL AND t.AssignedPermission IS NULL)
          OR EXISTS (SELECT 1 FROM UserRoles r WHERE t.AssignedRoles LIKE N'%|' + r.Name + N'|%')
      )
      -- Jurisdiction
      AND
      (
          (t.JurisdictionLevelId IS NULL AND t.ZoneLevel = 0)
          OR EXISTS (SELECT 1 FROM WholeState)
          OR (t.JurisdictionValueId IS NOT NULL AND EXISTS (SELECT 1 FROM Covered c WHERE c.Id = t.JurisdictionValueId))
          OR
          (
              t.JurisdictionLevelId IS NULL
              AND EXISTS
              (
                  SELECT 1 FROM CoveredZones z
                  WHERE (t.ZoneLevel = 1 AND z.LegacyLevel = 1 AND z.ZoneId = t.DistrictID)
                     OR (t.ZoneLevel = 2 AND ((z.LegacyLevel = 1 AND z.ZoneId = t.DistrictID) OR (z.LegacyLevel = 2 AND z.ZoneId = t.BlockID)))
                     OR (t.ZoneLevel = 3 AND ((z.LegacyLevel = 1 AND z.ZoneId = t.DistrictID) OR (z.LegacyLevel = 2 AND z.ZoneId = t.BlockID)
                                             OR (z.LegacyLevel = 3 AND z.ZoneId = t.GPUID)))
              )
          )
      )
      -- Department / section and designation: one posting must match both
      AND
      (
          (t.AssignedOrgUnits IS NULL AND t.AssignedDesignations IS NULL)
          OR EXISTS
          (
              SELECT 1
              FROM dbo.utblWfUserPostings p
              WHERE p.UserId = @UserId
                AND (t.AssignedOrgUnits IS NULL OR (p.OrgUnitId IS NOT NULL AND t.AssignedOrgUnits LIKE N'%|' + CAST(p.OrgUnitId AS NVARCHAR(20)) + N'|%'))
                AND (t.AssignedDesignations IS NULL OR (p.DesignationId IS NOT NULL AND t.AssignedDesignations LIKE N'%|' + CAST(p.DesignationId AS NVARCHAR(20)) + N'|%'))
          )
      )

    UNION

    -- 3. The officer's area, in workflows that have had a step for one of their roles
    SELECT i.SubjectId
    FROM dbo.utblWfInstances i
    WHERE @IncludeArea = 1
      AND EXISTS
      (
          SELECT 1
          FROM dbo.utblWfTasks t
          INNER JOIN UserRoles r ON t.AssignedRoles LIKE N'%|' + r.Name + N'|%'
          WHERE t.InstanceId = i.Id AND t.TaskType IN (1, 4)
      )
      AND
      (
          EXISTS (SELECT 1 FROM WholeState)
          OR EXISTS
          (
              SELECT 1
              FROM dbo.utblWfInstanceJurisdictions ij
              INNER JOIN Covered c ON c.Id = ij.ValueId
              WHERE ij.InstanceId = i.Id
          )
      )

    UNION

    -- 4. Applications that follow no workflow: their district / block / GPU
    SELECT A.Id
    FROM dbo.utblFormBuilderApplications A
    WHERE @IncludeWithoutWorkflow = 1
      AND NOT EXISTS (SELECT 1 FROM dbo.utblWfInstances i WHERE i.SubjectId = A.Id)
      AND
      (
          EXISTS (SELECT 1 FROM WholeState)
          OR EXISTS
          (
              SELECT 1 FROM CoveredZones z
              WHERE (z.LegacyLevel = 1 AND z.ZoneId = A.DistrictID)
                 OR (z.LegacyLevel = 2 AND z.ZoneId = A.BlockID)
                 OR (z.LegacyLevel = 3 AND z.ZoneId = A.GPUID)
          )
      );
GO

-- =============================================
-- Author:		Rakib Alam
-- Create date: 31 Aug 2026
-- Description:	Get Dynamic Form Application Submit List By UserId
-- 2026-12-03:	Visibility from the Jurisdictions mappings (dbo.udfApplicationsInUserJurisdiction)
-- 2026-12-04:	Visibility from the officer's work (role, jurisdiction, postings), see the function
-- =============================================
CREATE OR ALTER PROCEDURE [dbo].[udspFormBuilderApplicationList]
    @userId NVARCHAR(450),
    -- Roles that see every application, comma-separated (ApplicationVisibility:AllApplicationsRoles)
    @AllApplicationsRoles NVARCHAR(MAX) = N'Super Admin,Admin,HQ Official',
    -- ApplicationVisibility:AreaApplications / ApplicationsWithoutWorkflow
    @IncludeArea BIT = 1,
    @IncludeWithoutWorkflow BIT = 1
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @SeesAll BIT =
        CASE WHEN EXISTS
        (
            SELECT 1
            FROM
            (
                SELECT R.Name FROM dbo.AspNetUserRoles UR INNER JOIN dbo.AspNetRoles R ON R.Id = UR.RoleId WHERE UR.UserId = @userId
                UNION
                SELECT R.Name FROM dbo.utblWfUserRoles UR INNER JOIN dbo.utblWfRoles R ON R.Id = UR.RoleId WHERE UR.UserId = @userId
            ) roles
            WHERE roles.Name IN (SELECT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@AllApplicationsRoles, N','))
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
          OR A.Id IN (SELECT v.ApplicationId FROM dbo.udfApplicationsInUserJurisdiction(@userId, NULL, @IncludeArea, @IncludeWithoutWorkflow) v)
      )
    ORDER BY A.CreatedOn DESC;
END
GO
