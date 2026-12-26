-- ATOG project-specific drill-down. Apply to the application database before enabling links.
-- Existing officer eligibility and classification logic is shared by the count and list.
-- Dependencies: published workflow tables, payments, and dbo.udfApplicationsInUserJurisdiction.
CREATE OR ALTER FUNCTION dbo.udfDashboardOfficerApplications
(
    @UserId NVARCHAR(450)
)
RETURNS TABLE
AS
RETURN
(
    WITH UserRoles AS
    (
        SELECT R.Name
        FROM dbo.utblWfUserRoles UR
        INNER JOIN dbo.utblWfRoles R
            ON R.Id = UR.RoleId
        INNER JOIN dbo.utblWfUsers U
            ON U.Id = UR.UserId
        WHERE UR.UserId = @UserId
          AND R.IsActive = 1
          AND U.IsActive = 1
    ),

    VisibleApplications AS
    (
        SELECT DISTINCT A.Id
        FROM dbo.utblFormBuilderApplications A
        INNER JOIN dbo.utblFormBuilderFormSubmissions F ON F.ApplicationId = A.Id
        WHERE (A.Status NOT IN (0, 10) OR A.CreatedById = @UserId)
          AND (A.CreatedById = @UserId OR EXISTS
          (SELECT 1 FROM dbo.udfApplicationsInUserJurisdiction(@UserId, NULL, 0, 0) V
           WHERE V.ApplicationId = A.Id))
    ),
    Covered AS
    (
        SELECT V.Id, V.LevelId, V.ExternalId
        FROM dbo.utblWfUserJurisdictions J
        JOIN dbo.utblWfJurisdictionValues V ON V.Id = J.ValueId
        WHERE J.UserId = @UserId
        UNION ALL
        SELECT V.Id, V.LevelId, V.ExternalId
        FROM dbo.utblWfJurisdictionValues V JOIN Covered C ON V.ParentId = C.Id
    ),
    CoveredZones AS
    (
        SELECT L.LegacyLevel, TRY_CONVERT(BIGINT,C.ExternalId) AS ZoneId
        FROM Covered C JOIN dbo.utblWfJurisdictionLevels L ON L.Id=C.LevelId
    ),

    -- Read nodes from each published workflow version
    WorkflowNodes AS
    (
        SELECT
            D.Id AS DefinitionId,
            N.NodeId,
            N.NodeType,
            N.NodeParams
        FROM dbo.utblWfDefinitions D
        CROSS APPLY OPENJSON(COALESCE(JSON_QUERY(D.DefinitionJson, '$.graph.nodes'), JSON_QUERY(D.DefinitionJson, '$.nodes')))
        WITH
        (
            NodeId NVARCHAR(100) '$.id',
            NodeType NVARCHAR(100) '$.type',
            NodeParams NVARCHAR(MAX) '$.params' AS JSON
        ) N
    ),

    -- Read configured actions instead of hardcoding node IDs
    WorkflowActions AS
    (
        SELECT
            N.DefinitionId,
            N.NodeId,
            A.ActionKey,
            A.ActionKind,
            A.DocumentMode,
            A.TransferRoles
        FROM WorkflowNodes N
        CROSS APPLY OPENJSON(N.NodeParams, '$.actions')
        WITH
        (
            ActionKey NVARCHAR(100) '$.key',
            ActionKind NVARCHAR(50) '$.kind',
            DocumentMode NVARCHAR(50) '$.document.mode',
            TransferRoles NVARCHAR(MAX)
                '$.transferTo.roles' AS JSON
        ) A
    ),

    -- Actionable officer tasks belonging to the two services
    PendingTasks AS
    (
        SELECT
            T.Id AS TaskId,
            T.InstanceId,
            T.NodeId,
            T.AssignedRoles,
            T.AssignedToId,
            T.CreatedOn,
            UR.Name AS OfficerRole,
            I.SubjectId,
            I.DefinitionId,
            I.ServiceId,
            S.Code AS ServiceCode,
            D.DefinitionJson

        FROM dbo.utblWfTasks T

        INNER JOIN dbo.utblWfInstances I
            ON I.Id = T.InstanceId

        INNER JOIN dbo.utblWfDefinitions D
            ON D.Id = I.DefinitionId

        INNER JOIN dbo.utblWfServices S
            ON S.Id = I.ServiceId

        INNER JOIN VisibleApplications V ON V.Id = I.SubjectId
        CROSS JOIN UserRoles UR
        WHERE UR.Name IN (N'ATOGRegistration TO', N'ATOGRegistration IA', N'ATOGRegistration DTO')
          AND T.Status IN (0, 1)

          -- Official review tasks only
          AND T.TaskType = 1
          AND T.ParentTaskId IS NULL
          AND I.CompletedOn IS NULL

          -- Tour Operator and Tour Guide services
          AND
          (
              D.Code IN
              (
                  'ADVENTURE_TOUR_OPERATOR_REGISTRATRION_WF',
                  'ADVENTURE_TOUR_GUIDE_REGISTRATRION_WF'
              )
              OR S.FormId IN
              (
                  '35725f74-e1cb-44d9-aa46-3bb0d8838b92',
                  '1ce33c4b-0394-4882-95c8-4cdf9382ec78'
              )
          )

          AND
          (
              -- Directly assigned or claimed by the officer
              (
                  T.AssignedToId = @UserId
                  AND
                  (
                      T.ClaimedById IS NULL
                      OR T.ClaimedById = @UserId
                  )
              )

              OR
              (
                  T.AssignedToId IS NULL
                  AND T.ClaimedById = @UserId
              )

              OR

              -- Unassigned tasks in the officer's eligible pool
              (
                  T.Status = 0
                  AND T.AssignedToId IS NULL
                  AND T.ClaimedById IS NULL

                  AND CHARINDEX(
                      '|' + UR.Name + '|',
                      ISNULL(T.AssignedRoles, '')
                  ) > 0

                  AND T.AssignedPermission IS NULL
                  AND (
                      (T.AssignedOrgUnits IS NULL AND T.AssignedDesignations IS NULL)
                      OR EXISTS (SELECT 1 FROM dbo.utblWfUserPostings P
                          WHERE P.UserId=@UserId
                          AND (T.AssignedOrgUnits IS NULL OR T.AssignedOrgUnits LIKE '%|' + CONVERT(NVARCHAR(20),P.OrgUnitId) + '|%')
                          AND (T.AssignedDesignations IS NULL OR T.AssignedDesignations LIKE '%|' + CONVERT(NVARCHAR(20),P.DesignationId) + '|%'))
                  )
                  AND (
                      (T.JurisdictionLevelId IS NULL AND T.ZoneLevel=0)
                      OR EXISTS (SELECT 1 FROM dbo.utblWfUserJurisdictions J WHERE J.UserId=@UserId AND J.ValueId IS NULL)
                      OR EXISTS (SELECT 1 FROM Covered C WHERE C.Id=T.JurisdictionValueId)
                      OR (T.JurisdictionLevelId IS NULL AND EXISTS (
                          SELECT 1 FROM CoveredZones Z WHERE
                          (T.ZoneLevel IN (1,2,3) AND Z.LegacyLevel=1 AND Z.ZoneId=T.DistrictID)
                          OR (T.ZoneLevel IN (2,3) AND Z.LegacyLevel=2 AND Z.ZoneId=T.BlockID)
                          OR (T.ZoneLevel=3 AND Z.LegacyLevel=3 AND Z.ZoneId=T.GPUID)))
                  )
              )
          )
    ),

    -- Handle transfers that retain the original task and node
    EligibleTasks AS
    (
        SELECT
            P.*,
            TR.TransferId,
            COALESCE(
                TR.TransferredOn,
                P.CreatedOn
            ) AS ArrivalOn

        FROM PendingTasks P

        OUTER APPLY
        (
            SELECT TOP (1)
                L.Id AS TransferId,
                L.PerformedOn AS TransferredOn,
                WA.TransferRoles

            FROM dbo.utblWfAuditLogs L

            LEFT JOIN WorkflowActions WA
                ON WA.DefinitionId = P.DefinitionId
                AND WA.NodeId = L.FromNodeId
                AND WA.ActionKey = L.ActionKey

            WHERE L.TaskId = P.TaskId
              AND L.InstanceId = P.InstanceId
              AND L.EventType = 'Transferred'

            ORDER BY L.PerformedOn DESC, L.Id DESC
        ) TR

        WHERE
        (
            -- Use transferred role when applicable
            (
                TR.TransferRoles IS NOT NULL

                AND EXISTS
                (
                    SELECT 1
                    FROM OPENJSON(TR.TransferRoles) R
                    WHERE R.value = P.OfficerRole
                )
            )

            OR

            -- Otherwise use the original assigned role
            (
                TR.TransferRoles IS NULL

                AND CHARINDEX(
                    '|' + P.OfficerRole + '|',
                    ISNULL(P.AssignedRoles, '')
                ) > 0
            )
        )
    ),

    -- Determine how each application reached its current task
    TaskHistory AS
    (
        SELECT
            T.*,

            H.Id AS PreviousTaskId,
            H.TaskType AS PreviousTaskType,
            H.AssignedRoles AS PreviousAssignedRoles,
            H.ActionKey AS PreviousAction,

            -- The immediately preceding task submitted
            -- an inspection report
            CASE WHEN EXISTS
            (
                SELECT 1
                FROM WorkflowActions WA
                WHERE WA.DefinitionId = T.DefinitionId
                  AND WA.NodeId = H.NodeId
                  AND WA.ActionKey = H.ActionKey
                  AND WA.ActionKind = 'wired'
                  AND WA.DocumentMode = 'required'

                  AND CHARINDEX(
                      '|' + N'ATOGRegistration IA' + '|',
                      ISNULL(H.AssignedRoles, '')
                  ) > 0
            )
            THEN 1 ELSE 0 END AS IsInspectionReportReceived,

            -- An IA report was successfully submitted earlier
            CASE WHEN EXISTS
            (
                SELECT 1
                FROM dbo.utblWfTasks HT

                INNER JOIN WorkflowActions WA
                    ON WA.DefinitionId = T.DefinitionId
                    AND WA.NodeId = HT.NodeId
                    AND WA.ActionKey = HT.ActionKey

                WHERE HT.InstanceId = T.InstanceId
                  AND HT.TaskType = 1
                  AND HT.Status = 3
                  AND HT.CompletedOn <= T.CreatedOn
                  AND HT.ParentTaskId IS NULL
                  AND WA.ActionKind = 'wired'
                  AND WA.DocumentMode = 'required'

                  AND CHARINDEX(
                      '|' + N'ATOGRegistration IA' + '|',
                      ISNULL(HT.AssignedRoles, '')
                  ) > 0
            )
            THEN 1 ELSE 0 END AS HasPreviousInspectionReport,

            -- Successful online payment associated with
            -- the workflow's relevant Wait for Event node
            CASE WHEN EXISTS
            (
                SELECT 1
                FROM WorkflowNodes WN

                INNER JOIN dbo.utblPayTransactions PT
                    ON PT.SubjectId = T.SubjectId
                    AND PT.ServiceCode = T.ServiceCode
                    AND PT.Purpose = JSON_VALUE(
                        WN.NodeParams,
                        '$.eventKey'
                    )

                WHERE WN.DefinitionId = T.DefinitionId
                  AND WN.NodeType = 'waitForEvent'
                  AND PT.Status = 2
                  AND PT.IsOffline = 0

                  AND
                  (
                      -- Payment wait task completed immediately
                      -- before the current officer task
                      (
                          H.TaskType = 3
                          AND H.NodeId = WN.NodeId
                      )

                      OR

                      -- Payment may have been received early
                      -- and the event node passed automatically
                      EXISTS
                      (
                          SELECT 1
                          FROM OPENJSON(
                              COALESCE(JSON_QUERY(T.DefinitionJson, '$.graph.connections'), JSON_QUERY(T.DefinitionJson, '$.connections'))
                          )
                          WITH
                          (
                              FromNode NVARCHAR(100) '$.from',
                              OutputKey NVARCHAR(100) '$.output',
                              ToNode NVARCHAR(100) '$.to'
                          ) C
                          WHERE C.FromNode = WN.NodeId
                            AND C.OutputKey = 'done'
                            AND C.ToNode = T.NodeId
                      )
                  )
            )
            THEN 1 ELSE 0 END AS IsPaymentVerification

        FROM EligibleTasks T

        OUTER APPLY
        (
            SELECT TOP (1)
                HT.Id,
                HT.TaskType,
                HT.NodeId,
                HT.AssignedRoles,
                HT.ActionKey

            FROM dbo.utblWfTasks HT

            WHERE HT.InstanceId = T.InstanceId
              AND HT.Id <> T.TaskId
              AND HT.Status = 3
              AND HT.ParentTaskId IS NULL
              AND HT.CompletedOn <= T.CreatedOn

            ORDER BY
                HT.CompletedOn DESC,
                HT.CreatedOn DESC,
                HT.Id DESC
        ) H


    ),

    ClassifiedApplications AS
    (
        SELECT
            SubjectId,
            OfficerRole,
            TaskId,
            ArrivalOn,

            CASE

                -- ========================================
                -- TO OFFICER
                -- ========================================

                WHEN OfficerRole = N'ATOGRegistration TO' THEN
                    CASE

                        -- DTO transferred its existing task to TO
                        WHEN TransferId IS NOT NULL
                          AND CHARINDEX(
                              '|' + N'ATOGRegistration DTO' + '|',
                              ISNULL(AssignedRoles, '')
                          ) > 0
                            THEN 'RETURNED_BY_DTO'

                        -- Citizen submitted corrections
                        WHEN PreviousTaskType = 2
                          AND PreviousAction = 'resubmit'
                            THEN 'RESUBMITTED_BY_CITIZEN'

                        -- DTO returned to the previous TO stage
                        WHEN CHARINDEX(
                            '|' + N'ATOGRegistration DTO' + '|',
                            ISNULL(PreviousAssignedRoles, '')
                        ) > 0
                            THEN 'RETURNED_BY_DTO'

                        -- IA submitted inspection report
                        WHEN IsInspectionReportReceived = 1
                            THEN 'INSPECTION_REPORT'

                        -- First submission or clarification from IA
                        WHEN PreviousTaskId IS NULL

                          OR CHARINDEX(
                              '|' + N'ATOGRegistration IA' + '|',
                              ISNULL(PreviousAssignedRoles, '')
                          ) > 0

                            THEN 'NEW_APPLICATION'

                        ELSE 'OTHER'

                    END

                -- ========================================
                -- IA OFFICER
                -- ========================================

                WHEN OfficerRole = N'ATOGRegistration IA' THEN
                    CASE

                        WHEN HasPreviousInspectionReport = 1
                            THEN 'RE_INSPECTION'

                        ELSE 'NEW_INSPECTION'

                    END

                -- ========================================
                -- DTO OFFICER
                -- ========================================

                WHEN OfficerRole = N'ATOGRegistration DTO' THEN
                    CASE

                        -- Resubmission takes priority,
                        -- including after payment
                        WHEN PreviousTaskType = 2
                          AND PreviousAction = 'resubmit'
                            THEN 'RESUBMITTED_BY_APPLICANT'

                        WHEN IsPaymentVerification = 1
                            THEN 'PAYMENT_VERIFICATION'

                        WHEN CHARINDEX(
                            '|' + N'ATOGRegistration TO' + '|',
                            ISNULL(PreviousAssignedRoles, '')
                        ) > 0
                            THEN 'RECEIVED_FROM_TO'

                        ELSE 'OTHER'

                    END

                ELSE 'OTHER'

            END AS DashboardCategory

        FROM TaskHistory
    ),

    -- Prevent duplicate application counts
    RankedApplications AS
    (
        SELECT
            SubjectId,
            OfficerRole,
            DashboardCategory,

            ROW_NUMBER() OVER
            (
                PARTITION BY SubjectId, OfficerRole
                ORDER BY ArrivalOn DESC, TaskId DESC
            ) AS RowNum

        FROM ClassifiedApplications
    )

    SELECT SubjectId AS ApplicationId, OfficerRole, DashboardCategory
    FROM RankedApplications
    WHERE RowNum = 1
);
GO

