/*
    Renames the platform's role names to the prefixed names created on Sikkim GO for the
    "platform-services" client ("Admin" -> "Platform Admin", "DC" -> "Platform DC", ...).
    Super Admin and Citizen are not prefixed and are left alone.

    Updates every place that stores a role by name:
      - workflow graphs (all versions, so running instances keep working): every "...Roles":[...] array
        (assign/reassign/afterEndActions roles, allowedRoles, receiptVerifierRoles, officerRoles, transfer roles ...)
      - open and past workflow tasks (utblWfTasks.AssignedRoles) and transfer requests (ApproverRoles)
      - report forms (utblFormBuilderFormDefinitions.OfficerRoles)
      - workflow directory roles (utblWfRoles), so the next directory sync matches them by name and keeps assignments
      - local Identity roles (AspNetRoles), menu fallback roles, role permission defaults, dashboard roles

    Node names, form choices and history (audit log, outbox) are not touched.
    A rename is skipped when the prefixed name already exists in that table.
    Safe to re-run. Run on each environment, then run a directory sync (Workflows -> Directory -> Sync).

    Remember the config: ATOGRegistration.Api appsettings "ApplicationVisibility:AllApplicationsRoles".
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

DECLARE @Prefix NVARCHAR(50) = N'Platform ';

DECLARE @Map TABLE (OldName NVARCHAR(256) PRIMARY KEY, NewName NVARCHAR(256) NOT NULL);
INSERT @Map (OldName, NewName)
SELECT v.Name, @Prefix + v.Name
FROM (VALUES
    (N'Admin'), (N'DC'), (N'DEO'), (N'HOD'), (N'HQ Official'), (N'Inspectors'), (N'Marriage Officer'),
    (N'Operator'), (N'Principal'), (N'RC'), (N'RI'), (N'RO'), (N'RS'), (N'SDM'), (N'SWO')) v(Name);

BEGIN TRAN;

------------------------------------------------------------------------------------------------------------------
-- 1. Workflow graphs: rewrite the values inside each "...roles":[ ... ] array (role arrays hold only strings).
------------------------------------------------------------------------------------------------------------------
DECLARE @Id UNIQUEIDENTIFIER, @Json NVARCHAR(MAX), @New NVARCHAR(MAX), @Pos INT, @Start INT, @End INT, @Seg NVARCHAR(MAX);
DECLARE @Key NVARCHAR(20) = N'roles"';   -- collation is case-insensitive: matches allowedRoles" etc. too
DECLARE @GraphsChanged INT = 0;

DECLARE graphs CURSOR LOCAL FAST_FORWARD FOR
    SELECT Id, DefinitionJson FROM utblWfDefinitions WHERE DefinitionJson LIKE N'%roles"%';
OPEN graphs;
FETCH NEXT FROM graphs INTO @Id, @Json;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @New = @Json;
    SET @Pos = 1;
    WHILE 1 = 1
    BEGIN
        SET @Start = CHARINDEX(@Key, @New, @Pos);
        IF @Start = 0 BREAK;

        -- Skip ':' and whitespace (some older graphs are stored pretty-printed); only an array is rewritten
        SET @Start = @Start + LEN(@Key);
        WHILE SUBSTRING(@New, @Start, 1) IN (N' ', N':', NCHAR(9), NCHAR(10), NCHAR(13)) SET @Start += 1;
        IF SUBSTRING(@New, @Start, 1) <> N'['
        BEGIN
            SET @Pos = @Start;
            CONTINUE;
        END
        SET @Start += 1;
        SET @End = CHARINDEX(N']', @New, @Start);
        IF @End = 0 BREAK;

        -- The array holds only strings, so a quoted "Old" is always a whole value
        SET @Seg = SUBSTRING(@New, @Start, @End - @Start);
        SELECT @Seg = REPLACE(@Seg, N'"' + OldName + N'"', N'"' + NewName + N'"') FROM @Map;

        SET @New = STUFF(@New, @Start, @End - @Start, @Seg);
        SET @Pos = @Start + DATALENGTH(@Seg) / 2 + 1;
    END

    IF @New <> @Json COLLATE Latin1_General_BIN2
    BEGIN
        UPDATE utblWfDefinitions SET DefinitionJson = @New WHERE Id = @Id;
        SET @GraphsChanged += 1;
    END

    FETCH NEXT FROM graphs INTO @Id, @Json;
END
CLOSE graphs;
DEALLOCATE graphs;

------------------------------------------------------------------------------------------------------------------
-- 2. "|A|B|" lists: workflow tasks, transfer requests, report forms (twice, for a repeated name).
------------------------------------------------------------------------------------------------------------------
DECLARE @Old NVARCHAR(256), @Nm NVARCHAR(256);
DECLARE @TasksChanged INT = 0, @TransfersChanged INT = 0, @FormsChanged INT = 0, @MenusChanged INT = 0;

DECLARE names CURSOR LOCAL FAST_FORWARD FOR SELECT OldName, NewName FROM @Map;
OPEN names;
FETCH NEXT FROM names INTO @Old, @Nm;
WHILE @@FETCH_STATUS = 0
BEGIN
    UPDATE utblWfTasks
    SET AssignedRoles = REPLACE(REPLACE(AssignedRoles, N'|' + @Old + N'|', N'|' + @Nm + N'|'), N'|' + @Old + N'|', N'|' + @Nm + N'|')
    WHERE AssignedRoles LIKE N'%|' + @Old + N'|%';
    SET @TasksChanged += @@ROWCOUNT;

    UPDATE utblWfTransferRequests
    SET ApproverRoles = REPLACE(REPLACE(ApproverRoles, N'|' + @Old + N'|', N'|' + @Nm + N'|'), N'|' + @Old + N'|', N'|' + @Nm + N'|')
    WHERE ApproverRoles LIKE N'%|' + @Old + N'|%';
    SET @TransfersChanged += @@ROWCOUNT;

    UPDATE utblFormBuilderFormDefinitions
    SET OfficerRoles = REPLACE(REPLACE(OfficerRoles, N'|' + @Old + N'|', N'|' + @Nm + N'|'), N'|' + @Old + N'|', N'|' + @Nm + N'|')
    WHERE OfficerRoles LIKE N'%|' + @Old + N'|%';
    SET @FormsChanged += @@ROWCOUNT;

    -- Menu fallback roles are comma separated ("Admin, Super Admin"): normalise to ",A,B," then rewrite
    UPDATE utblAppMenuItems
    SET FallbackRoles = SUBSTRING(x.Fixed, 2, LEN(x.Fixed) - 2)
    FROM utblAppMenuItems
    CROSS APPLY (SELECT REPLACE(REPLACE(N',' + REPLACE(REPLACE(FallbackRoles, N', ', N','), N' ,', N',') + N',',
                         N',' + @Old + N',', N',' + @Nm + N','), N',' + @Old + N',', N',' + @Nm + N',') AS Fixed) x
    WHERE N',' + REPLACE(REPLACE(FallbackRoles, N', ', N','), N' ,', N',') + N',' LIKE N'%,' + @Old + N',%';
    SET @MenusChanged += @@ROWCOUNT;

    FETCH NEXT FROM names INTO @Old, @Nm;
END
CLOSE names;
DEALLOCATE names;

------------------------------------------------------------------------------------------------------------------
-- 3. Single role names.
------------------------------------------------------------------------------------------------------------------
-- Workflow directory: the next sync upserts by name, so renamed rows keep their user assignments.
UPDATE r SET Name = m.NewName
FROM utblWfRoles r JOIN @Map m ON r.Name = m.OldName
WHERE NOT EXISTS (SELECT 1 FROM utblWfRoles x WHERE x.Name = m.NewName);
DECLARE @WfRolesChanged INT = @@ROWCOUNT;

-- Local Identity roles (ids kept, so user-role links and utblDashboardRoles stay valid).
UPDATE r SET Name = m.NewName, NormalizedName = UPPER(m.NewName), ConcurrencyStamp = LOWER(CONVERT(NVARCHAR(36), NEWID()))
FROM AspNetRoles r JOIN @Map m ON r.NormalizedName = UPPER(m.OldName)
WHERE NOT EXISTS (SELECT 1 FROM AspNetRoles x WHERE x.NormalizedName = UPPER(m.NewName));
DECLARE @IdentityRolesChanged INT = @@ROWCOUNT;

-- Role permission defaults (unique per role + group).
UPDATE d SET RoleName = m.NewName
FROM utblAppRoleDefaultGroups d JOIN @Map m ON d.RoleName = m.OldName
WHERE NOT EXISTS (SELECT 1 FROM utblAppRoleDefaultGroups x WHERE x.RoleName = m.NewName AND x.GroupID = d.GroupID);
DELETE d FROM utblAppRoleDefaultGroups d JOIN @Map m ON d.RoleName = m.OldName;   -- leftovers were duplicates
DECLARE @DefaultsLeft INT = (SELECT COUNT(*) FROM utblAppRoleDefaultGroups d JOIN @Map m ON d.RoleName = m.NewName);

-- Dashboards shared with roles (key = dashboard + role).
UPDATE d SET Role = m.NewName
FROM dashboard.Roles d JOIN @Map m ON d.Role = m.OldName
WHERE NOT EXISTS (SELECT 1 FROM dashboard.Roles x WHERE x.DashboardID = d.DashboardID AND x.Role = m.NewName);
DELETE d FROM dashboard.Roles d JOIN @Map m ON d.Role = m.OldName;
DECLARE @DashboardRoles INT = (SELECT COUNT(*) FROM dashboard.Roles d JOIN @Map m ON d.Role = m.NewName);

COMMIT;

SELECT @GraphsChanged AS WorkflowVersionsUpdated, @TasksChanged AS TaskRowsUpdated, @TransfersChanged AS TransferRowsUpdated,
       @FormsChanged AS ReportFormRowsUpdated, @MenusChanged AS MenuRowsUpdated, @WfRolesChanged AS WorkflowRolesRenamed,
       @IdentityRolesChanged AS IdentityRolesRenamed, @DefaultsLeft AS PrefixedRoleDefaults, @DashboardRoles AS PrefixedDashboardRoles;
