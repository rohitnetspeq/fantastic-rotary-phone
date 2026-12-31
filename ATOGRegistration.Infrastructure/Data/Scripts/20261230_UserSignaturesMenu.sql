/*
    Approver signatures (Admin/ApproverSignatures): an administrator uploads the signature and rubber stamp of every
    approver, printed on the certificates they finally approve. Shown to holders of ApproverSignatures.Manage: grant that
    key to the administrator who keeps them. The table comes with Data/Scripts/20261230_UserSignatures.sql (or the
    UserSignatures migration).

    Safe to re-run. Run on each environment.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

INSERT INTO utblAppMenuItems (Context, Title, Icon, Url, PermissionKey, SortOrder, IsActive, CreatedAt)
SELECT N'Admin', N'Approver Signatures', N'fa fa-signature', N'/Admin/ApproverSignatures/Index', N'ApproverSignatures.Manage', 118, 1, SYSUTCDATETIME()
WHERE NOT EXISTS (SELECT 1 FROM utblAppMenuItems WHERE Url = N'/Admin/ApproverSignatures/Index');

SELECT Context, Title, Url, PermissionKey FROM utblAppMenuItems WHERE Url = N'/Admin/ApproverSignatures/Index';
