/*
    A ready-made "Inspection Report" form for workflow steps where the officer fills a form of their own
    (Designer → Review step → "Officer fills a form at this step"). It has:
        - site visit (yes/no) and inspection date            required
        - a checklist of what was verified                    required, at least one item
        - the recommendation                                  required
        - remarks                                             optional
        - site photos (several) and a signed report (PDF)     optional uploads

    It is a report form (Audience = officer report): never offered to applicants, whatever its status, and filled only
    by the mapped roles (Inspectors; change them in Admin → Workflows → Report forms). Change the questions in the
    Form Builder like any other form. Each action of the step decides whether the
    report is required, optional or not asked (e.g. required for Approve, not asked for Reject).

    Rerunnable: does nothing when the form already exists. Needs at least one user to record as its creator
    (the first Super Admin, otherwise the first user).
*/
SET NOCOUNT ON;

DECLARE @FormId nvarchar(450) = N'de2aa22f-0c44-4ac5-94ed-73ff18f17bee';

IF EXISTS (SELECT 1 FROM utblFormBuilderFormDefinitions WHERE Id = @FormId)
BEGIN
    -- Added by an earlier run, before forms knew their audience: make it a report form unless someone set it
    IF EXISTS (SELECT 1 FROM utblFormBuilderFormDefinitions WHERE Id = @FormId AND Audience = 0 AND OfficerRoles IS NULL)
    BEGIN
        UPDATE utblFormBuilderFormDefinitions SET Audience = 1, OfficerRoles = N'|Inspectors|' WHERE Id = @FormId;
        PRINT 'Inspection Report marked as a report form (filled by Inspectors).';
    END
    ELSE
        PRINT 'Inspection Report form already exists.';
    RETURN;
END

DECLARE @CreatedById nvarchar(450) =
    COALESCE(
        (SELECT TOP 1 u.Id FROM AspNetUsers u
            JOIN AspNetUserRoles ur ON ur.UserId = u.Id
            JOIN AspNetRoles r ON r.Id = ur.RoleId
         WHERE r.Name = N'Super Admin' ORDER BY u.UserName),
        (SELECT TOP 1 Id FROM AspNetUsers ORDER BY UserName));

IF @CreatedById IS NULL
BEGIN
    RAISERROR('No user exists to record as the creator of the Inspection Report form.', 16, 1);
    RETURN;
END

INSERT INTO utblFormBuilderFormDefinitions (Id, Name, Description, Category, Version, Status, Audience, OfficerRoles, SchemaJson, CreatedById, CreatedOn)
VALUES (
    @FormId,
    N'Inspection Report',
    N'Filled by the inspecting officer at a workflow step; saved with the action in the application history.',
    N'Workflow step form',
    1,
    0,
    1,               -- officer report: never offered to applicants, whatever its status
    N'|Inspectors|', -- filled by Inspectors (change in Admin → Workflows → Report forms)
    N'{
  "title": "Inspection Report",
  "showQuestionNumbers": "off",
  "pages": [
    {
      "name": "inspection",
      "elements": [
        {
          "type": "panel",
          "name": "visitPanel",
          "title": "Site visit",
          "elements": [
            { "type": "boolean", "name": "siteVisited", "title": "Was the site / applicant visited?", "isRequired": true },
            { "type": "text", "name": "inspectionDate", "title": "Date of inspection", "inputType": "date", "isRequired": true, "startWithNewLine": false }
          ]
        },
        {
          "type": "checkbox",
          "name": "checklist",
          "title": "Verified during the inspection",
          "description": "Tick everything you verified.",
          "isRequired": true,
          "colCount": 1,
          "choices": [
            { "value": "identity", "text": "Identity of the applicant (original ID seen)" },
            { "value": "address", "text": "Residential address" },
            { "value": "disability", "text": "Disability certificate / medical record" },
            { "value": "income", "text": "Income / BPL status" },
            { "value": "inPerson", "text": "Applicant met in person" },
            { "value": "documents", "text": "Uploaded documents match the originals" }
          ],
          "showOtherItem": true,
          "otherText": "Other (describe)"
        },
        {
          "type": "radiogroup",
          "name": "recommendation",
          "title": "Recommendation",
          "isRequired": true,
          "colCount": 3,
          "choices": [
            { "value": "recommended", "text": "Recommended" },
            { "value": "notRecommended", "text": "Not recommended" },
            { "value": "moreInfo", "text": "Needs more information" }
          ]
        },
        {
          "type": "comment",
          "name": "remarks",
          "title": "Remarks (optional)",
          "maxLength": 2000,
          "rows": 4
        },
        {
          "type": "file",
          "name": "sitePhotos",
          "title": "Site photos (optional)",
          "allowMultiple": true,
          "acceptedTypes": "image/*",
          "storeDataAsText": false,
          "maxSize": 10485760
        },
        {
          "type": "file",
          "name": "signedReport",
          "title": "Signed inspection report (optional)",
          "acceptedTypes": ".pdf,image/*",
          "storeDataAsText": false,
          "maxSize": 10485760,
          "startWithNewLine": false
        }
      ]
    }
  ]
}',
    @CreatedById,
    SYSUTCDATETIME());

PRINT 'Inspection Report form added (Id de2aa22f-0c44-4ac5-94ed-73ff18f17bee).';
