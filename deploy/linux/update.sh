#!/usr/bin/env bash
# Pulls the latest code from GitHub, builds the web application and the API, and puts them live.
# Run on the server:  bash /opt/ims/src/deploy/linux/update.sh        (or give a branch: ... update.sh main)
set -euo pipefail

SRC=/opt/ims/src                              # the git clone; never edit code here
APP=/var/www/ims                              # what the service runs
SETTINGS=/etc/ims/appsettings.Production.json # the server's own settings, kept outside the code
BRANCH=${1:-main}
OUT=$(mktemp -d)
trap 'rm -rf "$OUT"' EXIT

echo "==> 1/5 Getting the code ($BRANCH)"
cd "$SRC"
git fetch --prune origin "$BRANCH"
# The server never changes code, so take GitHub's version exactly (the build rewrites a tracked file).
git reset --hard "origin/$BRANCH"
echo "    $(git log -1 --format='%h %s (%an, %ar)')"

echo "==> 2/5 Building the web application"
cd "$SRC/ims-frontend"
npm ci --no-audit --no-fund
npm run build

echo "==> 3/5 Building the API"
dotnet publish "$SRC/ims-backend/src/IMS.API" -c Release -o "$OUT/app" --nologo
mkdir -p "$OUT/app/wwwroot" "$OUT/app/seed"
cp -r "$SRC/ims-frontend/dist/." "$OUT/app/wwwroot/"
if [ -f "$SRC/ims-backend/docs/data/technicians.xlsx" ]; then cp "$SRC/ims-backend/docs/data/technicians.xlsx" "$OUT/app/seed/"; fi
cp "$SETTINGS" "$OUT/app/appsettings.Production.json"

echo "==> 4/5 Putting it live and updating the database"
sudo systemctl stop ims
sudo rsync -a --delete "$OUT/app/" "$APP/"
sudo chown -R www-data:www-data "$APP"
sudo chmod 640 "$APP/appsettings.Production.json"
cd "$APP"
sudo -u www-data env ASPNETCORE_ENVIRONMENT=Production DOTNET_ENVIRONMENT=Production /usr/bin/dotnet IMS.API.dll --migrate-database

echo "==> 5/5 Starting"
sudo systemctl start ims
sleep 3
if systemctl is-active --quiet ims; then
  echo "Done. IMS is running."
else
  echo "IMS did not start. See: sudo journalctl -u ims -n 100 --no-pager"; exit 1
fi
