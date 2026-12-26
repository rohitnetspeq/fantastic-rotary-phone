# Application list filters and dashboard drill-down

No EF schema migration or change to form save, workflow, licence, payment or dashboard engine code is required. For category-based officer drill-down, apply the accompanying SQL script to share the existing officer statistics classification with the application list.

## Configure submitted form fields

The existing save procedures populate Name, Gender and DistrictID using the fixed answer keys `name`, `gender` and `district`. New forms can use other question names. For the application list only, add the following section to the API's environment-specific configuration (merge into the existing JSON; do not replace the existing file).

Example for the Tour Guide form, using the submitted JSON and form ID supplied for the development database:

```json
{
  "ApplicationList": {
    "Forms": {
      "2f9cc417-89b9-48cf-bce8-d50ae9afdee8": {
        "NameField": "name-of-the-applicant",
        "GenderField": "gender",
        "GenderMasterCode": "gender",
        "DistrictField": "district-of-application",
        "DateOfBirthField": "date-of-birth",
        "ContactNumberField": "contact-number"
      }
    }
  }
}
```

Add a second entry for the Tour Operator form (`35725f74-e1cb-44d9-aa46-3bb0d8838b92` in the supplied database). Use the exact question names from its actual submitted JSON. Confirm the gender master list's code in Admin → Masters → Master lists; if omitted or no matching item exists, the raw submitted gender value is displayed. DistrictField must store the district master ID (the same external ID used for district routing); this is a display filter, not a jurisdiction assignment. Missing or invalid answers do not cause a list failure. Without overrides the standard keys are `name`, `gender`, `district`, `dateOfBirth` and `contactNumber`.

Field mappings are server-controlled, not accepted from the browser. They affect displayed and filterable values only; the application's ownership and jurisdiction remain unchanged.

## LINQ query and paging

The application-list query uses EF Core LINQ (no new inline SQL). Access, application IDs, application number, base/workflow status and form/category filters run in the database. When no configured-answer filter or sort is requested, the database also counts and pages the results; only the selected submissions are parsed.

Configured question names refer to scalar answers in `DataJson`. EF cannot translate arbitrary `JsonDocument` reads as database predicates. When filtering or sorting by those answers, the list reads the narrowed candidates using asynchronous enumeration, resolves the configured fields in C#, and counts matching records before returning the requested page. The default database ordering retains only the matching page; sorting on a dynamic field retains matching scalar projections before sorting and paging. Full submission JSON is not retained in the match list. This may cost more time and database I/O for very broad dynamic searches. At high volume, consider persisting/indexing normalized display fields in a separate future change; no such schema change is included here. DOB expects a calendar date in ISO `yyyy-MM-dd` form.


## API

`POST /api/applications/getapplicationlistbyuser/{userId}`

The route ID must match the authenticated SSO user. Existing paging-only bodies remain valid. Example:

```json
{
  "pageNumber": 1,
  "pageSize": 20,
  "formDefinitionId": "2f9cc417-89b9-48cf-bce8-d50ae9afdee8",
  "gender": "Female",
  "districtID": 1,
  "sortBy": "createdOn",
  "sortDescending": true
}
```

Optional filters: applicationNumber, formDefinitionId, formName, applicantName, gender (raw value or master label), districtID, districtName, dateOfBirthFrom, dateOfBirthTo (inclusive calendar dates), contactNumber, searchTerm (number, applicant name, contact), status (base ApplicationStatus enum name or number), statusDetailID (workflow status ID), dashboardCategory (one of the keys below), applicationIds (array). Empty applicationIds returns zero results; omitted/null does not restrict IDs. 5,000 distinct IDs maximum per direct API request. PageSize is 1–100. Optional sortBy: applicationNumber, formName, applicantName, gender, districtName, dateOfBirth, contactNumber, submittedOn, createdOn. Default order is newest first.

## Officer dashboard: category-based drill-down (recommended)

