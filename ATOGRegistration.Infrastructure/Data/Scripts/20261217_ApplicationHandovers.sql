BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217060224_ApplicationHandovers'
)
BEGIN
    CREATE TABLE [utblAppHandovers] (
        [Id] uniqueidentifier NOT NULL,
        [ApplicationId] nvarchar(100) NOT NULL,
        [ApplicationNumber] nvarchar(100) NULL,
        [RequestedById] nvarchar(450) NOT NULL,
        [RequestedByName] nvarchar(200) NULL,
        [RequestedCscId] nvarchar(50) NULL,
        [FromUserId] nvarchar(450) NOT NULL,
        [MobileMasked] nvarchar(20) NULL,
        [CodeHash] nvarchar(64) NOT NULL,
        [ExpiresOn] datetime2 NOT NULL,
        [Attempts] int NOT NULL,
        [Status] tinyint NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [CompletedOn] datetime2 NULL,
        CONSTRAINT [PK_utblAppHandovers] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217060224_ApplicationHandovers'
)
BEGIN
    CREATE INDEX [IX_utblAppHandovers_ApplicationId_CreatedOn] ON [utblAppHandovers] ([ApplicationId], [CreatedOn]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217060224_ApplicationHandovers'
)
BEGIN
    CREATE INDEX [IX_utblAppHandovers_RequestedById_CreatedOn] ON [utblAppHandovers] ([RequestedById], [CreatedOn]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217060224_ApplicationHandovers'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261217060224_ApplicationHandovers', N'8.0.28');
END;
GO

COMMIT;
GO

