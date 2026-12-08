# Permission Matrix: Integration Guide

How to add the permission matrix (permissions, groups, role defaults, dynamic menus and permission-based UI) to a service.

**Audience:** developers integrating the permission matrix into a service.
**Reference implementation:** the ATOGRegistration sample project (https://github.com/Netspeq-Solutions/Dynamic-Service). This guide explains **what** to do and **where to look**. Copy the code from the sample project rather than rewriting it.

## Contents

1. [What it is](#1-what-it-is)
2. [How access is decided](#2-how-access-is-decided)
3. [Where the code lives](#3-where-the-code-lives)
4. [Integration steps](#4-integration-steps)
5. [Defining permissions for your endpoints](#5-defining-permissions-for-your-endpoints)
6. [Roles, groups and role defaults](#6-roles-groups-and-role-defaults)
7. [Menus](#7-menus)
8. [Hiding buttons and UI by permission](#8-hiding-buttons-and-ui-by-permission)
9. [Services whose users come from an SSO](#9-services-whose-users-come-from-an-sso)
10. [Go-live checklist](#10-go-live-checklist)
11. [Testing](#11-testing)
12. [Troubleshooting](#12-troubleshooting)
13. [Security notes](#13-security-notes)
14. [Known limits and not yet built](#14-known-limits-and-not-yet-built)
15. [Admin pages quick reference](#15-admin-pages-quick-reference)

---

## 1. What it is

Every API endpoint is protected by a **permission key**. Admins bundle keys into **permission groups**, give groups to **roles** (and to individual users), and the web app shows each user only the **menu items and buttons** they are allowed to use. Everything is managed from admin pages, with no code change or deployment.

```mermaid
flowchart LR
    EP["API endpoint"] -->|protected by| KEY["Permission key"]
    KEY -->|bundled in| GRP["Permission group"]
    GRP -->|default for| ROLE["Role"]
    GRP -->|assigned to| USER["User"]
    KEY -->|granted directly to| USER
    KEY -->|unlocks| MENU["Menu item"]
    KEY -->|unlocks| BTN["Button or column"]
    ROLE -->|held by| USER
```

| Term | Meaning | Stored in |
|---|---|---|
| **Permission key** | The name of a permission, for example `Master.Read`. Several endpoints can share one key. | `utblAppPermissions` |
| **Catalog** | Business-friendly name, description and module for each key. | `utblAppPermissionCatalogs` |
| **Permission group** | A named bundle of keys for a job function, for example "SWO Access". | `utblAppPermissionGroups`, `utblAppPermissionGroupDetails` |
| **Role default** | "Everyone holding this role automatically gets these groups." | `utblAppRoleDefaultGroups` |
| **User assignment** | Groups or keys given to one specific user. | `utblAppUserPermissionGroups`, `utblAppUserPermissions` |
| **Menu item** | A sidebar entry that shows to users who hold its key. | `utblAppMenuItems` |
| **Context** | One portal's menu, for example Admin, HQ, District, College. | a value in `utblAppMenuItems.Context` |

## 2. How access is decided

```
Effective permissions =  permissions given directly to the user
                      +  groups assigned to the user          (active groups only)
                      +  default groups of each role the user holds   (active groups only)
```

- **The API is the protection.** It checks permission keys only, through a dynamic authorization policy named after the key. A user without the key gets `403`.
- **Super Admin passes every check.** The role name is `Super Admin`. Always test with a normal user, because Super Admin hides mistakes.
- **Roles alone grant nothing.** A role only matters through the groups mapped to it in Role Defaults (except Super Admin).
- **Menus and buttons are a convenience, not security.** Hiding them keeps people from clicking things they cannot use. It does not block a URL or an API call.

### How web pages are protected

Web pages get their data from the API, so the API's `403` protects the data. No attribute is needed on web actions:

1. `HttpService` throws `UnauthorizedApiException` when the API answers `403` (or `401` after one token-refresh retry).
2. `AuthorizationExceptionMiddleware` catches it. A **page request** is redirected to `/Home/AccessDenied`. An **AJAX request** gets a `403` with `{ "success": false, "message": "..." }`, which the page script can show.

**The gap:** a web action that never calls the API has nothing to trigger a `403`. Examples are a shell page that only renders HTML, an export built inside the web app, or a file served from disk. Those few actions must check the key themselves:

```csharp
// inject IUserPermissions _permissions; add using ATOGRegistration.Web.Middleware;
if (!await _permissions.HasAsync("Master.Read"))
    throw new UnauthorizedApiException("You do not have permission to view configuration.");
```

The middleware then handles the denial like any API denial.

### Caching

A change can take a short time to show:

| Cache | Key | Cleared when |
|---|---|---|
| API: a user's own permissions | `permission:{userId}` | the user's groups or direct permissions change |
| API: a role's default permissions | `role-permissions:{role}` | a group, its features, a key or role defaults change |
| Web: `IUserPermissions` | per user, 30 seconds | expires |
| Web: `MenuProvider` | per user and context, 30 seconds | expires, or when a menu item is saved in this web app |

Allow about **30 seconds** before a change shows in the web app. A role change on a user shows the next time they sign in, because roles are read from the token.

## 3. Where the code lives

Folder names are those of the sample project.

| Project | Location | What it does |
|---|---|---|
| Domain | `Entities/Permission/` | `utblAppPermission`, `utblAppPermissionCatalog`, `utblAppPermissionGroup`, `utblAppPermissionGroupDetail`, `utblAppUserPermission`, `utblAppUserPermissionGroup`, `utblAppMenuItem`, `utblAppRoleDefaultGroup` |
| Application | `DTOs/PermissionMatrix/` | DTOs, including `MenuDtos.cs` and `RoleDefaultDtos.cs` |
| Application | `Interfaces/` | `IPermissionService`, `IMenuService`, `IUserRoleProvider` |
| Application | `Helpers/UserRoleClaims.cs` | reads role names from the token |
| Infrastructure | `Permissions/` | `DynamicPermissionConvention`, `DynamicPermissionPolicyProvider`, `PermissionHandler`, `EndpointPolicyRegistry`, `WorkflowPermissionKeys`, `PaymentPermissionKeys` |
| Infrastructure | `Services/` | `EndpointDiscoveryService`, `PermissionService`, `MenuService`, `IdentityUserRoleProvider` |
| Infrastructure | `Data/` | `SeedPermissions`, `SeedMenuItems` |
| API | `Controllers/Permission/PermissionController.cs` | admin endpoints, Super Admin only |
| API | `Controllers/MyAccessController.cs` | `api/myaccess/permissions` and `api/myaccess/menu` for any signed-in user |
| Web | `Controllers/PermissionController.cs` | admin pages |
| Web | `Services/Permission/` | `IUserPermissions`, `UserPermissions` |
| Web | `Services/Menu/MenuProvider.cs` | fetches the user's menu from the API |
| Web | `ViewComponenets/SidebarMenuViewComponent.cs` and `Views/Shared/Components/SidebarMenu/Default.cshtml` | draws the sidebar |
| Web | `TagHelpers/PermissionTagHelper.cs` | the `asp-permission` attribute |
| Web | `wwwroot/js/permissions.js` and `Views/Shared/_PermissionScript.cshtml` | the `data-permission` attribute and `can()` |
| Web | `Middleware/AuthorizationExceptionMiddleware.cs` and `Services/HttpService.cs` | turn an API `403` into Access Denied (page) or a JSON `403` (AJAX) |
| Web | `Views/Permission/` | Index, Users, ManageUserPermission, Groups, ManageGroup, Menu, RoleDefaults |
| Web | `wwwroot/js/permissionmatrix/`, `wwwroot/css/permission.css` | admin page scripts and styles |

## 4. Integration steps

### 4.1 Prerequisites

- ASP.NET Core API and MVC web app, EF Core with SQL Server.
- The shared `ICacheService` (in-memory or Redis, selected by the `Caching:Provider` setting).
- The API principal carries the **user id** (`NameIdentifier` or `sub`) and **role claims**.
- The admin role is named exactly `Super Admin`.
- Roles are available either from ASP.NET Identity tables, or through your own `IUserRoleProvider` (see section 9).
- The web app's `IHttpService` sends the **signed-in user's token** to the API, and throws `UnauthorizedApiException` on `403`. The permission and menu calls are made as that user.

### 4.2 Database

Copy the eight entities from `Entities/Permission/` and create the tables with an EF migration. Keep `utblAppMenuItem` exactly as in the sample. Its `Area`, `Controller` and `Action` columns are unused but the service still writes to them.

### 4.3 API

Copy the files in section 3 for Domain, Application, Infrastructure and API, then register them as the sample API's `Program.cs` does:

- `IPermissionService` / `PermissionService`, `IMenuService` / `MenuService`, `IUserRoleProvider` / `IdentityUserRoleProvider` (scoped).
- The dynamic authorization pieces: `DynamicPermissionPolicyProvider`, `PermissionHandler`, `EndpointPolicyRegistry`, and `DynamicPermissionConvention` added to the MVC conventions. `EndpointDiscoveryService` is used by the seed.
- Run the seeds at startup, after the schema exists and in this order: `SeedPermissions.InitializeAsync`, then `SeedMenuItems.InitializeAsync`.

Add the controllers that must **not** require a key to `appsettings.json`:

```json
"PermissionSettings": {
  "IgnoreControllers": [ "Account", "Permission", "MyAccess" ]
}
```

Without `MyAccess` in this list, every non-admin user gets `403` when the web app asks for their own menu and permissions, and the sidebar comes out empty.

### 4.4 Web

Copy the web files from section 3, then register the services:

```csharp
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IUserPermissions, UserPermissions>();
builder.Services.AddScoped<IMenuProvider, MenuProvider>();
```

Add the denial middleware after the endpoint mapping, as the sample does, and keep the cookie `OnRedirectToAccessDenied` event pointing at an access-denied page:

```csharp
app.UseMiddleware<AuthorizationExceptionMiddleware>();
```

Replace any hardcoded sidebar links in your layout with the component:

```cshtml
<nav class="sidebar-nav">
    @await Component.InvokeAsync("SidebarMenu", new { context = ViewData["MenuContext"] as string ?? "Admin" })
</nav>
```

For another portal, make a thin layout that reuses the main one and only changes the menu context. Keep both `@section` lines, because any page that defines a `Styles` or `Scripts` section fails without them:

```cshtml
@{
    Layout = "~/Views/Shared/_LayoutAdmin.cshtml";
    ViewData["MenuContext"] = "HQ";
}
@section Styles { @await RenderSectionAsync("Styles", required: false) }
@section Scripts { @await RenderSectionAsync("Scripts", required: false) }
@RenderBody()
```

Then do the one-time setup for hiding buttons in section 8.1.

### 4.5 First run and verification

1. Start the API. The seeds create a permission row for every endpoint, a catalog row for every key, and the default menus.
2. Sign in as Super Admin and open `/permission`. Your controllers should appear as modules.
3. Open `/permission/menu`. No row should show a red **key missing** badge.

## 5. Defining permissions for your endpoints

- **Automatic.** Every action in a controller that is not in `IgnoreControllers` and is not `[AllowAnonymous]` requires a key. The default key is `Controller.Action` (prefixed with the area, if any).
- **Naming.** Use `Module.Read`, `Module.Write`, `Module.Delete` and `Module.Manage`. Users are normally given "all master data deletes" together, not one controller at a time.
- **Grouping keys.** Two ways:
  - **In code:** a static class such as `WorkflowPermissionKeys` or `PaymentPermissionKeys` that maps controller and action to a shared key. Both `DynamicPermissionConvention` and `EndpointDiscoveryService` must call it, so they agree. Use this for stable groupings, because it is the same in every environment.
  - **In the UI:** on the catalog page (`/permission`), edit a key and type another key. The endpoints, group assignments, user assignments and menu items using it all move to the new key. If the new key already exists they merge. This lives only in that database, so repeat it in each environment or script it.
- **Keys named in views.** Buttons and menu items refer to keys by name (section 8). Renaming or merging a key that a view uses makes that button disappear for everyone except Super Admin. Keep key names stable once pages depend on them.
- **Shared keys open every endpoint that uses them.** Giving `Applications.Read` also opens each workflow endpoint with that key. Keep the groups small for roles such as Citizen.
- **Anonymous endpoints** such as login, payment gateway returns and webhooks must carry `[AllowAnonymous]`. They are skipped and no key is created.
- **Names and descriptions.** Admins edit display names, descriptions and order on the catalog page. The seed never overwrites a name an admin has edited.

## 6. Roles, groups and role defaults

Roles come from authentication. A role grants nothing by itself. Access arrives through **permission groups mapped to the role**. This is the part that is easiest to forget.

### Steps for every role the service uses

1. **List the roles**, for example Citizen, SWO, HQ Official, Inspector.
2. **Write an access matrix** (template below): for each role, the features it needs.
3. **Create the groups.** *Permissions → Permission Groups → Create Permission Group.* Name it after a job function ("SWO Access"), add a description, tick the features, and save.
4. **Map each role to its groups.** *Permissions → Role Defaults → Edit* on the role, tick the groups, and save. Do this for **every** role, including Citizen.
5. **Test each role** with a non-admin user (section 11).
6. **Record the matrix** in your service README.

### Rules

- The role name must match the role claim value (case does not matter). `Citizen` and `citizen` match, `Citizens` does not.
- A role with no mapped groups gets no access.
- A change in Role Defaults reaches **everyone with that role** within about 30 seconds.
- A role added to a user shows up when they next sign in.
- Extra access for one user is given on *Permissions → Users → Manage Permissions*: groups, or individual permissions. Role-given groups show there as "Included automatically via role".
- You cannot remove a role default from a single user. Give that user a different, narrower role or group instead.
- **Self-registration:** the server must assign the role (for example Citizen) in code, and never read it from the request. Keep the Citizen group to the features citizens need.

### Access matrix template (copy into your service README)

| Role | Permission group(s) | Features | Menu items |
|---|---|---|---|
| Citizen | Citizen Basic | _list_ | _list_ |
| SWO | SWO Access | _list_ | _list_ |

Groups and role defaults are **data in the database**. They do not move to test or production by themselves. Keep this matrix, and a SQL seed script if you want repeatable setups, in the service repository.

## 7. Menus

The sidebar is read from `utblAppMenuItems`. The seed inserts the default menus **only when the table is empty**. After that, everything is managed on `/permission/menu`, and the seed never re-adds an item that was deleted.

### Fields

| Field | Meaning |
|---|---|
| Title | Text shown in the sidebar |
| Sort order | Lower numbers appear first. Gaps of 10 make insertion easy. |
| Icon | Font Awesome classes, for example `fa fa-cog` |
| Parent | Empty for a top-level item, or a group to nest under. Two levels only. |
| Page URL | The page the item opens, starting with `/`, for example `/Permission/Groups`. Leave empty for a group. |
| View component | Draws a built-in block instead of a link, for example `DashboardList`. Set only by developers. |
| Permission key | The key a user needs to see the item. Pick it from the list. |
| Fallback roles | Roles that see the item without the key. A temporary migration aid. |
| Show in menu | Untick to hide without deleting |

### Who sees an item

| Key | Fallback roles | Visible to |
|---|---|---|
| set | empty | users who have the key |
| empty | set | users in those roles |
| set | set | users with the key, or in one of the roles |
| empty | empty | **every signed-in user** |
| any | any | Super Admin always |

Rules of thumb:

- **Use the read key of the page the item opens.** Then the item and the page's first API call agree.
- **Never leave a link item without a key by accident.** It shows to everyone, and the page will then return `403` for people without access.
- **Fallback roles do not grant API access.** Only list a role if its users also hold the keys behind the page.
- A **group** (an item with children and no URL) shows only if at least one child is visible. Its own key and roles are ignored.
- A **view component** item shows no URL. A wrong component name breaks the sidebar on every page of that portal.
- The active item is the one with the **longest URL match** for the current page.
- A new portal needs its name added to `MenuContexts.All` and a thin layout (section 4.4).

## 8. Hiding buttons and UI by permission

Buttons, links, table columns and whole blocks can be hidden for users who lack the permission key. There are two methods, and both read the same permission list as the menu, so no extra API call is made. Hiding is cosmetic: the API still refuses the action (section 2).

### 8.1 One-time setup

Already done in the sample. For a new service:

1. **Copy** `PermissionTagHelper.cs`, `permissions.js` and `_PermissionScript.cshtml` (section 3).
2. **Register the tag helper** by adding this line to `_ViewImports.cshtml`:
   ```cshtml
   @addTagHelper *, ATOGRegistration.Web
   ```
   Use your web project's assembly name. **Area views do not inherit `Views/_ViewImports.cshtml`.** Add the line to each `Areas/<Area>/Views/_ViewImports.cshtml` as well, or put one `_ViewImports.cshtml` in the project root so it applies everywhere.
3. **Layout, one line**, after the jQuery script and before `RenderSectionAsync("Scripts")`:
   ```cshtml
   <partial name="_PermissionScript" />
   ```
   Thin layouts inherit it.
4. **CSS, one line** in the global stylesheet (`site.css`), so script-controlled elements never flash on screen:
   ```css
   [data-permission]:not(.perm-ok) { display: none !important; }
   ```

After this, no view needs to include any script or helper.

### 8.2 Which method to use

| Where the element comes from | Use |
|---|---|
| Rendered by Razor: a view, or a partial reloaded by AJAX (a grid page, for example) | `asp-permission` (server side) |
| Built by JavaScript: template strings, rows created from an API response | `data-permission` or `can()` (browser side) |
| The rule depends on the record (status is Draft, user owns it) | normal code, combined with the permission check |

A partial reloaded by AJAX is still rendered on the server, so `asp-permission` works there.

### 8.3 Razor: `asp-permission`

The element is left out of the HTML entirely when the user lacks the key. Commas mean **any of** the keys.

```cshtml
<button type="button" asp-permission="Master.Write" id="btnAdd">+ Add Block</button>

<a asp-permission="Master.Delete" data-id="@item.ID" class="action-link action-delete">Delete</a>

<div asp-permission="Master.Write,Master.Delete"> ... shown to users with either key ... </div>
```

For a table, put the attribute on **both** the header cell and the body cell, or the columns misalign:

```cshtml
<th scope="col" class="text-end pe-3" asp-permission="Master.Write,Master.Delete"></th>
...
<td class="text-end" asp-permission="Master.Write,Master.Delete">
    <a asp-permission="Master.Write"  data-path="/Admin/Masters/ManageBlock?id=@item.ID" class="action-link action-edit">Edit</a>
    <a asp-permission="Master.Delete" data-path="/Admin/Masters/DeleteBlock" data-id="@item.ID" class="action-link action-delete">Delete</a>
</td>
```

An empty `asp-permission=""` means "no restriction" and shows the element.

### 8.4 JavaScript: `data-permission` and `can()`

For content that JavaScript builds, add the attribute to the markup in the template:

```js
const html = `<button data-permission="Master.Delete" class="action-delete" data-id="${row.id}">Delete</button>`;
$("#grid").append(html);
```

`permissions.js` removes the element when the user lacks the key, including content added later by `.html()` or `.append()`. Other forms:

```html 
<button data-permission="Master.Write,Master.Delete">   <!-- any of the keys -->
<button data-permission="Master.Delete" data-permission-mode="disable">   <!-- kept, greyed out, with a tooltip -->
```

For logic in your own scripts:

```js
if (can("Master.Delete")) { /* add the Delete column */ }
```

### 8.5 Which key to use

Use the key that protects the **API call the element triggers**. Find it on `/permission`: open the module and read the endpoint list under each key.

| Element | Typical key |
|---|---|
| Open a list or page | `Module.Read` |
| Add, Edit, Save, Import, Submit | `Module.Write` |
| Delete | `Module.Delete` |
| Admin pages (dashboards, widgets, workflow, payments) | `Module.Manage` |

Where several actions share one key (for example Add and Edit both use `Master.Write`), their buttons share one rule.

### 8.6 Converting an existing view

1. **Find the role checks.** Search the views for `User.IsInRole(`.
2. **For each one, find the key.** Look up the API endpoint the button calls (for example Delete calls `/api/Block/delete`) and read its key on `/permission`.
3. **Replace the check.** Remove the `@if (User.IsInRole(...)) { ... }` wrapper and put `asp-permission="Key"` on the element itself. For table columns, use the any-of form on the `th` and `td`.
4. **Give the role the keys.** The roles that used to see the buttons must hold the keys through a group on *Role Defaults*, or they lose the buttons.
5. **Test with a non-admin user** of each role (section 11).

Before and after (Blocks grid):

```cshtml
@* before *@
@if (User.IsInRole("Super Admin") || User.IsInRole("Admin"))
{
    <a ... class="action-link action-delete">Delete</a>
}

@* after *@
<a asp-permission="Master.Delete" ... class="action-link action-delete">Delete</a>
```

Keep role checks only for pages that are deliberately Super Admin only, such as the permission admin pages.

### 8.7 Rules and pitfalls

- **A mistyped key hides the element from everyone except Super Admin.** Test every converted page with a normal user.
- **Keys that cover a whole area** (`Workflow.Manage`, `Payment.Manage`, `DashboardAdmin.Manage`, `WidgetAdmin.Manage`) give every button on those pages the same key. Split the keys on the catalog page first if you need finer control.
- **Changes take about 30 seconds** to show in the web app, and a role change on a user shows after their next sign-in.
- **Hiding does not protect.** A user who types a URL or crafts a request is stopped by the API, and by the web denial handling in section 2.
- **A grid loaded by AJAX needs a script that shows the `403` message** instead of inserting the response into the page. One global `$(document).ajaxError(...)` handler covers every page that uses jQuery.

## 9. Services whose users come from an SSO

The SSO creates users and gives roles. The service only needs to read the roles.

- Roles must be in the claims of the token the service API receives. `UserRoleClaims` accepts the identity's role claim type, `ClaimTypes.Role` and `role`.
- Replace `IdentityUserRoleProvider` with your own `IUserRoleProvider`:
  - `GetRolesAsync(userId)` is used when an admin views another user.
  - `GetAllRolesAsync()` lists roles on the Role Defaults page.
  - It can call the SSO or read roles the service stored at login.
- User ids are strings, the SSO subject.
- Two places assume a local users table and need changing: `AssignGroupsToUserAsync` and `AssignUserAccessAsync` check that the user exists in the service's own table, and the Users page lists users from `api/account/users`. Point them at the service's own list of known users.
- A new user has nothing except role defaults, so **map the roles before the first user signs in**.

## 10. Go-live checklist

Copy this into your pull request template.

- [ ] Tables created and seeds ran. `/permission` lists your endpoints as modules.
- [ ] `IgnoreControllers` includes `Account`, `Permission`, `MyAccess`, and any controller that must not need a key.
- [ ] Catalog reviewed: business names set, and keys merged where users should get them together.
- [ ] **Permission groups created** for each job function.
- [ ] **Every role mapped to its groups** on Role Defaults, including Citizen.
- [ ] Menu reviewed for every portal. Every link has a key, or is deliberately open. No row shows "key missing".
- [ ] Buttons and columns use `asp-permission` or `data-permission` with keys that exist. No `User.IsInRole` checks are left for business actions.
- [ ] Web actions that never call the API check `IUserPermissions` and throw `UnauthorizedApiException`.
- [ ] Each role tested with a **non-Super-Admin** user: the menu, the buttons, one read, one write, and one action that must be denied.
- [ ] Anonymous endpoints carry `[AllowAnonymous]`.
- [ ] Citizen access is minimal, and the API checks ownership of records.
- [ ] No secrets in config files committed to the repository.
- [ ] The access matrix is recorded in the service README.

## 11. Testing

Create one test user per role, with no direct permissions and no groups, so only role defaults apply. Sign in as that user and check:

1. `GET api/myaccess/permissions` lists exactly the keys of the role's groups.
2. `GET api/myaccess/menu?context=Admin` returns only the items the role should see.
3. The sidebar matches that list.
4. Buttons and columns that need a key the role lacks are not in the page source (View Source, search for the button text).
5. One allowed action works, and one forbidden action returns `403`.
6. Type a page URL by hand that the role has no key for. Expect the Access Denied page, or a clear message for an AJAX call.
7. Remove the group from the role, wait 30 seconds, and confirm the items disappear.

## 12. Troubleshooting

| Symptom | Likely cause | Fix |
|---|---|---|
| Menu is empty for every non-admin | `MyAccess` is missing from `IgnoreControllers`, or `IHttpService` is not sending the user's token | Fix the config. Test `api/myaccess/permissions` as that user. |
| Menu item shows but its page returns `403` | The item has no key (so everyone sees it), or a fallback role the users lack keys for | Set the key. Give the role's users the keys. |
| Menu item is missing for a user | The user lacks the item's key, or the key is wrong | Check the "key missing" badge. Add the key to a group the user has. |
| New user gets `403` everywhere | No groups, and the role has no defaults | Map the role on Role Defaults. |
| Role Defaults saved, no effect | Role name differs from the claim, token issued before the role was added, or the 30-second cache | Check the claim value. Sign in again. Wait. |
| Renamed a key and its endpoints now return `403` | The API enforces keys as they were at startup | Restart the API (see section 14). |
| Module or endpoint missing on `/permission` | The key was remapped and has no catalog row, or the endpoint is anonymous or in an ignored controller | Restart to re-seed. Check `IgnoreControllers`. |
| Two sidebar items highlighted | Two items share the same URL | Give them different URLs. |
| Sidebar breaks on every page of a portal | A menu row has an unknown view component name | Set `IsActive = 0` on that row in SQL, then fix it. |
| Group created but empty | The save failed after the group was created | Edit the group and tick the features again. |
| `asp-permission` appears as text in the page source and the button never hides | The tag helper is not registered for that view | Add `@addTagHelper *, ATOGRegistration.Web` to the `_ViewImports.cshtml` that applies to it, including the area's own file (section 8.1). |
| Button hidden for everyone except Super Admin | Mistyped key, or the role's users lack the key | Check the key on `/permission`. Give the role a group that has it. |
| Script-built button flashes, or `can is not defined` | The CSS rule is missing, or `_PermissionScript` is not in the layout | Add the rule and the partial (section 8.1). |
| Table columns misaligned after hiding | The attribute is on the `td` but not on the `th`, or the other way round | Put the same attribute on both. |
| Access Denied page appears inside a tab or grid | An AJAX request was treated as a page request, or the page script inserts the response | Make the middleware recognise AJAX requests, and show the JSON `message` in the page script. |
| A page opens for a user without the key, with empty data | The action never calls the API, so nothing returns `403` | Add the `IUserPermissions` check from section 2. |

## 13. Security notes

- The **API enforces access**. Never rely on a hidden menu item or button.
- **Super Admin bypasses everything.** Limit who holds it.
- **Self-registration:** assign the role on the server only, and keep the Citizen group small.
- **Ownership is not covered.** The matrix opens features, not rows. The service must check that a user only reaches their own records.
- **Shared keys are coarse.** One key can open many endpoints. Review what each key covers before putting it in a public-facing role.
- **Secrets** (database passwords, mail passwords, JWT signing keys, Redis passwords) belong in user secrets, environment variables or a vault, never in committed config.
- The admin pages and `PermissionController` are Super Admin only. Keep it that way.
- The permission keys of the signed-in user are written into their own page so `can()` works. They contain nothing the user cannot already see.

## 14. Known limits and not yet built

- **Key renames and the running API.** The authorization filter for each endpoint is built at startup, so a key renamed in the UI may only be enforced after the API restarts. Verify this in your service. Until it is made dynamic, restart after renaming keys.
- **Web actions that never call the API** are not protected by the API's `403`. They need the explicit check in section 2.
- **Keys named in views** are not updated when an admin renames or merges a key. Keep key names stable once pages use them.
- **No per-user deny.** A role default cannot be removed from one user.
- **Menus:** two levels, internal URLs only, and roles change at the next sign-in.
- **Seeds only insert.** A deleted default menu item is not restored.

## 15. Admin pages quick reference

All of these are Super Admin only.

| URL | Purpose |
|---|---|
| `/permission` | Catalog: modules, keys, endpoints. Edit names, descriptions and keys. |
| `/permission/users` | Find users (search by name, email or role), then Manage Permissions |
| `/permission/groups` | Create and edit permission groups |
| `/permission/roledefaults` | Map roles to permission groups |
| `/permission/menu` | Manage the sidebar menu of each portal |

---

__Last updated: 2026-11-28.
