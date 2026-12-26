# Application list filters and dashboard drill-down

No database migration or change to dashboard statistics, form save, workflow, licence or payment procedures is required.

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

Optional filters: applicationNumber, formDefinitionId, formName, applicantName, gender (raw value or master label), districtID, districtName, dateOfBirthFrom, dateOfBirthTo (inclusive calendar dates), contactNumber, searchTerm (number, applicant name, contact), status (base ApplicationStatus enum name or number), statusDetailID (workflow status ID), applicationIds (array). Empty applicationIds returns zero results; omitted/null does not restrict IDs. 5,000 distinct IDs maximum per direct API request. PageSize is 1–100. Optional sortBy: applicationNumber, formName, applicantName, gender, districtName, dateOfBirth, contactNumber, submittedOn, createdOn. Default order is newest first.

## Dashboard page target

Use existing dynamic dashboard drill-down navigation:

- Target type: page, URL: `/Applications`.
- Parameter: `applicationIds`, mapped to a **required scalar comma-separated string** from the widget response, item or drill-down context. For example `/Applications?applicationIds=id1,id2`. The existing dashboard parameter resolver rejects array values and empty strings. Do not configure this parameter as optional for a count-specific page link.
- Additional standard filters may be passed, e.g. formDefinitionId or statusDetailID.

The list independently rechecks access with ApplicationFilterService and applies all filters before calculating TotalCount and pagination. It does not accept a client-provided role, district authorization, or arbitrary SQL. The dashboard dataset must return the same distinct pending application IDs that the selected count includes, using the same role, jurisdiction and classification rules. Do not pass the numeric count itself or rely only on the current node name. The existing officer statistics procedure returns counts only, not IDs. A direct page target does not execute another dataset: to keep that procedure unchanged, configure a separate drill-down dataset as an inline table returning the qualifying rows, or configure the source widget dataset to also provide the scalar ID string if direct navigation is required. No dashboard engine changes are included. For zero results, the direct POST API accepts an empty array; a page drill-down requiring the CSV cannot navigate with an empty value. For large selections, prefer the inline table or the authenticated POST API rather than a long URL. Counts may change legitimately if workflow work is processed between dashboard and list refresh.

The general MVC list now defaults to the application number, form name, applicant, gender, district, DOB, contact, existing status badges and action buttons. No amount/fee column was added. Filters on the page and its pager preserve the dashboard IDs until the user clears the selection. The original payment, workflow and licence actions remain available.
