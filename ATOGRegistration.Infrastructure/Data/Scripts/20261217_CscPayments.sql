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
    WHERE [MigrationId] = N'20261217054904_CscPayments'
)
BEGIN
    CREATE TABLE [utblCscPaymentLogs] (
        [Id] bigint NOT NULL IDENTITY,
        [PaymentId] uniqueidentifier NULL,
        [MerchantTxn] nvarchar(50) NULL,
        [Source] tinyint NOT NULL,
        [Verified] bit NOT NULL,
        [TxnStatus] nvarchar(20) NULL,
        [StatusMessage] nvarchar(500) NULL,
        [CscTxn] nvarchar(100) NULL,
        [CscId] nvarchar(50) NULL,
        [TxnAmount] nvarchar(30) NULL,
        [FieldsJson] nvarchar(max) NULL,
        [Problem] nvarchar(500) NULL,
        [CreatedOn] datetime2 NOT NULL,
        CONSTRAINT [PK_utblCscPaymentLogs] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217054904_CscPayments'
)
BEGIN
    CREATE TABLE [utblCscPayments] (
        [Id] uniqueidentifier NOT NULL,
        [MerchantTxn] nvarchar(50) NOT NULL,
        [SubjectId] nvarchar(100) NOT NULL,
        [SubjectNumber] nvarchar(100) NULL,
        [ServiceCode] nvarchar(100) NULL,
        [VleUserId] nvarchar(450) NOT NULL,
        [CscId] nvarchar(50) NOT NULL,
        [VleName] nvarchar(200) NULL,
        [Kind] tinyint NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Status] tinyint NOT NULL,
        [CscTxn] nvarchar(100) NULL,
        [StatusMessage] nvarchar(500) NULL,
        [ContinueUrl] nvarchar(500) NULL,
        [CreatedOn] datetime2 NOT NULL,
        [PaidOn] datetime2 NULL,
        [LastCheckedOn] datetime2 NULL,
        [CheckCount] int NOT NULL,
        CONSTRAINT [PK_utblCscPayments] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217054904_CscPayments'
)
BEGIN
    CREATE INDEX [IX_utblCscPaymentLogs_MerchantTxn] ON [utblCscPaymentLogs] ([MerchantTxn]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217054904_CscPayments'
)
BEGIN
    CREATE INDEX [IX_utblCscPaymentLogs_PaymentId] ON [utblCscPaymentLogs] ([PaymentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217054904_CscPayments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_utblCscPayments_MerchantTxn] ON [utblCscPayments] ([MerchantTxn]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217054904_CscPayments'
)
BEGIN
    CREATE INDEX [IX_utblCscPayments_Status_CreatedOn] ON [utblCscPayments] ([Status], [CreatedOn]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217054904_CscPayments'
)
BEGIN
    CREATE INDEX [IX_utblCscPayments_SubjectId_VleUserId_Status] ON [utblCscPayments] ([SubjectId], [VleUserId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217054904_CscPayments'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261217054904_CscPayments', N'8.0.28');
END;
GO

COMMIT;
GO

