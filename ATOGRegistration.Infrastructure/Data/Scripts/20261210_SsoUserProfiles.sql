/*
    Sikkim GO is the only source of people (2026-12-10): nothing reads AspNetUsers, AspNetUserRoles or AspNetRoles.
    Run AFTER the EF migration SsoUserProfiles (it creates and fills dbo.utblUserProfiles and drops the foreign keys
    to AspNetUsers).

    - Names of people (application list, form list, export, submission audit names): dbo.utblUserProfiles, what Sikkim GO
      said at the person's last sign-in. LEFT JOINs, so a missing profile never hides a row.
    - udfApplicationsInUserJurisdiction / udspFormBuilderApplicationList: roles are the sign-in roles (@Roles, from
      Sikkim GO's claims) plus the synced directory (utblWfUserRoles); AspNetUserRoles is gone.
    - udspGetStatsHighlight: officer counts from the synced directory (both "X" and "Platform X" role names).

    Not changed, because no code calls them any more (they still read the AspNet* tables): udspOfficialDetailsSave,
    udspOfficialGetById, udspOfficialsListGetPaged, udspOfficialUpdateById, udspCreateUserPermissions,
    udspUpdateUserPermissions, udspSaveWidgetPlacement, udspSaveWidgetPlacementV2.

    The definitions are those on DynamicWorkflowDevDb on 2026-12-10 with only the lines above changed. Rerunnable.
    sqlcmd: run with QUOTED_IDENTIFIER ON (-I).
*/
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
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
                SELECT R.Name FROM dbo.utblWfUserRoles UR INNER JOIN dbo.utblWfRoles R ON R.Id = UR.RoleId WHERE UR.UserId = @userId
            ) roles
            WHERE roles.Name IN (SELECT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@AllApplicationsRoles, N','))
        ) THEN 1 ELSE 0 END;

    SELECT A.Id, af.FormDefinitionId, A.ApplicationNumber, A.ApplicationType, A.Status AS StatusID, '' AS Status, A.Name,
        A.DistrictID, d.DistrictName, A.BlockID, b.BlockName, A.GPUID, g.GPUName, A.SurveyID, s.SurveyName, A.Age, A.Gender,
        A.DisabilityTypeID, dt.Name AS DisabilityTypeName,
        A.CreatedOn, asp.Name AS CreatedBy, A.LastModifiedOn, aspl.Name AS LastModifiedBy,
        0 AS TotalForms, 0 AS CompletedForms
    FROM dbo.utblFormBuilderApplications A
    LEFT JOIN dbo.utblMstDistricts d ON A.DistrictID = d.DistrictID
    LEFT JOIN dbo.utblMstBlocks b ON A.BlockID = b.BlockID
    LEFT JOIN dbo.utblMstGPUs g ON A.GPUID = g.GPUID
    LEFT JOIN dbo.utblMstDisabilityTypes dt ON A.DisabilityTypeID = dt.DisabilityTypeID
    LEFT JOIN dbo.utblUserProfiles asp ON A.CreatedById = asp.UserId
    LEFT JOIN dbo.utblUserProfiles aspl ON A.LastModifiedById = aspl.UserId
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

-- =============================================
-- Author:		Rakib Alam
-- Create date: 19 Aug 2026
-- Description:	Get Dynamic Form List
-- =============================================
CREATE OR ALTER PROCEDURE [dbo].[udspFormBuilderFormList] 
	@SearchTerm nvarchar(128),
	@Status int
AS
BEGIN
	
	Select a.Id,a.Name,a.Description,a.Version,Cast(a.Status as varchar(100)) as Status,a.SchemaJson,COALESCE(b.UserName, b.Name) as CreatedBy,a.CreatedOn,
	COALESCE(c.UserName, c.Name) as LastModifiedBy,a.LastModifiedOn,a.PublishedOn,a.Category from utblFormBuilderFormDefinitions a
	left join dbo.utblUserProfiles b on a.CreatedById=b.UserId
	left join dbo.utblUserProfiles c on a.LastModifiedById=c.UserId
	Where (a.Name like '%'+@SearchTerm+'%' or a.Description like '%'+@SearchTerm+'%' or @SearchTerm is null)
	and (a.Status=@Status or @Status is NULL)
	Order By a.CreatedOn Desc

END
GO

-- =============================================
-- Author:		Rakib Alam
-- Create date: 23 Aug 2026
-- Description:	Save Application Submission Details
-- Modified:	06 Nov 2026
-- Modification: Sets SubmittedOn when the application is submitted straight away (not for a draft)
-- =============================================
CREATE OR ALTER PROCEDURE [dbo].[udspFormSubmissionSave]
	-- Add the parameters for the stored procedure here
	@AppId nvarchar(450),
	@AppNumber nvarchar(50),
	@AppType nvarchar(100),
	@FormDefinitionId nvarchar(450),
	@Status nvarchar(100),
	@SurveyID bigint,
	@IsConverted bit,
	@FormJson nvarchar(max),
	@UserID nvarchar(450),
	@IPAddress nvarchar(100)

