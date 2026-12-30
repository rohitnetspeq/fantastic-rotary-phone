IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217053838_SsoNotifications'
)
BEGIN
    CREATE TABLE [utblSsoNotifications] (
        [Id] bigint NOT NULL IDENTITY,
        [IdempotencyKey] nvarchar(200) NOT NULL,
        [CitizenId] nvarchar(450) NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Message] nvarchar(2000) NOT NULL,
        [Status] nvarchar(100) NULL,
        [ClientName] nvarchar(200) NULL,
        [ApplicationReferenceNumber] nvarchar(100) NULL,
        [Category] nvarchar(100) NULL,
        [NotificationType] nvarchar(100) NULL,
        [Priority] int NULL,
        [ServiceId] int NULL,
        [RedirectLink] nvarchar(1000) NULL,
        [DeepLink] nvarchar(1000) NULL,
        [State] tinyint NOT NULL,
        [Attempts] int NOT NULL,
        [NextAttemptOn] datetime2 NOT NULL,
        [LockedUntil] datetime2 NULL,
        [ResponseCode] int NULL,
        [LastError] nvarchar(2000) NULL,
        [SsoNotificationId] nvarchar(100) NULL,
        [CorrelationId] nvarchar(64) NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [SentOn] datetime2 NULL,
        CONSTRAINT [PK_utblSsoNotifications] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217053838_SsoNotifications'
)
BEGIN
    CREATE UNIQUE INDEX [IX_utblSsoNotifications_IdempotencyKey] ON [utblSsoNotifications] ([IdempotencyKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217053838_SsoNotifications'
)
BEGIN
    CREATE INDEX [IX_utblSsoNotifications_State_NextAttemptOn] ON [utblSsoNotifications] ([State], [NextAttemptOn]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217053838_SsoNotifications'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261217053838_SsoNotifications', N'8.0.28');
END;
GO

COMMIT;
GO

