# CMS developer and operations guide

The CMS manages independently published **Website Policies** and **Landing Page Sections**. This guide describes the code structure, database, editor workflow, document storage, icon catalog and deployment considerations. Paths below are relative to the repository root unless stated otherwise.

## Architecture and code map

`ATOGRegistration.CMS` is a class library registered with the API via `ATOGRegistration.Api/Program.cs` -> `AddInfrastructure` -> `AddCms`. Its `CmsDbContext` uses `ConnectionStrings:Cms` when configured, otherwise `ConnectionStrings:DefaultConnection`. CMS entities map to `dbo` tables with the `utbl` prefix; migration history is kept separately in `dbo.__CmsMigrations`.

| Area | Responsibility | Main locations |
| --- | --- | --- |
| CMS domain and persistence | EF context, table mappings, migrations, entities and request/response models | `ATOGRegistration.CMS/Data`, `ATOGRegistration.CMS/Models`, `ATOGRegistration.CMS/Interfaces` |
| CMS business logic | Draft and publish lifecycle, validation, HTML sanitization and file management | `ATOGRegistration.CMS/Services/WebsitePolicyService.cs`, `LandingSectionService.cs`, `LandingSectionValidation.cs`, `LandingAssetService.cs`, `CmsHtmlSanitizer.cs` |
| API | Authorization, HTTP endpoints and CMS service invocation | `ATOGRegistration.Api/Controllers/CMS`; dependency registration in `ATOGRegistration.CMS/DependencyInjection.cs` |
| Admin UI | Super Admin controllers and views for policies and sections | `ATOGRegistration.Web/Areas/Admin/Controllers`, `ATOGRegistration.Web/Areas/Admin/Views/WebsitePolicies`, `ATOGRegistration.Web/Areas/Admin/Views/LandingSections` |
| Web-to-API clients | Translate Web operations into API calls | `ATOGRegistration.Web/Services/CMS/WebsitePolicyClient.cs`, `LandingSectionClient.cs`; registered in `ATOGRegistration.Web/Program.cs` |
| Public presentation | Fetch and render published sections, policies, detail pages and resource downloads | `ATOGRegistration.Web/Controllers/LandingController.cs`, `PoliciesController.cs`, `ATOGRegistration.Web/Views/Shared/_LandingSections.cshtml`, `ATOGRegistration.Web/ViewComponenets/WebsitePolicyLinksViewComponent.cs` |
| Landing editor and styles | Structured browser editor and public/admin styles | `ATOGRegistration.Web/wwwroot/js/landing-section-editor.js`, `ATOGRegistration.Web/wwwroot/css/landing-admin.css`, `landing-cms.css` |
| Shared icons | Curated icon keys and display labels shared by Web and CMS | `ATOGRegistration.Shared/Models/LandingIconCatalog.cs` |
| Tests | Schema, service, validation and API authorization coverage | `ATOGRegistration.Infrastructure.Tests/CmsFoundationTests.cs`, `LandingCmsSchemaTests.cs`, `LandingSectionServiceTests.cs`, `LandingSectionValidationTests.cs`, `LandingSectionsApiTests.cs`, `LandingSectionsAuthorizationTests.cs`, `WebsitePolicyTests.cs` |

A typical edit follows **admin browser -> Web admin controller -> Web API client -> CMS API controller -> CMS service -> CmsDbContext / SQL Server**. Uploads follow the same route, with the API writing the file to its configured storage. Public pages use published API data, not the administrative draft endpoints. The Web editor serializes structured fields as JSON for transport; `ContentJson` is an implementation detail, not a field an editor must hand-edit.

## Database and migrations

```powershell
$env:CMS_DESIGNTIME_CONNECTION = Read-Host "Enter the approved CMS connection string"
```

```powershell
Server=NETSPEQDEV\SQL2022;Database=EWSServiceDevDB;User Id=sa;Password=sa_123;TrustServerCertificate=true;

## Remember to replace the database EWSServiceDevDB with your database.
```

```powershell
dotnet ef migrations script 0 --project ATOGRegistration.CMS --startup-project ATOGRegistration.CMS --context CmsDbContext
```

