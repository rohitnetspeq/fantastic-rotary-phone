BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230110033_UserSignatures'
)
BEGIN
    CREATE TABLE [utblAppUserSignatures] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] nvarchar(450) NOT NULL,
        [Kind] tinyint NOT NULL,
        [Image] varbinary(max) NOT NULL,
        [ContentType] nvarchar(50) NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [UploadedById] nvarchar(450) NOT NULL,
        [ReplacedOn] datetime2 NULL,
        [ReplacedById] nvarchar(450) NULL,
        CONSTRAINT [PK_utblAppUserSignatures] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230110033_UserSignatures'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_utblAppUserSignatures_UserId_Kind] ON [utblAppUserSignatures] ([UserId], [Kind]) WHERE [ReplacedOn] IS NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230110033_UserSignatures'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261230110033_UserSignatures', N'8.0.28');
END;
GO

COMMIT;
GO

