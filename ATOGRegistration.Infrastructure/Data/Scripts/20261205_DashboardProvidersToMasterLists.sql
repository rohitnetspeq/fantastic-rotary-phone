/*
    Dynamic dashboard filters (Data Providers): District › Block › GPU and disability types read the master-list
    endpoint every master uses now (Admin → Masters → Master lists; the built-in masters keep their tables and ids):
        /Admin/Masters/GetListItemsJson?list={code}[&parent={filter}]
    instead of the old per-master URLs (which still answer, as aliases). The response is the same:
    { success, data: [{ id, name }] }. The filter bar fills {district} / {block} with the parent filter's value.

    Not the jurisdiction endpoint (/Jurisdictions/Choices/…): that one is for form questions that route an application
    and offers only what an application type allows.

    Updates dashboard.DataProviders (the live table) and the old dbo.utblMstDashboardDataProviders when present.
    Safe to re-run. Run on each environment.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

DECLARE @Map TABLE (OldSource NVARCHAR(400) PRIMARY KEY, NewSource NVARCHAR(400) NOT NULL);
INSERT @Map (OldSource, NewSource) VALUES
    (N'/Admin/Masters/GetDistrictsJson', N'/Admin/Masters/GetListItemsJson?list=district'),
    (N'/Admin/Masters/GetBlocksByDistrictIdJson/?id={district}', N'/Admin/Masters/GetListItemsJson?list=block&parent={district}'),
    (N'/Admin/Masters/GetGPUsByBlockIdJson/?id={block}', N'/Admin/Masters/GetListItemsJson?list=gpu&parent={block}'),
    (N'/Admin/Masters/GetDisabilityTypesJson', N'/Admin/Masters/GetListItemsJson?list=disability-type'),
    (N'/Admin/Masters/GetPensionSchemesJson', N'/Admin/Masters/GetListItemsJson?list=pension-scheme'),
    (N'/Admin/Masters/GetServicesReceivingJson', N'/Admin/Masters/GetListItemsJson?list=service-receiving'),
    (N'/Admin/Masters/GetCareGiverTypesJson', N'/Admin/Masters/GetListItemsJson?list=caregiver-type');

IF OBJECT_ID(N'dashboard.DataProviders') IS NOT NULL
    UPDATE p SET p.DataSource = m.NewSource, p.TransDate = SYSUTCDATETIME()
    FROM dashboard.DataProviders p
    JOIN @Map m ON m.OldSource = p.DataSource;

IF OBJECT_ID(N'dbo.utblMstDashboardDataProviders') IS NOT NULL
    UPDATE p SET p.DataSource = m.NewSource
    FROM dbo.utblMstDashboardDataProviders p
    JOIN @Map m ON m.OldSource = p.DataSource;

IF OBJECT_ID(N'dashboard.DataProviders') IS NOT NULL
    SELECT DataProviderKey, DataSource FROM dashboard.DataProviders WHERE DataSource LIKE N'/Admin/Masters/%' ORDER BY DataProviderKey;