AS
BEGIN
	-- SET NOCOUNT ON added to prevent extra result sets from
	-- interfering with SELECT statements.
	SET NOCOUNT ON;

	declare @code int=0, @msg nvarchar(max), @ID UNIQUEIDENTIFIER, @IsJsonValValid bit=0,@UserName varchar(100);
	DECLARE @Name NVARCHAR(100), @Gender NVARCHAR(50), @Age INT, @DistrictID BIGINT, @BlockID BIGINT, @GPUID BIGINT, @DisabilityTypeID BIGINT;
	select @UserName= Name from dbo.utblUserProfiles where UserId=@UserID;
	SET @ID = NEWID();
    begin try
		BEGIN TRANSACTION;
		-- Validate JSON
			IF ISJSON(@FormJson) <> 1
			BEGIN
				set @msg='Error: Json value is invalid. Please check and try again...!'
				set @IsJsonValValid=1;
			END
			if(@IsJsonValValid=0)
			Begin

				SELECT
				@Name = JSON_VALUE(@FormJson, '$.name'),
				@Gender = JSON_VALUE(@FormJson, '$.gender'),
				@Age = TRY_CONVERT( INT, JSON_VALUE(@FormJson, '$.age') ),
				@DistrictID =TRY_CONVERT(BIGINT,JSON_VALUE(@FormJson, '$.district')),
				@BlockID = TRY_CONVERT(BIGINT,JSON_VALUE(@FormJson, '$.block')),
				@GPUID = TRY_CONVERT( BIGINT, JSON_VALUE(@FormJson, '$.gpu') ),
				@DisabilityTypeID = TRY_CONVERT( BIGINT, JSON_VALUE(@FormJson, '$.disabilityType') );

				--Insert into Application Table (SubmittedOn only when it is submitted now, not saved as a draft)
				insert into utblFormBuilderApplications
				(Id,ApplicationNumber,ApplicationType,Status,SurveyID,[Name],DistrictID,BlockID,GPUID,Age,Gender,DisabilityTypeID,IsConverted,CreatedById,CreatedOn,SubmittedOn)
				values
				(@AppId,@AppNumber,@AppType,@Status,@SurveyID,@Name,@DistrictID,@BlockID,@GPUID,@Age,@Gender,@DisabilityTypeID,@IsConverted, @UserID, GETDATE(),
				 CASE WHEN TRY_CONVERT(int, @Status) <> 0 THEN GETDATE() END)

				--Insert into Submission Table
				Insert into utblFormBuilderFormSubmissions
				(Id,ApplicationId,FormDefinitionId,DataJson,SubmittedById,SubmittedOn)
				Values
				(NEWID(),@AppId,@FormDefinitionId,@FormJson,@UserID, GETDATE())

				--Insert into Audit Logs Table
				Insert into utblGenAuditLogs
				(AuditLogID,TimeStamp,SourceName,IDCode,Action,Status,IPAddress,ActionTakenBy,ActionTakenByName)
				Values
				(NEWID(),GetDate(),'utblFormBuilderFormSubmissions',@AppId,Concat(@Name,' Applicant details have been saved successfully'),[dbo].[udfGetApplicationStatusName](@Status),@IPAddress,@UserID,@UserName )

				set @msg=Concat('Success: Application Submit successfully_',@AppId)
			End

		COMMIT TRANSACTION;

	end try
	begin catch
		select @code=ERROR_NUMBER(), @msg=ERROR_MESSAGE()
	end catch

	select @code as Code, @msg as Message
END
GO

-- =============================================
-- Author:		Rakib Alam
-- Create date: 23 Aug 2026
-- Description:	Update Application Submission Details
-- Modified:	30 Sep 2026
-- Modification: Added logic to check last status and set "Modified" if previously submitted or approved
-- Modified:	06 Nov 2026
-- Modification: No longer overwrites CreatedById / CreatedOn (the creator stays the applicant); sets SubmittedOn once
-- =============================================
CREATE OR ALTER PROCEDURE [dbo].[udspFormSubmissionUpdate]
	-- Add the parameters for the stored procedure here
	@SubmissionID nvarchar(450),
	@AppId nvarchar(450),
	@AppType nvarchar(100),
	@FormDefinitionId nvarchar(450),
	@Status nvarchar(100),
	@SurveyID bigint,
	@IsConverted bit,
	@FormJson nvarchar(max),
	@UserID nvarchar(450),
	@IPAddress nvarchar(100)