-- Existing contract: same parameter and nine count columns.
CREATE OR ALTER PROCEDURE dbo.udspGetDashboardOfficerStatistics
(
    @UserId NVARCHAR(450)
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TORole NVARCHAR(100) = 'ATOGRegistration TO';
    DECLARE @IARole NVARCHAR(100) = 'ATOGRegistration IA';
    DECLARE @DTORole NVARCHAR(100) = 'ATOGRegistration DTO';

    SELECT
        COUNT(CASE WHEN OfficerRole=@TORole AND DashboardCategory='NEW_APPLICATION' THEN 1 END) AS TONewApplicationsCount,
        COUNT(CASE WHEN OfficerRole=@TORole AND DashboardCategory='RETURNED_BY_DTO' THEN 1 END) AS TOReturnedByDTOCount,
        COUNT(CASE WHEN OfficerRole=@TORole AND DashboardCategory='INSPECTION_REPORT' THEN 1 END) AS TOInspectionReportCount,
        COUNT(CASE WHEN OfficerRole=@TORole AND DashboardCategory='RESUBMITTED_BY_CITIZEN' THEN 1 END) AS TOResubmittedByCitizenCount,
        COUNT(CASE WHEN OfficerRole=@IARole AND DashboardCategory='NEW_INSPECTION' THEN 1 END) AS IANewInspectionCount,
        COUNT(CASE WHEN OfficerRole=@IARole AND DashboardCategory='RE_INSPECTION' THEN 1 END) AS IAReInspectionCount,
        COUNT(CASE WHEN OfficerRole=@DTORole AND DashboardCategory='RECEIVED_FROM_TO' THEN 1 END) AS DTOReceivedFromTOCount,
        COUNT(CASE WHEN OfficerRole=@DTORole AND DashboardCategory='PAYMENT_VERIFICATION' THEN 1 END) AS DTOPaymentVerificationCount,
        COUNT(CASE WHEN OfficerRole=@DTORole AND DashboardCategory='RESUBMITTED_BY_APPLICANT' THEN 1 END) AS DTOResubmittedByApplicantCount
    FROM dbo.udfDashboardOfficerApplications(@UserId)
    OPTION (MAXRECURSION 32767);
END;
GO