After securely setting `CMS_DESIGNTIME_CONNECTION` for the process to the approved target, apply the reviewed migrations:

```powershell
dotnet ef database update --project ATOGRegistration.CMS --startup-project ATOGRegistration.CMS --context CmsDbContext
```

Use a secure mechanism to supply the connection string and avoid committing credentials. Initial migration execution requires permission to create the `cms` schema and the history table in `dbo`. Moving existing tables also requires the appropriate permissions on both schemas and the tables. The design-time factory uses `CMS_DESIGNTIME_CONNECTION` when set, or a local design-time placeholder; it does not select the API's configured database automatically. Run commands from the repository root and review the target and generated SQL before applying. Avoid exposing credentials in shell history or process arguments in shared environments.

### CMS table reference

| Table | Entity | Purpose and important fields |
| --- | --- | --- |
| `dbo.utblWebsitePolicies` | `WebsitePolicy` | One policy per row, with a stable `Key`; separate draft and published title/HTML columns; update/publication audit fields and `RowVersion`. Published fields remain unchanged when a draft is edited. |
| `dbo.utblLandingSections` | `LandingSection` | Identity and state of each section: stable `Key`, `IsRequired`, `DraftRevisionId`, `PublishedRevisionId`, published order, audit fields and `RowVersion`. The two revision pointers must refer to revisions belonging to this section. |
| `dbo.utblLandingSectionRevisions` | `LandingSectionRevision` | A snapshot created when a section draft is saved. Contains section title, layout, navigation settings, desired order, `ContentVersion` and `ContentJson` (rich text or ordered items). Historical revisions are distinct from the current draft and published pointers. |
| `dbo.utblLandingDetailPageRevisions` | `LandingDetailPageRevision` | Detail-page title, sanitized HTML and stable page key for a particular section revision. Cards refer to the page key; the page publishes with that revision. |
| `dbo.utblLandingAssets` | `LandingAsset` | File metadata, including generated asset `Key`, original filename, content type, length, audit fields, `PrivatePath` and optional `PublishedPath`. File bytes are stored on disk, not in this table. |
| `dbo.utblLandingRevisionAssets` | `LandingRevisionAsset` | Join table between a section revision and its assets, keyed by `(SectionRevisionId, AssetId)`. Upload initially associates a file with the current draft; saving a revision associates the assets referenced by that section. |
| `dbo.__CmsMigrations` | EF migration history | Tracks applied CMS migrations; it is not content and must not be renamed or edited as a CMS table. |

A section has many revisions. Its draft and published pointers may initially point to the same revision, but after a subsequent save the draft points to a new snapshot while the public page continues to use the published snapshot. A revision can have multiple detail pages and asset associations. A published asset must both be associated with the live revision and be referenced in that revision's content; an association alone is not public access. Website policies instead keep draft and published fields in a single row. Do not edit pointers, JSON, asset paths or migration history directly as a routine content-management workflow.

## Website policies

The CMS stores administrator-created policies in its configured database, without a service identifier. Websites sharing that CMS database share the same policies; separate databases maintain separate policies. Existing policy links remain stable when their titles change.

The migration removing service scoping fails if existing records have duplicate policy keys. Resolve those duplicates deliberately before applying it; the migration discards the old service identifiers. Its automatic rollback is intentionally blocked because those identifiers cannot be recovered; restore from backup or perform a manual rollback if needed.

Super Admins can open **CMS > Website Policies** in the authenticated navigation to create, edit, preview, publish and delete policies. Each policy is published independently. Saving changes to a draft does not change the published page until it is published again. Deleting a policy removes its draft and published page. Content is sanitized before storage and publication. Concurrent edits and deletes use a version token; an editor must reload after a conflict.git push --set-upstream origin feature/service-frontpage-layout

The API exposes published policies anonymously and restricts draft and publish operations to Super Admins. Public pages and footer links show only published policies; no link appears for an unpublished topic.

## Landing page CMS (in progress)

The `AddLandingPageCms` migration introduces tables for landing sections, revisions, section-owned detail pages and asset references. The section service supports validated drafts, revision snapshots and independent publication with ordered placement.