AS
BEGIN
	-- SET NOCOUNT ON added to prevent extra result sets from
	-- interfering with SELECT statements.
	SET NOCOUNT ON;

	declare @code int=0, @msg nvarchar(max), @ID UNIQUEIDENTIFIER, @IsJsonValValid bit=0,@UserName varchar(100),@Outputmsg varchar(100);
	DECLARE @Name NVARCHAR(100), @Gender NVARCHAR(50), @Age INT, @DistrictID BIGINT, @BlockID BIGINT, @GPUID BIGINT, @DisabilityTypeID BIGINT;
	DECLARE @LastStatus nvarchar(100), @AuditStatus nvarchar(100);

	select @UserName= Name from dbo.utblUserProfiles where UserId=@UserID;

	SET @ID = NEWID();
    begin try
		BEGIN TRANSACTION;
		-- Validate JSON
			IF ISJSON(@FormJson) <> 1
			BEGIN
				set @msg='Error: Json value is invalid. Please check and try again...!'
				set @IsJsonValValid=1;
			END
			if(@IsJsonValValid=0)
			Begin

				SELECT
				@Name = JSON_VALUE(@FormJson, '$.name'),
				@Gender = JSON_VALUE(@FormJson, '$.gender'),
				@Age = TRY_CONVERT( INT, JSON_VALUE(@FormJson, '$.age') ),
				@DistrictID =TRY_CONVERT(BIGINT,JSON_VALUE(@FormJson, '$.district')),
				@BlockID = TRY_CONVERT(BIGINT,JSON_VALUE(@FormJson, '$.block')),
				@GPUID = TRY_CONVERT( BIGINT, JSON_VALUE(@FormJson, '$.gpu') ),
				@DisabilityTypeID = TRY_CONVERT( BIGINT, JSON_VALUE(@FormJson, '$.disabilityType') );


				SELECT @LastStatus = [dbo].[udfGetApplicationStatusName](Status)
				FROM utblFormBuilderApplications
				WHERE id = @AppId;


				--Update into Application Table (CreatedById / CreatedOn stay: who applied and when)
				Update utblFormBuilderApplications set
				ApplicationType=@AppType,  Status=@Status,  SurveyID=@SurveyID,
				[Name]=@Name,  DistrictID=@DistrictID,  BlockID=@BlockID,  GPUID=@GPUID,
				Age=@Age,  Gender=@Gender,  DisabilityTypeID=@DisabilityTypeID,  IsConverted=@IsConverted,
				LastModifiedById=@UserID,  LastModifiedOn=GetDate(),
				-- First time it leaves draft (e.g. a draft submitted now): when it was submitted; kept after that
				SubmittedOn = CASE WHEN SubmittedOn IS NULL AND TRY_CONVERT(int, @Status) <> 0 THEN GETDATE() ELSE SubmittedOn END
				Where id=@AppId

				--Update into Submission Table
				Update utblFormBuilderFormSubmissions set
				FormDefinitionId=@FormDefinitionId,  DataJson=@FormJson,
				SubmittedById=@UserID,  SubmittedOn=GETDATE(),
				LastModifiedById=@UserID,  LastModifiedOn=GETDATE()
				where Id=@SubmissionID and ApplicationId=@AppId

				Set @Outputmsg=(select Case When @IsConverted=1 then 'Applicant details have been Converted From Form B to Form A successfully' else 'Applicant details have been updated successfully' End)

				--Determine Audit Status based on last application status
				-- If previously Submitted, Approved, or Returned - set status to "Modified"
				IF @LastStatus IN ('Submitted', 'Approved', 'Returned')
				BEGIN
					SET @AuditStatus = 'Modified';
				END
				ELSE
				BEGIN
					SET @AuditStatus = [dbo].[udfGetApplicationStatusName](@Status);
				END

				--Insert into Audit Logs Table
				Insert into utblGenAuditLogs
				(AuditLogID,TimeStamp,SourceName,IDCode,Action,Status,IPAddress,ActionTakenBy,ActionTakenByName)
				Values
				(NEWID(),GetDate(),'utblFormBuilderFormSubmissions',@AppId,Concat(@Name,' ' ,@Outputmsg),
				@AuditStatus,@IPAddress,@UserID,@UserName )

				set @msg=Concat('Success: ',@Outputmsg,'_',@AppId)
			End

		COMMIT TRANSACTION;

	end try
	begin catch
		select @code=ERROR_NUMBER(), @msg=ERROR_MESSAGE()
	end catch

	select @code as Code, @msg as Message
END
GO

