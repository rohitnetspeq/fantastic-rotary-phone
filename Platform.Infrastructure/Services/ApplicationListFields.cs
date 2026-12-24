using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Platform.Infrastructure.Data;
using System.Text.Json;

namespace Platform.Infrastructure.Services;

/// <summary>
/// Read-only application-list projection from the latest applicant submission. Question keys can be configured
/// per form in ApplicationList:Forms:{formId}; no question keys or tourism-specific logic in the list service.
/// </summary>
public sealed class ApplicationListFields
{
    public string ApplicationId { get; set; } = string.Empty;
    public string FormDefinitionId { get; set; } = string.Empty;
    public string? FormName { get; set; }
    public string? ApplicantName { get; set; }
    public string? Gender { get; set; }
    public string? GenderName { get; set; }
    public long? DistrictID { get; set; }
    public string? DistrictName { get; set; }
    public DateTime? DateOfBirth { get; set; }
    public string? ContactNumber { get; set; }

    public static IQueryable<ApplicationListFields> Query(ApplicationDbContext db, IConfiguration configuration)
    {
        // Only server configuration can select submitted fields. The caller cannot request arbitrary answers.
        var mappings = configuration.GetSection("ApplicationList:Forms").GetChildren()
            .Select(form => new
            {
                FormDefinitionId = form.Key,
                NameField = form["NameField"],
                GenderField = form["GenderField"],
                GenderMasterCode = form["GenderMasterCode"],
                DistrictField = form["DistrictField"],
                DateOfBirthField = form["DateOfBirthField"],
                ContactNumberField = form["ContactNumberField"]
            });
        var json = JsonSerializer.Serialize(mappings);

        // SqlQuery is composable (EF Core 8). OPENJSON compares literal question keys, not executable JSON paths;
        // the mapping JSON is a SQL parameter. The guarded JSON read tolerates old/invalid submissions.
        // One row per application even if there are multiple submissions. Date and district conversions cannot throw.
        return db.Database.SqlQuery<ApplicationListFields>($$"""
            SELECT A.Id AS ApplicationId, S.FormDefinitionId,
                   COALESCE(NULLIF(F.Name, ''), A.ApplicationType) AS FormName,
                   COALESCE(NULLIF(V.ApplicantName, ''), A.Name) AS ApplicantName,
                   G.Gender,
                   COALESCE(GI.Name, G.Gender) AS GenderName,
                   G.DistrictID,
                   D.DistrictName,
                   TRY_CONVERT(date, V.DateOfBirth, 23) AS DateOfBirth,
                   NULLIF(V.ContactNumber, '') AS ContactNumber
            FROM dbo.utblFormBuilderApplications A
            CROSS APPLY
            (
                SELECT TOP (1) S1.FormDefinitionId, S1.DataJson
                FROM dbo.utblFormBuilderFormSubmissions S1
                WHERE S1.ApplicationId = A.Id
                ORDER BY S1.SubmittedOn DESC, S1.Id DESC
            ) S
            LEFT JOIN dbo.utblFormBuilderFormDefinitions F ON F.Id = S.FormDefinitionId
            LEFT JOIN OPENJSON({{json}})
                WITH
                (
                    FormDefinitionId nvarchar(450) '$.FormDefinitionId',
                    NameField nvarchar(450) '$.NameField',
                    GenderField nvarchar(450) '$.GenderField',
                    GenderMasterCode nvarchar(100) '$.GenderMasterCode',
                    DistrictField nvarchar(450) '$.DistrictField',
                    DateOfBirthField nvarchar(450) '$.DateOfBirthField',
                    ContactNumberField nvarchar(450) '$.ContactNumberField'
                ) M ON M.FormDefinitionId = S.FormDefinitionId
            OUTER APPLY
            (
                SELECT MAX(CASE WHEN J.[key] = COALESCE(M.NameField, 'name') THEN J.value END) AS ApplicantName,
                       MAX(CASE WHEN J.[key] = COALESCE(M.GenderField, 'gender') THEN J.value END) AS Gender,
                       MAX(CASE WHEN J.[key] = COALESCE(M.DistrictField, 'district') THEN J.value END) AS DistrictID,
                       MAX(CASE WHEN J.[key] = COALESCE(M.DateOfBirthField, 'dateOfBirth') THEN J.value END) AS DateOfBirth,
                       MAX(CASE WHEN J.[key] = COALESCE(M.ContactNumberField, 'contactNumber') THEN J.value END) AS ContactNumber
                FROM OPENJSON(CASE WHEN ISJSON(S.DataJson) = 1 THEN S.DataJson ELSE N'{}' END) J
                WHERE J.[type] IN (1, 2)
            ) V
            CROSS APPLY
            (
                SELECT COALESCE(NULLIF(V.Gender, ''), A.Gender) AS Gender,
                       COALESCE(TRY_CONVERT(bigint, V.DistrictID), A.DistrictID) AS DistrictID
            ) G
            LEFT JOIN dbo.utblMstDistricts D ON D.DistrictID = G.DistrictID
            LEFT JOIN dbo.utblMstLists GL ON GL.Code = M.GenderMasterCode
            LEFT JOIN dbo.utblMstListItems GI ON GI.ListID = GL.ListID AND GI.ItemID = TRY_CONVERT(bigint, G.Gender)
            """);
    }
}
