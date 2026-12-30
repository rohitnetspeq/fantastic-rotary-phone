# Permission Matrix

This document defines the mandatory permissions assigned to each application role.

## Roles

The following roles are covered by this permission matrix:

- Admin
- Inspectors
- SWO
- HQ Official

---

## Permission Matrix

| Permission | Admin | Inspectors | SWO | HQ Official |
|---|:---:|:---:|:---:|:---:|
| `Applications.Read` | ✓ | ✓ | ✓ | ✓ |
| `Applications.Write` |  | ✓ | ✓ |  |
| `Dashboard.User.Read` | ✓ | ✓ | ✓ | ✓ |
| `Dashboard.User.Write` | ✓ | ✓ | ✓ | ✓ |
| `Files.Delete` |  | ✓ |  |  |
| `Files.Read` | ✓ | ✓ | ✓ | ✓ |
| `Files.Write` |  | ✓ | ✓ |  |
| `FormBuilder.GetActive` |  | ✓ |  |  |
| `FormBuilder.Read` |  | ✓ | ✓ |  |
| `FormSubmissions.GetFormForEdit` | ✓ | ✓ | ✓ | ✓ |
| `FormSubmissions.Read` | ✓ | ✓ | ✓ | ✓ |
| `FormSubmissions.Update` |  | ✓ | ✓ | ✓ |
| `FormSubmissions.Write` |  | ✓ | ✓ | ✓ |
| `Master.Read` | ✓ | ✓ | ✓ | ✓ |
| `Official.Mapping.Write` | ✓ |  |  |  |
| `Official.Read` | ✓ |  |  | ✓ |
| `Official.Write` | ✓ |  |  |  |
| `Profile.Read` | ✓ | ✓ | ✓ | ✓ |

---

## Mandatory Permissions by Role

### Admin

Admins must have the following permissions:

- `Applications.Read`
- `Dashboard.User.Read`
- `Dashboard.User.Write`
- `Files.Read`
- `FormSubmissions.GetFormForEdit`
- `FormSubmissions.Read`
- `Master.Read`
- `Official.Mapping.Write`
- `Official.Read`
- `Official.Write`
- `Profile.Read`

---

### Inspectors

Inspectors must have the following permissions:

- `Applications.Read`
- `Applications.Write`
- `Dashboard.User.Read`
- `Dashboard.User.Write`
- `Files.Delete`
- `Files.Read`
- `Files.Write`
- `FormBuilder.GetActive`
- `FormBuilder.Read`
- `FormSubmissions.GetFormForEdit`
- `FormSubmissions.Read`
- `FormSubmissions.Update`
- `FormSubmissions.Write`
- `Master.Read`
- `Profile.Read`

> **Note:** `FormBuilder.GetActive` is required for Inspectors.

---

### SWO

SWO users must have the following permissions:

- `Applications.Read`
- `Applications.Write`
- `Dashboard.User.Read`
- `Dashboard.User.Write`
- `Files.Read`
- `Files.Write`
- `FormBuilder.Read`
- `FormSubmissions.GetFormForEdit`
- `FormSubmissions.Read`
- `FormSubmissions.Update`
- `FormSubmissions.Write`
- `Master.Read`
- `Profile.Read`

---

### HQ Official

HQ Officials must have the following permissions:

- `Applications.Read`
- `Dashboard.User.Read`
- `Dashboard.User.Write`
- `Files.Read`
- `FormSubmissions.GetFormForEdit`
- `FormSubmissions.Read`
- `FormSubmissions.Update`
- `FormSubmissions.Write`
- `Master.Read`
- `Official.Read`
- `Profile.Read`

---

## Permission Summary

### Application Permissions

| Permission | Admin | Inspectors | SWO | HQ Official |
|---|:---:|:---:|:---:|:---:|
| `Applications.Read` | ✓ | ✓ | ✓ | ✓ |
| `Applications.Write` |  | ✓ | ✓ |  |

### Dashboard Permissions

| Permission | Admin | Inspectors | SWO | HQ Official |
|---|:---:|:---:|:---:|:---:|
| `Dashboard.User.Read` | ✓ | ✓ | ✓ | ✓ |
| `Dashboard.User.Write` | ✓ | ✓ | ✓ | ✓ |

### File Permissions

| Permission | Admin | Inspectors | SWO | HQ Official |
|---|:---:|:---:|:---:|:---:|
| `Files.Read` | ✓ | ✓ | ✓ | ✓ |
| `Files.Write` |  | ✓ | ✓ |  |
| `Files.Delete` |  | ✓ |  |  |

### Form Builder Permissions

| Permission | Admin | Inspectors | SWO | HQ Official |
|---|:---:|:---:|:---:|:---:|
| `FormBuilder.GetActive` |  | ✓ |  |  |
| `FormBuilder.Read` |  | ✓ | ✓ |  |

### Form Submission Permissions

| Permission | Admin | Inspectors | SWO | HQ Official |
|---|:---:|:---:|:---:|:---:|
| `FormSubmissions.GetFormForEdit` | ✓ | ✓ | ✓ | ✓ |
| `FormSubmissions.Read` | ✓ | ✓ | ✓ | ✓ |
| `FormSubmissions.Update` |  | ✓ | ✓ | ✓ |
| `FormSubmissions.Write` |  | ✓ | ✓ | ✓ |

### Master Data Permissions

| Permission | Admin | Inspectors | SWO | HQ Official |
|---|:---:|:---:|:---:|:---:|
| `Master.Read` | ✓ | ✓ | ✓ | ✓ |

### Official Permissions

| Permission | Admin | Inspectors | SWO | HQ Official |
|---|:---:|:---:|:---:|:---:|
| `Official.Mapping.Write` | ✓ |  |  |  |
| `Official.Read` | ✓ |  |  | ✓ |
| `Official.Write` | ✓ |  |  |  |

### Profile Permissions

| Permission | Admin | Inspectors | SWO | HQ Official |
|---|:---:|:---:|:---:|:---:|
| `Profile.Read` | ✓ | ✓ | ✓ | ✓ |

### Workflow Permissions

The workflow uses the permissions above, so officers need **no extra workflow permissions**. Endpoint permission only opens the feature; the workflow itself decides who may act on which application (their step, role and zone). Tasks are never claimed or released by hand: the first eligible officer to act on an application takes it.

| Workflow capability | Permission |
|---|---|
| See workflow status, history and your buttons (Application List, application details) | `Applications.Read` |
| Take workflow actions (approve, return, convert, reject, resubmit, mark certificate generated) | `Applications.Write` |
| Workflow figures on dashboards | `Dashboard.User.Read` |
| Design workflows, services, migration, admin move | `Workflow.Manage` (Super Admin passes automatically) |

> **Note:** an HQ Official who is given a step in a workflow also needs `Applications.Write`.

### Payment Permissions

Paying needs no extra permission and does not depend on the workflow: any page can offer a fee that is set up in Admin → Payments, and each purpose is paid once per record. When the application's workflow waits for that purpose (a Wait for Event step), the payment moves it on. Gateway returns and webhooks are anonymous and verified by the gateway's hash or signature.

| Payment capability | Permission |
|---|---|
| See an application's fee and its payments, and the fee of the current stage (fee stages) | `Applications.Read` |
| Pay a fee online | `Applications.Write` |
| Merchant accounts, fee lines, fee stages, transaction register | `Payment.Manage` (Super Admin passes automatically) |

---

## Permission Naming Convention

Permissions follow the general format:

```text
<Resource>.<Action>