-- =============================================
-- Author:		Rohit Bhagat
-- Create date: 12 Dec 2026
-- Description:	Export Dashboard Applications 
-- =============================================
CREATE OR ALTER PROCEDURE dbo.udspGetDashboardApplicationExportData
    @CurrentUserId NVARCHAR(450),
    @Role NVARCHAR(100),
    @ZoneLevel NVARCHAR(50) = NULL,
    @ZoneIds NVARCHAR(MAX) = NULL,

    @SearchTerm NVARCHAR(MAX) = NULL,
    @Status INT = NULL,
    @ExcludeDraft BIT = 1,
    @Survey BIGINT = NULL,
    @District BIGINT = NULL,
    @Block BIGINT = NULL,
    @GPU BIGINT = NULL,
    @Form NVARCHAR(MAX) = NULL,
    @Gender NVARCHAR(MAX) = NULL,
    @Disability BIGINT = NULL,
    @HasCaregiver BIT = NULL,
    @HasPaidCaregiver BIT = NULL,
    @HasPension BIT = NULL,
    @IsReceivingService BIT = NULL,
    @IsDead BIT = NULL,
    @StartDate DATETIME2 = NULL,
    @EndDate DATETIME2 = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), N'');

    IF NULLIF(LTRIM(RTRIM(@Gender)), N'') IS NULL
        SET @Gender = NULL;

    DECLARE @HasJsonFilters BIT =
        CASE
            WHEN @Disability IS NOT NULL
              OR @HasCaregiver IS NOT NULL
              OR @HasPaidCaregiver IS NOT NULL
              OR @HasPension IS NOT NULL
              OR @IsReceivingService IS NOT NULL
            THEN 1
            ELSE 0
        END;

    DECLARE @IsZoneRestricted BIT =
        CASE
            WHEN @Role COLLATE Latin1_General_100_BIN2
                IN (N'Inspectors', N'SWO')
            THEN 1
            ELSE 0
        END;

    DECLARE @Zones TABLE
    (
        ZoneID BIGINT PRIMARY KEY
    );

    INSERT INTO @Zones (ZoneID)
    SELECT DISTINCT TRY_CONVERT(BIGINT, [value])
    FROM OPENJSON(
        CASE
            WHEN ISJSON(@ZoneIds) = 1 THEN @ZoneIds
            ELSE N'[]'
        END
    )
    WHERE TRY_CONVERT(BIGINT, [value]) IS NOT NULL;

    /* Application and submission filtering */

    ;WITH FilteredApplications AS
    (
        SELECT
            A.Id AS ApplicationID,
            A.ApplicationNumber,
            A.Status,
            S.DataJson,
            ISNULL(SV.SurveyName, N'') AS Survey,
            ISNULL(D.DistrictName, N'') AS District,
            ISNULL(B.BlockName, N'') AS Block,
            ISNULL(G.GPUName, N'') AS GPU,
            U.Name AS SubmittedBy
        FROM dbo.utblFormBuilderApplications A
        INNER JOIN dbo.utblFormBuilderFormSubmissions S
            ON A.Id = S.ApplicationId
        LEFT JOIN dbo.utblMstSurveys SV
            ON SV.SurveyID = A.SurveyID
        LEFT JOIN dbo.utblMstDistricts D
            ON D.DistrictID = A.DistrictID
        LEFT JOIN dbo.utblMstBlocks B
            ON B.BlockID = A.BlockID
        LEFT JOIN dbo.utblMstGPUs G
            ON G.GPUID = A.GPUID
        LEFT JOIN dbo.utblUserProfiles U
            ON U.UserId = S.SubmittedById
        WHERE
            (
                A.Status <> 0
                OR A.CreatedById = @CurrentUserId
            )
            AND
            (
                @IsZoneRestricted = 0
                OR
                (
                    @ZoneLevel = N'District'
                    AND EXISTS
                    (
                        SELECT 1
                        FROM @Zones Z
                        WHERE Z.ZoneID = A.DistrictID
                    )
                )
                OR
                (
                    @ZoneLevel = N'Block'
                    AND EXISTS
                    (
                        SELECT 1
                        FROM @Zones Z
                        WHERE Z.ZoneID = A.BlockID
                    )
                )
                OR
                (
                    @ZoneLevel = N'GPU'
                    AND EXISTS
                    (
                        SELECT 1
                        FROM @Zones Z
                        WHERE Z.ZoneID = A.GPUID
                    )
                )
            )
            AND (@SearchTerm IS NULL
                OR CHARINDEX(@SearchTerm, A.Name) > 0)
            AND (@Status IS NULL OR A.Status = @Status)
            AND (@Survey IS NULL OR A.SurveyID = @Survey)
            AND (@District IS NULL OR A.DistrictID = @District)
            AND (@Block IS NULL OR A.BlockID = @Block)
            AND (@GPU IS NULL OR A.GPUID = @GPU)
            AND (@Form IS NULL OR S.FormDefinitionId = @Form)
            AND (@Gender IS NULL OR A.Gender = @Gender)
            AND (@IsDead IS NULL OR A.IsDead = @IsDead)
            AND
            (
                @Status IS NOT NULL
                OR @Role IS NULL
                OR @Role COLLATE Latin1_General_100_BIN2
                    NOT IN (N'SWO', N'HQ Official')
                OR A.Status <> 0
            )
    )

    /* Extract required JSON properties.
       Normalize property names for case-insensitive matching. */

    SELECT
        A.ApplicationID,
        A.ApplicationNumber,
        A.Status,
        A.Survey,
        A.District,
        A.Block,
        A.GPU,
        A.SubmittedBy,

        CASE
            WHEN ISJSON(A.DataJson) = 1
             AND LEFT(LTRIM(A.DataJson), 1) = N'{'
            THEN 1
            ELSE 0
        END AS IsValidJson,

        J.*
    INTO #ExportData
    FROM FilteredApplications A

    OUTER APPLY
    (
        SELECT
            N'{' + COALESCE(
                STRING_AGG(
                    CAST(
                        N'"' +
                        STRING_ESCAPE(LOWER([key]), 'json') +
                        N'":' +
                        CASE [type]
                            WHEN 0 THEN N'null'
                            WHEN 1 THEN
                                N'"' +
                                STRING_ESCAPE([value], 'json') +
                                N'"'
                            ELSE [value]
                        END
                        AS NVARCHAR(MAX)
                    ),
                    N','
                ),
                N''
            ) + N'}' AS ExportJson
        FROM OPENJSON(
            CASE
                WHEN ISJSON(A.DataJson) = 1 THEN A.DataJson
                ELSE N'{}'
            END
        )
        WHERE LOWER([key]) IN
        (
            'surveydate', 'name', 'gender', 'dateofbirth',
            'age', 'fathername', 'mothername', 'maritalstatus',
            'permanentaddress', 'houseno', 'pinnumber',
            'sameaspermanentaddress', 'presentaddress',
            'presentdistrict', 'presentblock', 'presentgpu',
            'contactnumber', 'alternatemobilenumber',
            'additionalcontactperson', 'additionalcontactnumber',
            'aadhaarnumber', 'residencystatus', 'documenttype',
            'documentnumber', 'idproofnumber', 'voterepic',
            'education', 'instituteschool', 'occupation',
            'placeofemployment', 'cumulativeannualincome',
            'housetype', 'numberoffamilymembers',
            'facilitiesathome', 'accessibilityfacilitydetails',
            'languagespokenathome', 'disabilitytype',
            'percentage', 'certificatetype', 'placeofissue',
            'issuedate', 'validtill', 'udidno',
            'aidsandappliances', 'pensionreceiving',
            'pensionscheme', 'pensionsince',
            'associatedmedicalproblem', 'medicalproblemsince',
            'servicesreceiving', 'otherbenefits',
            'caregiver', 'caregivertype', 'caregivername',
            'caregiversalary'
        )
    ) P

    OUTER APPLY OPENJSON(P.ExportJson)
    WITH
    (
        SurveyDate NVARCHAR(MAX) '$.surveydate',
        Beneficiary NVARCHAR(MAX) '$.name',
        Gender NVARCHAR(MAX) '$.gender',
        DateOfBirth NVARCHAR(MAX) '$.dateofbirth',
        Age NVARCHAR(MAX) '$.age',
        FatherName NVARCHAR(MAX) '$.fathername',
        MotherName NVARCHAR(MAX) '$.mothername',
        MaritalStatus NVARCHAR(MAX) '$.maritalstatus',

        PermanentAddress NVARCHAR(MAX) '$.permanentaddress',
        HouseNo NVARCHAR(MAX) '$.houseno',
        PinNumber NVARCHAR(MAX) '$.pinnumber',
        SameAsPermanentAddress NVARCHAR(MAX) '$.sameaspermanentaddress',

        PresentAddress NVARCHAR(MAX) '$.presentaddress',
        PresentDistrictID NVARCHAR(MAX) '$.presentdistrict',
        PresentBlockID NVARCHAR(MAX) '$.presentblock',
        PresentGPUID NVARCHAR(MAX) '$.presentgpu',

        ContactNumber NVARCHAR(MAX) '$.contactnumber',
        AlternateMobileNumber NVARCHAR(MAX) '$.alternatemobilenumber',
        AdditionalContactPerson NVARCHAR(MAX) '$.additionalcontactperson',
        AdditionalContactNumber NVARCHAR(MAX) '$.additionalcontactnumber',

        AadhaarNumber NVARCHAR(MAX) '$.aadhaarnumber',
        ResidencyStatus NVARCHAR(MAX) '$.residencystatus',
        DocumentType NVARCHAR(MAX) '$.documenttype',
        DocumentNumber NVARCHAR(MAX) '$.documentnumber',
        IdProofNumber NVARCHAR(MAX) '$.idproofnumber',
        VoterEPIC NVARCHAR(MAX) '$.voterepic',

        Education NVARCHAR(MAX) '$.education',
        InstituteSchool NVARCHAR(MAX) '$.instituteschool',
        Occupation NVARCHAR(MAX) '$.occupation',
        PlaceOfEmployment NVARCHAR(MAX) '$.placeofemployment',
        CumulativeAnnualIncome NVARCHAR(MAX) '$.cumulativeannualincome',

        HouseType NVARCHAR(MAX) '$.housetype',
        NumberOfFamilyMembers NVARCHAR(MAX) '$.numberoffamilymembers',
        FacilitiesAtHome NVARCHAR(MAX) '$.facilitiesathome' AS JSON,
        AccessibilityFacilityDetails NVARCHAR(MAX) '$.accessibilityfacilitydetails',
        LanguageSpokenAtHome NVARCHAR(MAX) '$.languagespokenathome',

        DisabilityTypeID NVARCHAR(MAX) '$.disabilitytype',
        DisabilityPercentage NVARCHAR(MAX) '$.percentage',
        CertificateType NVARCHAR(MAX) '$.certificatetype',
        CertificatePlaceOfIssue NVARCHAR(MAX) '$.placeofissue',
        CertificateIssueDate NVARCHAR(MAX) '$.issuedate',
        CertificateValidTill NVARCHAR(MAX) '$.validtill',
        UDIDNo NVARCHAR(MAX) '$.udidno',

        AidsAndAppliances NVARCHAR(MAX) '$.aidsandappliances' AS JSON,

        PensionReceiving NVARCHAR(MAX) '$.pensionreceiving',
        PensionSchemeID NVARCHAR(MAX) '$.pensionscheme',
        PensionSince NVARCHAR(MAX) '$.pensionsince',

        AssociatedMedicalProblem NVARCHAR(MAX) '$.associatedmedicalproblem',
        MedicalProblemSince NVARCHAR(MAX) '$.medicalproblemsince',

        ServicesReceiving NVARCHAR(MAX) '$.servicesreceiving' AS JSON,
        OtherBenefits NVARCHAR(MAX) '$.otherbenefits' AS JSON,

        Caregiver NVARCHAR(MAX) '$.caregiver',
        CaregiverTypeID NVARCHAR(MAX) '$.caregivertype',
        CaregiverName NVARCHAR(MAX) '$.caregivername',
        CaregiverSalary NVARCHAR(MAX) '$.caregiversalary'
    ) J;

    /* JSON-based filtering.
       Match application IDs, as in the existing implementation. */

    IF @HasJsonFilters = 1
    BEGIN
        SELECT DISTINCT E.ApplicationID
        INTO #MatchingApplications
        FROM #ExportData E
        WHERE E.IsValidJson = 1
            AND
            (
                @HasCaregiver IS NULL
                OR @HasCaregiver =
                    CASE
                        WHEN E.Caregiver COLLATE Latin1_General_100_CI_AS = N'Yes'
                         AND DATALENGTH(E.Caregiver) = DATALENGTH(N'Yes')
                        THEN 1
                        ELSE 0
                    END
            )
            AND
            (
                @HasPension IS NULL
                OR @HasPension =
                    CASE
                        WHEN E.PensionReceiving COLLATE Latin1_General_100_CI_AS = N'Yes'
                         AND DATALENGTH(E.PensionReceiving) = DATALENGTH(N'Yes')
                        THEN 1
                        ELSE 0
                    END
            )
            AND
            (
                @IsReceivingService IS NULL
                OR @IsReceivingService =
                    CASE
                        WHEN EXISTS
                        (
                            SELECT 1
                            FROM OPENJSON(E.ServicesReceiving)
                        )
                        THEN 1
                        ELSE 0
                    END
            )
            AND
            (
                @HasPaidCaregiver IS NULL
                OR @HasPaidCaregiver =
                    CASE
                        WHEN EXISTS
                        (
                            SELECT 1
                            FROM dbo.utblMstCaregiverTypes C
                            WHERE C.CaregiverTypeID =
                                TRY_CONVERT(BIGINT, E.CaregiverTypeID)
                                AND C.IsPaid = 1
                        )
                        THEN 1
                        ELSE 0
                    END
            );

        DELETE E
        FROM #ExportData E
        WHERE NOT EXISTS
        (
            SELECT 1
            FROM #MatchingApplications M
            WHERE M.ApplicationID = E.ApplicationID
        );
    END;

    /* Preserve the existing export-specific draft exclusion */

    IF @ExcludeDraft = 1
    BEGIN
        DELETE FROM #ExportData
        WHERE Status = 0;
    END;

    /* Final ApplicationExportDto projection */

    SELECT
        E.ApplicationNumber,
        E.Survey,
        TRY_CONVERT(DATETIME2, E.SurveyDate) AS SurveyDate,

        -- Personal details
        E.Beneficiary,
        E.Gender,
        TRY_CONVERT(DATETIME2, E.DateOfBirth) AS DateOfBirth,
        TRY_CONVERT(INT, E.Age) AS Age,
        E.FatherName,
        E.MotherName,
        E.MaritalStatus,

        -- Permanent and present address
        E.PermanentAddress,
        E.PresentAddress,
        E.District,
        E.Block,
        E.GPU,

        CASE
            WHEN TRY_CONVERT(BIGINT, E.PresentDistrictID) IS NULL
            THEN N''
            ELSE PD.DistrictName
        END AS PresentDistrict,

        CASE
            WHEN TRY_CONVERT(BIGINT, E.PresentBlockID) IS NULL
            THEN N''
            ELSE PB.BlockName
        END AS PresentBlock,

        CASE
            WHEN TRY_CONVERT(BIGINT, E.PresentGPUID) IS NULL
            THEN N''
            ELSE PG.GPUName
        END AS PresentGPU,

        E.HouseNo,
        CONVERT(NVARCHAR(30),
            TRY_CONVERT(BIGINT, E.PinNumber)) AS PinNumber,
        E.SameAsPermanentAddress,

        -- Contact details
        E.ContactNumber,
        E.AlternateMobileNumber,
        E.AdditionalContactPerson,
        E.AdditionalContactNumber,

        -- Identity
        CONVERT(NVARCHAR(30),
            TRY_CONVERT(BIGINT, E.AadhaarNumber)) AS AadhaarNumber,
        E.ResidencyStatus,
        E.DocumentType,
        E.DocumentNumber,
        E.IdProofNumber,
        E.VoterEPIC,

        -- Education and employment
        E.Education,
        E.InstituteSchool,
        E.Occupation,
        E.PlaceOfEmployment,
        E.CumulativeAnnualIncome,

        -- Household
        E.HouseType,
        E.NumberOfFamilyMembers,
        ISNULL(F.Facilities, N'') AS Facilities,
        E.AccessibilityFacilityDetails,
        E.LanguageSpokenAtHome,

        -- Disability
        CASE
            WHEN TRY_CONVERT(BIGINT, E.DisabilityTypeID) IS NULL
            THEN N''
            ELSE DT.Name
        END AS Disability,

        E.DisabilityPercentage,
        E.CertificateType,
        E.CertificatePlaceOfIssue,
        TRY_CONVERT(DATETIME2,
            E.CertificateIssueDate) AS CertificateIssueDate,
        TRY_CONVERT(DATETIME2,
            E.CertificateValidTill) AS CertificateValidTill,
        E.UDIDNo,

        -- Aids and appliances
        ISNULL(AA.AidsAndAppliances, N'') AS AidsAndAppliances,

        -- Pension
        E.PensionReceiving,

        CASE
            WHEN TRY_CONVERT(BIGINT, E.PensionSchemeID) IS NULL
            THEN N''
            ELSE PS.Name
        END AS PensionScheme,

        TRY_CONVERT(INT, E.PensionSince) AS PensionSince,

        -- Medical details
        E.AssociatedMedicalProblem,
        TRY_CONVERT(INT,
            E.MedicalProblemSince) AS MedicalProblemSince,

        -- Services and benefits
        ISNULL(SR.ServiceReceiving, N'') AS ServiceReceiving,
        ISNULL(OB.OtherBenefits, N'') AS OtherBenefits,

        -- Caregiver
        E.Caregiver,

        CASE
            WHEN TRY_CONVERT(BIGINT, E.CaregiverTypeID) IS NULL
            THEN N''
            ELSE CT.Name
        END AS CaregiverType,

        E.CaregiverName,
        E.CaregiverSalary,
        E.SubmittedBy

    FROM #ExportData E

    LEFT JOIN dbo.utblMstCaregiverTypes CT
        ON CT.CaregiverTypeID =
            TRY_CONVERT(BIGINT, E.CaregiverTypeID)

    LEFT JOIN dbo.utblMstDisabilityTypes DT
        ON DT.DisabilityTypeID =
            TRY_CONVERT(BIGINT, E.DisabilityTypeID)

    LEFT JOIN dbo.utblMstPensionSchemes PS
        ON PS.PensionSchemeID =
            TRY_CONVERT(BIGINT, E.PensionSchemeID)

    LEFT JOIN dbo.utblMstDistricts PD
        ON PD.DistrictID =
            TRY_CONVERT(BIGINT, E.PresentDistrictID)

    LEFT JOIN dbo.utblMstBlocks PB
        ON PB.BlockID =
            TRY_CONVERT(BIGINT, E.PresentBlockID)

    LEFT JOIN dbo.utblMstGPUs PG
        ON PG.GPUID =
            TRY_CONVERT(BIGINT, E.PresentGPUID)

    -- Facilities at home
    OUTER APPLY
    (
        SELECT STRING_AGG(
            CAST(ISNULL(J.[value], N'') AS NVARCHAR(MAX)),
            N', '
        ) WITHIN GROUP
        (
            ORDER BY TRY_CONVERT(INT, J.[key])
        ) AS Facilities
        FROM OPENJSON(E.FacilitiesAtHome) J
    ) F

    -- Aids and appliances
    OUTER APPLY
    (
        SELECT STRING_AGG(
            CAST(ISNULL(J.[value], N'') AS NVARCHAR(MAX)),
            N', '
        ) WITHIN GROUP
        (
            ORDER BY TRY_CONVERT(INT, J.[key])
        ) AS AidsAndAppliances
        FROM OPENJSON(E.AidsAndAppliances) J
    ) AA

    -- Services receiving
    OUTER APPLY
    (
        SELECT STRING_AGG(
            CAST(ISNULL(M.Name, N'') AS NVARCHAR(MAX)),
            N', '
        ) WITHIN GROUP
        (
            ORDER BY TRY_CONVERT(INT, J.[key])
        ) AS ServiceReceiving
        FROM OPENJSON(E.ServicesReceiving) J
        INNER JOIN dbo.utblMstServices M
            ON M.ServiceID = TRY_CONVERT(BIGINT, J.[value])
    ) SR

    -- Other benefits
    OUTER APPLY
    (
        SELECT STRING_AGG(
            CAST(BN.Benefit AS NVARCHAR(MAX)),
            N', '
        ) WITHIN GROUP
        (
            ORDER BY TRY_CONVERT(INT, J.[key])
        ) AS OtherBenefits
        FROM OPENJSON(E.OtherBenefits) J
        CROSS APPLY
        (
            SELECT TOP (1)
                P.[value] AS Benefit
            FROM OPENJSON(
                CASE
                    WHEN J.[type] = 5 THEN J.[value]
                    ELSE N'{}'
                END
            ) P
            WHERE LOWER(P.[key]) = N'benefit'
        ) BN
        WHERE NULLIF(LTRIM(RTRIM(BN.Benefit)), N'') IS NOT NULL
    ) OB;

