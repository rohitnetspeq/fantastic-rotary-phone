/*
    DEMO ONLY: roles and users for running samples 10–14 (docs/workflow-samples) end to end. Do not run in production.

        Land / property registration (samples 10, 13, 14)   RO, RI, RC, SDM, DC, RS      district officers
        Marriage certificate (sample 11)                    Operator, Marriage Officer   district officers
        Teaching staff leave (sample 12)                    HOD, Principal, DEO          state; HODs posted in a department

    Every user signs in with password Demo@123. For each user, the script:
      - adds the role (AspNetRoles) and the user (AspNetUsers, AspNetUserRoles);
      - gives the user the page permissions the existing SWO / Inspectors users have (utblAppUserPermissions), and gives RO
        LandRecords.UpdateDatabase (sample 13's own endpoint);
      - maps zones (utblOfficialZoneMappings): district officers to the demo district, applicants to each of its blocks;
      - for sample 12, adds the departments and designations (utblWfOrgUnits / utblWfDesignations) and user postings.
    Applicants use the Inspectors role, the role that fills application forms here. In the form, pick the demo district,
    because steps limited to a district go to the officers mapped to the application's district ("district" field).

    Sample 12 routes (the Condition "Which approval route?"):
      demo.teacher.eng  English, Asst. Professor  → department route: demo.hod.eng → demo.principal
      demo.teacher.lep  Lepcha, Asst. Professor   → department route: demo.hod.lep → demo.principal
      demo.vp           English, Vice Principal   → designation route (wins over department): demo.principal → demo.deo
      demo.teacher.phy  Physics                   → no route: Super Admin is told and routes it by hand
      any of them with employee code EMP-0001 or EMP-0002 in the form → employee route: demo.principal
    The leave form needs fields leaveType (CL/ML/SL), employeeType (AdHoc/Contractual/Probation/Regular) and employeeCode.

    Rerunnable: existing roles, users, mappings, permissions and postings are kept; only missing ones are added.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON; -- AspNetRoles / AspNetUsers have filtered indexes (sqlcmd defaults to OFF)
SET XACT_ABORT ON;

-- Demo district: NULL takes the first active district
DECLARE @DemoDistrictID bigint = NULL;
-- ASP.NET Identity v3 hash (PBKDF2-HMACSHA512, 100,000 iterations) of Demo@123
DECLARE @PasswordHash nvarchar(max) = N'AQAAAAIAAYagAAAAEF1PKpx+E7igbyHE2T56WxiV6srRxY+fmSk0dZK/zfKFICM8RA1oO02PEANOqeBQAg==';
DECLARE @GrantedBy nvarchar(128) = N'demo-seed';

IF @DemoDistrictID IS NULL
    SELECT TOP 1 @DemoDistrictID = DistrictID FROM utblMstDistricts WHERE IsActive = 1 ORDER BY DistrictID;
IF @DemoDistrictID IS NULL BEGIN RAISERROR('No active district exists to map the demo officers to.', 16, 1); RETURN; END
IF NOT EXISTS (SELECT 1 FROM utblMstBlocks WHERE DistrictID = @DemoDistrictID AND IsActive = 1)
    PRINT 'Warning: the demo district has no active blocks, so the demo applicants get no zone and see no applications in lists.';

-- ------------------------------------------------------------------ who
-- Kind: O = officer (SWO's page permissions), A = applicant (Inspectors' page permissions)
-- Zone: D = the demo district, B = every block of the demo district, NULL = state (no zone)
DECLARE @Users TABLE (UserName nvarchar(256) PRIMARY KEY, ProfileName nvarchar(200), RoleName nvarchar(256), Kind char(1),
                      Zone char(1) NULL, UnitCode nvarchar(50) NULL, DesignationCode nvarchar(50) NULL);
INSERT INTO @Users VALUES
    -- Land / property registration (samples 10, 13, 14)
    (N'demo.ro',        N'Demo RO',                       N'RO',               'O', 'D', NULL,  NULL),
    (N'demo.ri',        N'Demo RI',                       N'RI',               'O', 'D', NULL,  NULL),
    (N'demo.rc',        N'Demo RC',                       N'RC',               'O', 'D', NULL,  NULL),
    (N'demo.sdm',       N'Demo SDM',                      N'SDM',              'O', 'D', NULL,  NULL),
    (N'demo.dc',        N'Demo DC',                       N'DC',               'O', 'D', NULL,  NULL),
    (N'demo.rs',        N'Demo RS',                       N'RS',               'O', 'D', NULL,  NULL),
    (N'demo.land',      N'Demo Land Applicant',           N'Inspectors',       'A', 'B', NULL,  NULL),
    -- Marriage certificate (sample 11)
    (N'demo.operator',  N'Demo Operator',                 N'Operator',         'O', 'D', NULL,  NULL),
    (N'demo.mo',        N'Demo Marriage Officer',         N'Marriage Officer', 'O', 'D', NULL,  NULL),
    (N'demo.marriage',  N'Demo Marriage Applicant',       N'Inspectors',       'A', 'B', NULL,  NULL),
    -- Teaching staff leave (sample 12)
    (N'demo.hod.eng',   N'Demo HOD English',              N'HOD',              'O', NULL, N'ENG', N'HOD'),
    (N'demo.hod.lep',   N'Demo HOD Lepcha',               N'HOD',              'O', NULL, N'LEP', N'HOD'),
    (N'demo.principal', N'Demo Principal',                N'Principal',        'O', NULL, NULL,   N'PRIN'),
    (N'demo.deo',       N'Demo District Education Officer', N'DEO',            'O', NULL, NULL,   N'DEO'),
    (N'demo.teacher.eng', N'Demo Teacher (English)',      N'Inspectors',       'A', 'B', N'ENG', N'AP'),
    (N'demo.teacher.lep', N'Demo Teacher (Lepcha)',       N'Inspectors',       'A', 'B', N'LEP', N'AP'),
    (N'demo.vp',        N'Demo Vice Principal',           N'Inspectors',       'A', 'B', N'ENG', N'VP'),
    (N'demo.teacher.phy', N'Demo Teacher (Physics)',      N'Inspectors',       'A', 'B', N'PHY', N'AP');

-- The page permissions the existing SWO (officers) and Inspectors (applicants) users have
DECLARE @Permissions TABLE (Kind char(1), PermissionKey varchar(128));
INSERT INTO @Permissions (Kind, PermissionKey)
SELECT 'O', k FROM (VALUES ('Applications.Read'), ('Applications.Write'), ('Dashboard.User.Read'), ('Dashboard.User.Write'),
    ('DataProvider.Read'), ('Files.Read'), ('Files.Write'), ('FormBuilder.Read'), ('FormSubmissions.Read'),
    ('FormSubmissions.Write'), ('Master.Read'), ('Official.Read'), ('Profile.Read')) v(k)
UNION ALL
SELECT 'A', k FROM (VALUES ('Applications.Read'), ('Applications.Write'), ('Dashboard.User.Read'), ('Dashboard.User.Write'),
    ('DataProvider.Read'), ('Files.Delete'), ('Files.Read'), ('Files.Write'), ('FormBuilder.Read'), ('FormSubmissions.Read'),
    ('FormSubmissions.Write'), ('Master.Read'), ('Official.Read'), ('Profile.Read')) v(k);

BEGIN TRANSACTION;

-- ------------------------------------------------------------------ roles
INSERT INTO AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp)
SELECT LOWER(CONVERT(nvarchar(450), NEWID())), r.RoleName, UPPER(r.RoleName), CONVERT(nvarchar(max), NEWID())
FROM (SELECT DISTINCT RoleName FROM @Users) r
WHERE NOT EXISTS (SELECT 1 FROM AspNetRoles x WHERE x.NormalizedName = UPPER(r.RoleName));
PRINT CONCAT('Roles added: ', @@ROWCOUNT);

-- ------------------------------------------------------------------ users
INSERT INTO AspNetUsers (Id, IsActive, ProfileName, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,
                         PasswordHash, SecurityStamp, ConcurrencyStamp, PhoneNumber, PhoneNumberConfirmed, TwoFactorEnabled,
                         LockoutEnd, LockoutEnabled, AccessFailedCount)
SELECT LOWER(CONVERT(nvarchar(450), NEWID())), 1, u.ProfileName, u.UserName, UPPER(u.UserName), u.UserName + N'@demo.local',
       UPPER(u.UserName + N'@demo.local'), 1, @PasswordHash, REPLACE(CONVERT(nvarchar(36), NEWID()), N'-', N''),
       CONVERT(nvarchar(max), NEWID()), NULL, 0, 0, NULL, 1, 0
FROM @Users u
WHERE NOT EXISTS (SELECT 1 FROM AspNetUsers x WHERE x.NormalizedUserName = UPPER(u.UserName));
PRINT CONCAT('Users added: ', @@ROWCOUNT);

DECLARE @Ids TABLE (UserName nvarchar(256) PRIMARY KEY, UserId nvarchar(450));
INSERT INTO @Ids SELECT u.UserName, x.Id FROM @Users u JOIN AspNetUsers x ON x.NormalizedUserName = UPPER(u.UserName);

INSERT INTO AspNetUserRoles (UserId, RoleId)
SELECT i.UserId, r.Id
FROM @Users u JOIN @Ids i ON i.UserName = u.UserName JOIN AspNetRoles r ON r.NormalizedName = UPPER(u.RoleName)
WHERE NOT EXISTS (SELECT 1 FROM AspNetUserRoles x WHERE x.UserId = i.UserId AND x.RoleId = r.Id);
PRINT CONCAT('Role assignments added: ', @@ROWCOUNT);

-- ------------------------------------------------------------------ page permissions
INSERT INTO utblAppUserPermissions (UserId, PermissionKey, GrantedBy, GrantedAt)
SELECT p.UserId, p.PermissionKey, @GrantedBy, GETDATE()
FROM (
    SELECT i.UserId, k.PermissionKey
    FROM @Users u JOIN @Ids i ON i.UserName = u.UserName JOIN @Permissions k ON k.Kind = u.Kind
    UNION
    -- Sample 13: the "Database updated" button posts to api/land-records/update-database
    SELECT i.UserId, 'LandRecords.UpdateDatabase' FROM @Ids i WHERE i.UserName = N'demo.ro'
) p
WHERE NOT EXISTS (SELECT 1 FROM utblAppUserPermissions x WHERE x.UserId = p.UserId AND x.PermissionKey = p.PermissionKey);
PRINT CONCAT('Permissions added: ', @@ROWCOUNT);

-- ------------------------------------------------------------------ zones
INSERT INTO utblOfficialZoneMappings (OfficialID, ZoneLevel, DistrictID, BlockID, GPUID, LastUpdatedBy, TransDate)
SELECT i.UserId, 1, @DemoDistrictID, NULL, NULL, @GrantedBy, GETUTCDATE()
FROM @Users u JOIN @Ids i ON i.UserName = u.UserName
WHERE u.Zone = 'D'
  AND NOT EXISTS (SELECT 1 FROM utblOfficialZoneMappings x WHERE x.OfficialID = i.UserId AND x.ZoneLevel = 1 AND x.DistrictID = @DemoDistrictID);
PRINT CONCAT('District mappings added: ', @@ROWCOUNT);

-- Applicants: block level, as the existing Inspectors (lists show them the applications of their blocks)
INSERT INTO utblOfficialZoneMappings (OfficialID, ZoneLevel, DistrictID, BlockID, GPUID, LastUpdatedBy, TransDate)
SELECT i.UserId, 2, NULL, b.BlockID, NULL, @GrantedBy, GETUTCDATE()
FROM @Users u JOIN @Ids i ON i.UserName = u.UserName
CROSS JOIN utblMstBlocks b
WHERE u.Zone = 'B' AND b.DistrictID = @DemoDistrictID AND b.IsActive = 1
  AND NOT EXISTS (SELECT 1 FROM utblOfficialZoneMappings x WHERE x.OfficialID = i.UserId AND x.ZoneLevel = 2 AND x.BlockID = b.BlockID);
PRINT CONCAT('Block mappings added: ', @@ROWCOUNT);

-- ------------------------------------------------------------------ organisation (sample 12)
-- Codes match the sample's Condition: applicant.unit in (ENG, LEP, LIM), applicant.designation in (VP).
-- The lists are masters (Admin → Masters → Master lists: department, designation); the workflow's copy below is linked to
-- them by code on the next sync (Jurisdictions → Sync values, the Postings tab, or the background worker).
IF EXISTS (SELECT 1 FROM utblMstLists WHERE Code = N'department')
    INSERT INTO utblMstListItems (ListID, ParentItemID, ParentMasterItemID, Code, Name, AttributesJson, SortOrder, IsActive, LastUpdatedBy, TransDate)
    SELECT l.ListID, NULL, NULL, v.Code, v.Name, NULL, v.SortOrder, 1, N'Demo', GETDATE()
    FROM (VALUES (N'ENG', N'English', 10), (N'LEP', N'Lepcha', 20), (N'LIM', N'Limbu', 30), (N'PHY', N'Physics', 40)) v(Code, Name, SortOrder)
    CROSS JOIN utblMstLists l
    WHERE l.Code = N'department' AND NOT EXISTS (SELECT 1 FROM utblMstListItems x WHERE x.ListID = l.ListID AND x.Code = v.Code);
IF EXISTS (SELECT 1 FROM utblMstLists WHERE Code = N'designation')
    INSERT INTO utblMstListItems (ListID, ParentItemID, ParentMasterItemID, Code, Name, AttributesJson, SortOrder, IsActive, LastUpdatedBy, TransDate)
    SELECT l.ListID, NULL, NULL, v.Code, v.Name, CONCAT(N'{"level": ', v.Level, N'}'), v.SortOrder, 1, N'Demo', GETDATE()
    FROM (VALUES (N'AP', N'Assistant Professor', 3, 10), (N'HOD', N'Head of Department', 6, 20), (N'VP', N'Vice Principal', 8, 30),
                 (N'PRIN', N'Principal', 9, 40), (N'DEO', N'District Education Officer', 10, 50)) v(Code, Name, Level, SortOrder)
    CROSS JOIN utblMstLists l
    WHERE l.Code = N'designation' AND NOT EXISTS (SELECT 1 FROM utblMstListItems x WHERE x.ListID = l.ListID AND x.Code = v.Code);

INSERT INTO utblWfOrgUnits (Code, Name, Kind, ParentId, SortOrder, IsActive, CreatedOn)
SELECT v.Code, v.Name, N'Department', NULL, v.SortOrder, 1, GETUTCDATE()
FROM (VALUES (N'ENG', N'English', 10), (N'LEP', N'Lepcha', 20), (N'LIM', N'Limbu', 30), (N'PHY', N'Physics', 40)) v(Code, Name, SortOrder)
WHERE NOT EXISTS (SELECT 1 FROM utblWfOrgUnits x WHERE x.Code = v.Code);
PRINT CONCAT('Departments added: ', @@ROWCOUNT);

INSERT INTO utblWfDesignations (Code, Name, Level, SortOrder, IsActive, CreatedOn)
SELECT v.Code, v.Name, v.Level, v.SortOrder, 1, GETUTCDATE()
FROM (VALUES (N'AP', N'Assistant Professor', 3, 10), (N'HOD', N'Head of Department', 6, 20), (N'VP', N'Vice Principal', 8, 30),
             (N'PRIN', N'Principal', 9, 40), (N'DEO', N'District Education Officer', 10, 50)) v(Code, Name, Level, SortOrder)
WHERE NOT EXISTS (SELECT 1 FROM utblWfDesignations x WHERE x.Code = v.Code);
PRINT CONCAT('Designations added: ', @@ROWCOUNT);

-- One primary posting per user who has none yet (an administrator's changes on Jurisdictions → Postings are kept)
INSERT INTO utblWfUserPostings (UserId, OrgUnitId, DesignationId, IsPrimary, CreatedById, CreatedOn)
SELECT i.UserId, ou.Id, d.Id, 1, NULL, GETUTCDATE()
FROM @Users u JOIN @Ids i ON i.UserName = u.UserName
LEFT JOIN utblWfOrgUnits ou ON ou.Code = u.UnitCode
LEFT JOIN utblWfDesignations d ON d.Code = u.DesignationCode
WHERE (u.UnitCode IS NOT NULL OR u.DesignationCode IS NOT NULL)
  AND NOT EXISTS (SELECT 1 FROM utblWfUserPostings x WHERE x.UserId = i.UserId);
PRINT CONCAT('Postings added: ', @@ROWCOUNT);

COMMIT TRANSACTION;

SELECT u.UserName, u.ProfileName, u.RoleName,
       CASE u.Zone WHEN 'D' THEN (SELECT DistrictName FROM utblMstDistricts WHERE DistrictID = @DemoDistrictID)
                   WHEN 'B' THEN CONCAT((SELECT DistrictName FROM utblMstDistricts WHERE DistrictID = @DemoDistrictID), N' (blocks)')
                   ELSE N'State' END AS Zone,
       u.UnitCode AS Department, u.DesignationCode AS Designation
FROM @Users u ORDER BY u.Kind DESC, u.RoleName, u.UserName;
PRINT 'Password for every demo user: Demo@123';
