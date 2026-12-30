/*
    Drops the legacy, never-used utblFormBuilderWorkflow* tables. They are replaced by the ATOGRegistration.Workflow
    module tables (utblWf*). The entities were removed from ApplicationDBContext in the same change.

    Not an EF migration on purpose: the ApplicationDBContext migration snapshot is out of sync with the real
    schema, so a scaffolded migration would also recreate/alter unrelated tables.

    Safe to re-run. Aborts without changes if any table still contains rows.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @tables TABLE (Name sysname, DropOrder int);
INSERT INTO @tables VALUES
    ('utblFormBuilderWorkflowAuditLogs', 1),   -- children first: FKs to Instances
    ('utblFormBuilderWorkflowTasks', 2),
    ('utblFormBuilderWorkflowInstances', 3),   -- FK to Definitions
    ('utblFormBuilderWorkflowDefinitions', 4);

DECLARE @name sysname, @hasRows bit, @sql nvarchar(max);

-- Guard: refuse to drop anything if any existing table has data
DECLARE guard_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT Name FROM @tables WHERE OBJECT_ID('dbo.' + Name, 'U') IS NOT NULL;
OPEN guard_cursor;
FETCH NEXT FROM guard_cursor INTO @name;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @hasRows = CASE WHEN EXISTS (SELECT 1 FROM dbo.' + QUOTENAME(@name) + N') THEN 1 ELSE 0 END;';
    EXEC sp_executesql @sql, N'@hasRows bit OUTPUT', @hasRows = @hasRows OUTPUT;
    IF @hasRows = 1
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, 'Legacy workflow tables contain data. Nothing was dropped; review before removing.', 1;
    END;
    FETCH NEXT FROM guard_cursor INTO @name;
END;
CLOSE guard_cursor;
DEALLOCATE guard_cursor;

DECLARE drop_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT Name FROM @tables ORDER BY DropOrder;
OPEN drop_cursor;
FETCH NEXT FROM drop_cursor INTO @name;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'DROP TABLE IF EXISTS dbo.' + QUOTENAME(@name) + N';';
    EXEC sp_executesql @sql;
    FETCH NEXT FROM drop_cursor INTO @name;
END;
CLOSE drop_cursor;
DEALLOCATE drop_cursor;

COMMIT TRANSACTION;
