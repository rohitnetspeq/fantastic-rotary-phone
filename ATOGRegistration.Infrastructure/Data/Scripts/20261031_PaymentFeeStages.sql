BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261031063102_AddPaymentCollectPoints'
)
BEGIN
    ALTER TABLE [utblPayTransactions] ADD [AutoSubmit] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261031063102_AddPaymentCollectPoints'
)
BEGIN
    ALTER TABLE [utblPayTransactions] ADD [StageKey] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261031063102_AddPaymentCollectPoints'
)
BEGIN
    CREATE TABLE [utblPayCollectPoints] (
        [Id] int NOT NULL IDENTITY,
        [ServiceCode] nvarchar(50) NOT NULL,
        [StageKey] nvarchar(100) NOT NULL,
        [Purpose] nvarchar(50) NOT NULL,
        [Mode] tinyint NOT NULL,
        [Label] nvarchar(200) NULL,
        [IsActive] bit NOT NULL,
        [CreatedById] nvarchar(450) NOT NULL,
        [CreatedOn] datetime2 NOT NULL DEFAULT (GETUTCDATE()),
        [LastModifiedById] nvarchar(450) NULL,
        [LastModifiedOn] datetime2 NULL,
        CONSTRAINT [PK_utblPayCollectPoints] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261031063102_AddPaymentCollectPoints'
)
BEGIN
    CREATE UNIQUE INDEX [IX_utblPayCollectPoints_ServiceCode_StageKey] ON [utblPayCollectPoints] ([ServiceCode], [StageKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261031063102_AddPaymentCollectPoints'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261031063102_AddPaymentCollectPoints', N'8.0.28');
END;
GO

COMMIT;
GO