The API exposes `GET api/landing-sections/published` anonymously. Listing, drafts, upload, create, save, publish and delete actions require Super Admin authorization. Published resource downloads are available only through `/api/landing-assets/{key}` after the asset is referenced by a live published revision.

CMS documents are stored by default beneath the API content root in `wwwroot/uploads/CMSdocuments`. Database paths are portable references of the form `uploads/CMSdocuments/<generated-name>`; draft and published references may point to the same file, and `PublishedPath` remains empty until publication. Set `LandingCms:UploadRoot` to an absolute, persistent shared directory when deployments replace the application directory or multiple API instances serve the same CMS database. Move the document files to that directory before changing the setting; the stored relative paths do not change. The previous `PrivateUploadRoot` and `PublishedUploadRoot` settings are no longer used for new documents.

**Do not expose the document directory as static files.** The API blocks direct requests to `/uploads/CMSdocuments`, and the directory contains an IIS `web.config` that removes handlers for it. Configure any reverse proxy, static-file server or alternative host to deny direct access too, and verify this in the deployed environment. The API download endpoint enforces publication; published files should be accessed through that endpoint, not through the stored path. Limit filesystem access and retain the configured directory across deployments. Legacy absolute references must be migrated along with their files before republishing; existing published legacy files remain readable through the API until migration.

Super Admins can use **CMS > Landing Sections** to choose a layout, enter formatted content, add and reorder items, and configure navigation. Open an item to edit it; on a card, choose **Detail page** under its button action, then create and link a page or select an existing page. Detail pages can be shared by cards and publish with their section. Changing the layout or removing content requires confirmation. Save a new resource section before attaching files; upload each file from its resource item, then save the draft again. Files are staged privately, and only files referenced by the published section are downloadable through the API. Preview and publish operate on the saved draft, not unsaved changes; save edits before publishing. The required section is initialized as an unpublished draft on the first administrative list request, not by migration.

Cards may optionally include an icon, a pill label and a footer message. Landing-page rich-text editors also offer **Insert icon**; search the curated catalog and choose an icon at the cursor. Icons are decorative, so use nearby text to convey their meaning. The catalog is shared with server-side validation, and unsupported markup is removed during sanitization. Website Policy editing is unchanged. Existing cards need no changes. Resource expiry dates are no longer edited or displayed, but existing values remain in stored revisions. Section changes appear publicly when that section is published; deployment of visual styles also affects previously published sections.

The landing-page migration does not alter website policies. Apply migrations only to an explicitly approved target database.

### Publishing and validation behavior

1. The admin opens **CMS > Landing Sections**. The first administrative list request creates the single required, initially unpublished section if it does not exist. It can be renamed, reordered and edited, but not deleted.
2. Choose Cards, Steps, Resources Table, Accordion or Rich Text. Enter the section heading and content; add and reorder items. A card can link to an external URL or a section-owned detail page. A resource can link to an external URL or an uploaded file. Only one action target is allowed per item.
3. Save the draft. The service validates and sanitizes content and creates a new revision. For an existing section, the submitted version must match `RowVersion`; reload after a conflict. Layout changes and item removal require confirmation in the editor.
4. Preview the **saved** draft. Draft preview is restricted to Super Admins and is not a public preview link. Draft file downloads are not available in this preview.
5. Publish the saved draft. The service checks its version and validates publication requirements, including at least one item for item-based layouts or content for rich text. It makes that revision public and updates published section order. Detail pages and navigation settings publish with their parent section; other sections remain independently published. Further draft edits do not automatically update the live section.

The server is authoritative: see `LandingSectionValidation.cs` for supported layouts, item/page limits (200 each), action target and URL rules, and `CmsHtmlSanitizer.cs` for allowed HTML. Resource expiry values in older revisions are preserved but not currently edited or displayed. Website Policies use a separate draft/publish flow and do not use the landing icon picker.

### API and presentation routes

