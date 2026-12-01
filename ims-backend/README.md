# IMS Backend

Inventory Management System API: .NET 10, EF Core, PostgreSQL. See [docs/PROJECT_PLAN.md](docs/PROJECT_PLAN.md).

## Run

From this folder:

```
dotnet user-secrets set "JwtSettings:Secret" "<at least 32 random characters>" --project src/IMS.API
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5433;Database=ims;Username=<user>;Password=<password>" --project src/IMS.API
dotnet user-secrets set "SeedAdmin:Username" "admin" --project src/IMS.API
dotnet user-secrets set "SeedAdmin:Password" "<8+ characters>" --project src/IMS.API
dotnet run --project src/IMS.API -- --migrate-database
dotnet run --project src/IMS.API -- --import-items ../../docs/data/stock-2026-02.csv
dotnet run --project src/IMS.API
```

The migrate step creates the tables, permissions, Main Store and first admin. It is safe to run again, and is needed after every new migration. The admin is only created while there are no users.

The import step is optional. It adds the 56 items from the February 2026 sheet and skips existing SKUs.

Two more optional steps, both safe to run again:

```
dotnet run --project src/IMS.API -- --seed-defaults
dotnet run --project src/IMS.API -- --import-audit ../../docs/data/store-audit-2026-05.xlsx --with-stock
```

`--seed-defaults` adds 7 roles, 4 sub-stores, 10 users and the approval steps, only where they are missing. Each new user gets a random first password, printed once; set `SeedDefaults:Password` to choose one for all.

`--import-audit` adds the new items of a monthly audit sheet (new ones as Passive). With `--with-stock` it also enters the opening stock of the main store and the sub-stores, which is possible only once. The same import, with a check before saving, is on the Excel import page (permission `DATA_IMPORT.CREATE`).

Swagger: http://localhost:5080/swagger

## Test

```
dotnet test tests/IMS.Application.Tests
```

The stock tests need a real PostgreSQL and are skipped without it. They create and drop their own `ims_test_*` databases:

```
$env:IMS_TEST_DB = "Host=localhost;Port=5433;Username=<user>;Password=<password>"
dotnet test tests/IMS.Integration.Tests
```
