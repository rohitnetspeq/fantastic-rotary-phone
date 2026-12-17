/*
    CSC Payments: the register of VLE service fees paid from CSC wallets (Csc/Payments), for holders of Payment.Manage
    in the Admin portal. The tables come with Data/Scripts/20261217_CscPayments.sql.

    Safe to re-run. Run on each environment.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

INSERT INTO utblAppMenuItems (Context, Title, Icon, Controller, Action, PermissionKey, SortOrder, IsActive, CreatedAt)
SELECT N'Admin', N'CSC Payments', N'fa fa-wallet', N'Csc', N'Payments', N'Payment.Manage', 26, 1, SYSUTCDATETIME()
WHERE NOT EXISTS (SELECT 1 FROM utblAppMenuItems WHERE Controller = N'Csc' AND Action = N'Payments');

SELECT Context, Title, Controller, Action, PermissionKey FROM utblAppMenuItems WHERE Controller = N'Csc';