| Endpoint or route | Use | Access |
| --- | --- | --- |
| `GET /api/landing-sections/published` | Published sections and their published detail pages | Anonymous |
| `GET /api/landing-sections`, `GET /api/landing-sections/{key}/draft` | Administrative list and saved draft | Super Admin |
| `POST /api/landing-sections`, `POST /api/landing-sections/{key}/draft` | Create or save a draft | Super Admin |
| `POST /api/landing-sections/{key}/assets` | Upload a resource to a saved section | Super Admin |
| `POST /api/landing-sections/{key}/publish`, `POST /api/landing-sections/{key}/delete` | Publish or delete using a version token | Super Admin |
| `GET /api/landing-assets/{key}` | Download an asset referenced by a live published revision | Anonymous, subject to publication checks |
| `GET /api/website-policies/published` | Published policies | Anonymous |
| `GET /api/website-policies`, `GET /api/website-policies/{key}/draft`, and POST create/draft/publish/delete endpoints | Policy administration | Super Admin |
| `/landing/{sectionKey}/{pageKey}`, `/landing-assets/{key}` | Web-facing detail page and download proxy | Public; uses published data/API checks |

Admin Web POST actions use anti-forgery validation; API administration endpoints require the Super Admin role. The API's download response uses `application/octet-stream` and the original filename. It has a five-minute response-cache setting; account for intervening caches when changing published content or deployment policy.

## Document storage and operations

### Upload-to-download lifecycle

1. A Super Admin creates and **saves** a resource section, chooses an uploaded-file action on a resource item, and uploads a file. The Web `UploadInline` action forwards it through `LandingSectionClient` to the API.
2. `LandingAssetService.UploadDraftAsync` checks the extension and the 10 MiB size limit, then calls the configured `IFileSecurityScanner`. Allowed extensions are `.pdf`, `.doc`, `.docx`, `.xls`, `.xlsx`, `.jpg`, `.jpeg`, `.png`, `.gif`, `.bmp` and `.webp`; scanner policy can reject a file even if its extension is listed. Inspect the active scanner configuration when diagnosing a rejection.
3. The API generates a lowercase GUID filename plus extension and writes the file to the storage root. It stores metadata and a relative path such as `uploads/CMSdocuments/0123456789abcdef0123456789abcdef.pdf` in `dbo.utblLandingAssets` and associates the upload with the current draft. The user must save the draft again to include the file in the resource item.
4. Publishing verifies files referenced by the saved revision. For new-format files, `PublishedPath` is set to the same relative path as `PrivatePath`; publication does **not** copy the file to a separate public folder. A path being populated is not itself proof that the file is publicly available.
5. The public Web resource link uses `/landing-assets/{key}`, which calls `/api/landing-assets/{key}`. The API checks that a current published revision is associated with the asset and actually references its key in content before returning bytes. The database path is a storage reference, not a public URL. The API also supports reading existing published legacy absolute paths; unpublished legacy files must be migrated before publication.

### Physical root and deployment

- Default physical root: `<API content root>/wwwroot/uploads/CMSdocuments`. With the API project as content root during development, this is `ATOGRegistration.Api/wwwroot/uploads/CMSdocuments`. The content root can differ in a published or service-hosted deployment; check the host's actual content root rather than assuming it is the repository or `bin` directory.
- Optional override: `LandingCms:UploadRoot` is the physical document directory itself. A relative value is resolved against the API content root; for deployments use an absolute, persistent shared location accessible to all API instances. Do not append `uploads/CMSdocuments` to the override: generated filenames are written directly beneath it. The database path prefix stays `uploads/CMSdocuments/` regardless of the override.
- For example, an API configuration file can specify `"LandingCms": { "UploadRoot": "C:\\CmsData\\Documents" }` (the doubled backslashes are required by JSON). Choose an environment-appropriate persistent directory and arrange its permissions and static-access restrictions; the example path is not a default.
- Give the API identity appropriate read/write access. Protect access to the filesystem, coordinate all API instances, and back up the CMS database and corresponding document directory together. Before changing roots, copy all needed files and verify them before restarting against the new location. Deployments that replace the application directory need persistent storage; files are intentionally excluded from Git and normal API publish output, while the IIS guard is retained.
- `PrivateUploadRoot` and `PublishedUploadRoot` are legacy settings and are not used for new documents. Do not delete legacy files merely because an absolute path exists; migrate and verify both records and files first.
- **Privacy is a deployment requirement:** draft and live files can occupy the same physical directory under `wwwroot`. The API middleware returns 404 for direct requests under `/uploads/CMSdocuments`, and the directory's `web.config` clears IIS handlers. Middleware does not protect a reverse proxy or web server that serves files before the application. Explicitly deny direct static access in every host/proxy and test this on the deployed infrastructure, including IIS; an override inside another static root also needs its own protection. Only the API endpoint enforces publication checks.
- The current service does not automatically delete files or asset rows when a resource is removed or a section is deleted; failed uploads or later edits can leave unreferenced data. Plan monitored maintenance and backups. Never delete solely because a file is absent from the current draft: consider all live revisions, historical references and operational recovery requirements before any cleanup.

