# Builds the web application and the API into one folder for IIS: publish\IMS
# Run from anywhere:  powershell -ExecutionPolicy Bypass -File deploy\publish.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'publish\IMS'

Write-Host '1/3 Building the web application...'
Push-Location (Join-Path $root 'ims-frontend')
# npm ci would delete node_modules under a running development server; install only when missing.
if (-not (Test-Path node_modules)) { npm ci; if ($LASTEXITCODE) { throw 'npm ci failed' } }
npm run build
if ($LASTEXITCODE) { throw 'Web application build failed' }
Pop-Location

Write-Host '2/3 Publishing the API...'
if (Test-Path $out) {
    # Keep the server's own settings and uploads if this folder was copied back from a server.
    Get-ChildItem $out -Exclude 'appsettings.Production.json', 'App_Data' | Remove-Item -Recurse -Force
}
dotnet publish (Join-Path $root 'ims-backend\src\IMS.API') -c Release -o $out
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

Write-Host '3/3 Adding the web application and seed data...'
Copy-Item (Join-Path $root 'ims-frontend\dist') (Join-Path $out 'wwwroot') -Recurse -Force
New-Item -ItemType Directory -Force (Join-Path $out 'seed') | Out-Null
$sheet = Join-Path $root 'ims-backend\docs\data\technicians.xlsx'
if (Test-Path $sheet) { Copy-Item $sheet (Join-Path $out 'seed\technicians.xlsx') -Force }
Copy-Item (Join-Path $PSScriptRoot 'appsettings.Production.example.json') $out -Force

Write-Host "Done: $out"
Write-Host 'Copy this folder to the server. Do not copy appsettings.Production.json from one server to another.'