Apply `Platform.Infrastructure/Data/Scripts/20261226_DashboardOfficerDrillDown.sql` to the actual application database **before** enabling the category links. It creates `dbo.udfDashboardOfficerApplications(@UserId)` and refactors `dbo.udspGetDashboardOfficerStatistics(@UserId)` to aggregate it. The procedure's single parameter, nine column names, and original eligibility/classification rules are preserved from the supplied SQL. No changes to the existing count widgets or the workflow definitions are necessary, other than setting the drill-down navigation.

In each existing count widget, configure a page drill-down:

- Target type: Page; URL: `/Applications`; open in same tab.
- Parameter key: `dashboardCategory`; source: Static; value: the corresponding key in the table; required: true (and locked if desired).
- Do not send user IDs, role names, district authorization or application IDs in the category link.

| Existing statistics column | Static parameter value |
|---|---|
| TONewApplicationsCount | TO_NEW_APPLICATION |
| TOReturnedByDTOCount | TO_RETURNED_BY_DTO |
| TOInspectionReportCount | TO_INSPECTION_REPORT |
| TOResubmittedByCitizenCount | TO_RESUBMITTED_BY_CITIZEN |
| IANewInspectionCount | IA_NEW_INSPECTION |
| IAReInspectionCount | IA_RE_INSPECTION |
| DTOReceivedFromTOCount | DTO_RECEIVED_FROM_TO |
| DTOPaymentVerificationCount | DTO_PAYMENT_VERIFICATION |
| DTOResubmittedByApplicantCount | DTO_RESUBMITTED_BY_APPLICANT |

Example resulting URL: `/Applications?dashboardCategory=TO_NEW_APPLICATION`.

The MVC page preserves the category when applying/clearing ordinary filters or changing pages. The "Show all accessible applications" link removes it. A direct API request can use:

```json
{
  "pageNumber": 1,
  "pageSize": 20,
  "dashboardCategory": "TO_NEW_APPLICATION",
  "districtName": "Gangtok"
}
```

The API requires the authenticated SSO identity to match the route user ID. The service resolves the category using the server-side allowlist and verifies live active membership in its required TO/IA/DTO role using the workflow directory. Unknown or empty category values fail; a missing/null category is the normal unfiltered list; wrong role returns HTTP 403. The SQL function again evaluates active roles, pending task eligibility and jurisdiction for the current user. EF Core composes the result with `ApplicationFilterService` visibility and all standard filters before counting and paging. There is no new inline SQL in the list service, and no ID list is transferred through a category URL.

Count/list parity assumes the original statistics filters and application visibility agree for the signed-in officer. Visibility restrictions remain authoritative, so a mismatched SSO/workflow directory or visibility setting can produce a narrower list; task progress between requests can also change the count. The SQL procedure retains its original MAXRECURSION 32767 option. Composable EF queries use SQL Server's default recursion cap of 100; the current district/block/GPU tree is much shallower. Verify the supplied service/workflow identifiers and current function dependencies in the actual database. If your actual procedure has changed since the attached SQL version, extract its current classification instead of overwriting it with an older version.

### Legacy ID-based drill-down (still supported)

The page continues to support `/Applications?applicationIds=id1,id2` for smaller dynamic selections. A required scalar CSV is needed for that navigation mode; the direct API accepts an array. IDs restrict existing visibility and, if supplied alongside a category, further restrict category results. An empty ID selection returns no results.

### Verify on development database

1. Record the nine existing SP counts for TO, IA and DTO users before applying the script. Re-run after installation and confirm the same values with unchanged task data.
2. For every category, compare its count with the unfiltered category page's TotalCount for the same signed-in officer. Verify application IDs, next page, filter retention and empty categories.
3. Try a TO user opening a DTO link, another officer's route user ID, an inactive or missing role, and a user in a different district. Wrong roles and IDs must be refused; inaccessible applications must never appear.
4. Test return, inspection clarification, resubmission and payment transitions for both services (workflow history and classification are unchanged).
5. Run the application list tests and verify SQL translation, function execution and query performance in SQL Server before release. No .NET SDK or live SQL Server was available in the editing environment.

The general MVC list now defaults to the application number, form name, applicant, gender, district, DOB, contact, existing status badges and action buttons. No amount/fee column was added. Filters on the page and its pager preserve the dashboard category or IDs until the user clears the selection. The original payment, workflow and licence actions remain available.