END;
GO

-- =============================================
-- Author:		Amir Dahal
-- Create date: 27 August, 2026
-- Description:	Get Stats Highlight
-- =============================================
CREATE OR ALTER PROCEDURE [dbo].[udspGetStatsHighlight]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        (SELECT COUNT(*)
         FROM dbo.utblMstSurveys) AS Surveys,

        (SELECT COUNT(*)
         FROM dbo.utblMstDistricts) AS Districts,

        (SELECT COUNT(*)
         FROM dbo.utblMstBlocks) AS Blocks,

        (SELECT COUNT(*)
         FROM dbo.utblMstGPUs) AS GPUs,

		roleCounts.Admins,
        roleCounts.Inspectors,
        roleCounts.SWOs,
        roleCounts.HQOfficials,

        (SELECT COUNT(*)
         FROM dbo.utblFormBuilderApplications
		 WHERE ([Status] <> 0 AND [Status] <> 2)
		 ) AS BeneficiaryRecords

    FROM
    (
        SELECT
            COUNT(CASE
                WHEN r.Name IN ('Admin', 'Platform Admin') THEN 1
            END) AS Admins,

            COUNT(CASE
                WHEN r.Name IN ('Inspectors', 'Platform Inspectors') THEN 1
            END) AS Inspectors,

            COUNT(CASE
                WHEN r.Name IN ('SWO', 'Platform SWO') THEN 1
            END) AS SWOs,

            COUNT(CASE
                WHEN r.Name IN ('HQ Official', 'Platform HQ Official') THEN 1
            END) AS HQOfficials

        -- Officers and their roles as synced from Sikkim GO (the workflow directory)
        FROM dbo.utblWfUsers u
        INNER JOIN dbo.utblWfUserRoles ur
            ON ur.UserId = u.Id
        INNER JOIN dbo.utblWfRoles r
            ON r.Id = ur.RoleId AND r.IsActive = 1

        WHERE u.IsActive = 1
    ) roleCounts;
END
GO
