# SSO Account Service — Upgrade Guide (superseded)

> **Superseded on 2026-12-10.** Sikkim GO is now the only identity provider for every service. There is no
> `AccountSettings:Provider` switch any more, and no Identity or Hybrid mode: `SsoAccountService` and the synced directory
> are always used, and the API accepts Sikkim GO tokens only.
>
> - Setup and behaviour: [docs/sso_directory_api.md](docs/sso_directory_api.md)
> - What changed, and the database plan for the remaining `AspNetUsers` foreign keys:
>   [docs/sso_identity_tables_retirement.md](docs/sso_identity_tables_retirement.md)
>
> `remove-identity-foreign-keys.sql` still works for dropping the foreign keys by hand (back up first, preview with
> `@Apply = 0`). Phase 2 of the plan above replaces it with an EF migration.
