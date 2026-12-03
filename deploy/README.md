# Deploying IMS on a Windows server (IIS)

One IIS site holds everything: the API serves the web application from its `wwwroot` folder, so no reverse proxy and no CORS are needed, and the API sees each user's real IP address (used by the sign-in rate limit and the audit log).

## 1. On the server, install once

1. **IIS**: Server Manager → Add Roles and Features → Web Server (IIS). The default features are enough.
2. **ASP.NET Core 10 Hosting Bundle** from https://dotnet.microsoft.com/download/dotnet/10.0 (the "Hosting Bundle" link under ASP.NET Core Runtime). Install it **after** IIS, then run `iisreset`.
3. **PostgreSQL 17** from https://www.postgresql.org/download/windows/. Keep it listening on localhost only, and do not open port 5432 in the firewall.

Node.js and the .NET SDK are not needed on the server.

## 2. Database

In pgAdmin or `psql`, as the `postgres` user:

```sql
CREATE ROLE ims_app LOGIN PASSWORD 'a-long-password';
CREATE DATABASE ims OWNER ims_app;
```

To bring the existing data from the development PC:

```powershell
# On the development PC
& "C:\Program Files\PostgreSQL\17\bin\pg_dump.exe" -h localhost -U postgres -Fc -f ims.dump <current database name>
# On the server, after copying ims.dump
& "C:\Program Files\PostgreSQL\17\bin\pg_restore.exe" -h localhost -U postgres -d ims --no-owner --role=ims_app ims.dump
```

Also copy the uploaded files (photos, purchase attachments) from `ims-backend\src\IMS.API\App_Data\uploads` on the PC to the server's `Storage:Root` folder (step 4).

## 3. Build and copy the application

On the development PC, from the project folder:

```powershell
powershell -ExecutionPolicy Bypass -File deploy\publish.ps1
```

Copy the folder `publish\IMS` to the server, for example to `C:\inetpub\IMS`.

## 4. Settings

In `C:\inetpub\IMS`, copy `appsettings.Production.example.json` to `appsettings.Production.json` and fill it in:

| Setting | Value |
|---|---|
| `ConnectionStrings:DefaultConnection` | The `ims_app` user and password from step 2 |
| `JwtSettings:Secret` | A new random secret (command below); never the development one |
| `Storage:Root` | A folder outside the site, for example `C:\IMS-Data\uploads` |
| `SeedAdmin` | Used only when the database has no admin yet; remove it after the first run |

A random secret:

```powershell
$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)
```

## 5. Create or update the database tables

```powershell
cd C:\inetpub\IMS
$env:ASPNETCORE_ENVIRONMENT = "Production"
.\IMS.API.exe --migrate-database
# Only for a new, empty database: roles, sub-stores, default users and approval steps
.\IMS.API.exe --seed-defaults
```

`--migrate-database` also adds the technicians from `seed\technicians.xlsx` (password `Army@1234`).

## 6. IIS site

1. IIS Manager → Application Pools → Add: name `IMS`, .NET CLR version **No Managed Code**.
2. Sites → Add Website: name `IMS`, physical path `C:\inetpub\IMS`, application pool `IMS`, binding http, port 80.
3. Give the pool write access to the uploads folder:
   ```powershell
   New-Item -ItemType Directory -Force C:\IMS-Data\uploads
   icacls C:\IMS-Data\uploads /grant "IIS AppPool\IMS:(OI)(CI)M"
   ```
4. Open port 80 (and 443 for HTTPS) in Windows Firewall and in the cloud provider's firewall or security group.

Open `http://<server address>/` in a browser.

## 7. HTTPS

Without HTTPS, passwords and sign-in tokens cross the internet unencrypted. Point a domain name at the server and use win-acme (https://www.win-acme.com/), which installs a free Let's Encrypt certificate into IIS and renews it. A certificate cannot be issued for a bare IP address.

## Updating to a new version

1. Run `deploy\publish.ps1` on the PC.
2. On the server, put a file named `app_offline.htm` into `C:\inetpub\IMS` (IIS stops the application and shows that page).
3. Copy the new files over the old ones, **keeping `appsettings.Production.json`**.
4. Run `.\IMS.API.exe --migrate-database` with `ASPNETCORE_ENVIRONMENT=Production`.
5. Delete `app_offline.htm`.

Back up the database (`pg_dump`) and `C:\IMS-Data\uploads` before every update, and regularly.

## If the site does not start

- HTTP 500.19 or 500.30: install or repair the Hosting Bundle, then `iisreset`.
- To see the error, set `stdoutLogEnabled="true"` in `web.config`, create a `logs` folder and give the pool write access to it. Turn it off again afterwards.