## Adding landing-page icons

The shared catalog drives the card picker, inline rich-text picker, card validation and landing HTML sanitization. The UI currently uses **Font Awesome solid** classes and the locally bundled `ATOGRegistration.Web/wwwroot/font-awesome` assets (loaded by both admin and public layouts).

1. Choose an appropriately licensed **solid** icon present in the bundled Font Awesome CSS and font files; verify that its `fa-<key>` renders in both layouts. If updating the bundled assets is necessary, review licensing, compatibility and deployment of both CSS and fonts. Do not assume regular or brand icons work with `fa-solid`.
2. Add a unique, lowercase, case-sensitive key without the `fa-` prefix and a human-readable search label to `ATOGRegistration.Shared/Models/LandingIconCatalog.cs`. For example, after checking the bundled assets:

   ```csharp
   new LandingIcon("book-open", "Open book"),
   ```

3. Rebuild and deploy both Web and API with the same shared catalog. The picker receives the catalog from the editor view; no database migration or separate JavaScript icon list is needed. The icon is decorative: add meaningful nearby text instead of relying on the glyph alone.
4. Test selecting it on a card and inserting it into landing rich text, saving, reloading, previewing and publishing. Confirm it appears on the public page. Add/update regression coverage in `LandingSectionValidationTests` for allowed card icons and sanitized inline HTML, and test that unsupported icons and arbitrary classes remain rejected or stripped.

The sanitizer only preserves the narrowly permitted empty `<i class="fa-solid fa-<key>"></i>` icon shape and marks it `aria-hidden`; it does not permit arbitrary CSS classes. Do not weaken the sanitizer just to add an icon. Removing or renaming an existing key can hide existing card icons or strip inline icon markup on a later save/publish; treat keys as persisted data and plan any migration. This picker is for landing editors only, not Website Policies.

## Developer checklist and troubleshooting

- **Missing content on the public page:** confirm the draft was saved and published, check the published revision and order, and inspect API/Web errors. A preview shows the saved draft, not unsaved browser edits.
- **Edit conflict:** another operation changed the row version. Reload the draft and reapply changes rather than overriding the token.
- **Missing upload or 404:** check the section was saved after attaching the file, the correct revision is published, the asset is referenced in its content, the configured storage root and file exist, and API filesystem permissions are correct. Do not open the physical path directly from the browser.
- **Icon missing or stripped:** check exact catalog key, solid glyph availability in bundled assets, matching Web/API deployments and sanitizer-supported markup. Existing sanitized content cannot recover markup that was already removed; reinsert and republish it.
- **Database changes:** update the relevant model and `Data/Configurations`, generate and review a new CMS migration and snapshot, test upgrades on a copy, and apply only to an explicitly approved database. Coordinate old/new app versions during schema changes; do not rewrite already-applied migrations.
- **Focused tests:** `dotnet test ATOGRegistration.Infrastructure.Tests\ATOGRegistration.Infrastructure.Tests.csproj --filter "FullyQualifiedName~LandingSection|FullyQualifiedName~LandingCmsSchema|FullyQualifiedName~CmsFoundation|FullyQualifiedName~WebsitePolicy"`. Build the affected Web/API projects and exercise editing, saved preview, publication and deployment access checks when changing those surfaces.
