# Deploying IMS on Ubuntu 26.04 LTS (from GitHub)

The whole project is cloned from GitHub onto the server and built there. After a change you push to GitHub and run one
script on the server (`update.sh`); it pulls, builds and restarts.

```
https://ims.tilbd.net ──► nginx :443 ──► IMS service (dotnet, 127.0.0.1:5000) ──► PostgreSQL 19 (localhost)
                                          serves the pages and /api
```

| What | Where |
|---|---|
| Code (git clone) | `/opt/ims/src` |
| Running application | `/var/www/ims` |
| Server settings (passwords, secret) | `/etc/ims/appsettings.Production.json` |
| Uploaded files (photos, invoices) | `/var/lib/ims/uploads` |
| Logs | `sudo journalctl -u ims -f` |

Run everything below as your normal user (`til-ims`); `sudo` is written where it is needed. Every command is for
**Ubuntu 26.04 LTS (resolute)**; they work on 24.04 as well.

## Before you start: on the development PC

The server builds only what is on GitHub, so everything must be committed and pushed to `main` first, including this
`deploy/linux` folder and `.gitattributes`:

```powershell
cd C:\xampp\htdocs\INVENTORY-TIL
git status            # check nothing is left out
git add -A
git commit -m "Ready for the server"
git push origin main
```

Have ready: an SSH login to the server, and WinSCP (or `scp`) to copy the database dump and the uploaded files
(steps 3 and 5).

| Server | |
|---|---|
| Address | `172.25.2.63` (a private address: reachable inside the office network or over its VPN) |
| SSH port | `2424` |
| User | `til-ims` |

```powershell
ssh -p 2424 til-ims@172.25.2.63
```

In WinSCP: protocol SFTP, host `172.25.2.63`, port `2424`, user `til-ims`.

---

## 0. Check the server

```bash
lsb_release -a     # Ubuntu 26.04 ... resolute
free -h            # memory: building needs about 2 GB; with less, add swap (below)
df -h /            # at least 10 GB free
```

With less than 4 GB of memory, give the build some swap (only if `free -h` shows Swap 0 or under 2 GB):

```bash
sudo fallocate -l 4G /swapfile2 && sudo chmod 600 /swapfile2
sudo mkswap /swapfile2 && sudo swapon /swapfile2
echo '/swapfile2 none swap sw 0 0' | sudo tee -a /etc/fstab
```

Set the server clock to Bangladesh time (the backup times and logs then read in local time; the application itself
already works in Bangladesh time):

```bash
sudo timedatectl set-timezone Asia/Dhaka
timedatectl
```

## 1. Install the software (once)

```bash
sudo apt update && sudo apt upgrade -y
sudo apt install -y git nginx unzip rsync curl ca-certificates gnupg

# Libraries .NET needs (the installer below does not add them). The -dev packages bring in whichever
# version of ICU and OpenSSL this Ubuntu release has, so the line is the same on 24.04 and 26.04.
sudo apt install -y libc6 libgcc-s1 libstdc++6 tzdata zlib1g libicu-dev libssl-dev

# Node.js 24 (to build the web application)
curl -fsSL https://deb.nodesource.com/setup_24.x | sudo -E bash -
sudo apt install -y nodejs

# .NET 10 SDK. The project needs SDK 10.0.301 or later. Ubuntu's own dotnet-sdk-10.0 package is built from source and
# carries only the 10.0.1xx SDK, which the project refuses, so use Microsoft's installer:
curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
sudo bash /tmp/dotnet-install.sh --channel 10.0 --install-dir /usr/share/dotnet
sudo ln -sf /usr/share/dotnet/dotnet /usr/bin/dotnet

# PostgreSQL 19, the same version as the development PC (a dump cannot be restored into an older version).
# Ubuntu's own PostgreSQL is older (16 on 24.04, 18 on 26.04), so add the official PostgreSQL repository first:
sudo apt install -y postgresql-common
sudo /usr/share/postgresql-common/pgdg/apt.postgresql.org.sh -y
sudo apt install -y postgresql-19
```

Check:

```bash
node -v                  # v24...
dotnet --list-sdks       # 10.0.3xx or later
psql --version           # 19...
sudo systemctl status postgresql nginx --no-pager
```

To update .NET later, run the two `dotnet-install` lines again. Node.js and PostgreSQL update with `sudo apt upgrade`.

Ubuntu installs security updates on its own (unattended-upgrades). Check it is on:

```bash
sudo dpkg-reconfigure -plow unattended-upgrades    # answer Yes
```

## 2. Firewall

**Careful: SSH runs on port 2424 here, not 22.** If the firewall is switched on without allowing SSH's real port, the
SSH session is cut and you are locked out. Check which port SSH listens on:

```bash
sudo ss -tlnp | grep -E 'sshd|ssh'
```

- Shows `:2424`: SSH itself listens on 2424.
- Shows `:22`: something in front of the server (the hypervisor or router) forwards 2424 to 22.

Allowing both is safe either way:

```bash
sudo ufw allow 2424/tcp
sudo ufw allow OpenSSH          # port 22
sudo ufw allow 'Nginx Full'     # ports 80 and 443
sudo ufw enable
sudo ufw status
```

Before you close the current SSH window, open a **second** one (`ssh -p 2424 til-ims@172.25.2.63`) to make sure you
can still get in. If not, run `sudo ufw disable` in the first window.

PostgreSQL listens on localhost only; do not open port 5432.

## 3. Database

```bash
sudo -u postgres psql
```

```sql
CREATE ROLE ims_app LOGIN PASSWORD 'a-long-password';
CREATE DATABASE ims OWNER ims_app;
\q
```

### Bring the existing data from the development PC

On the development PC (PowerShell). The development database is on PostgreSQL 19, port 5433:

```powershell
& "C:\Program Files\PostgreSQL\19\bin\pg_dump.exe" -h localhost -p 5433 -U postgres -Fc -f ims.dump ims
```

Copy `ims.dump` to the server's `/tmp` (WinSCP, or `scp -P 2424 ims.dump til-ims@172.25.2.63:/tmp/`), then on the
server:

```bash
sudo -u postgres pg_restore -d ims --no-owner --role=ims_app /tmp/ims.dump
rm /tmp/ims.dump
```

Skip this for a new, empty system.

## 4. Get the code from GitHub

The repository is private, so the server gets its own read-only key:

```bash
ssh-keygen -t ed25519 -C "ims-server" -f ~/.ssh/ims_deploy -N ""
cat ~/.ssh/ims_deploy.pub
```

On GitHub: repository → **Settings → Deploy keys → Add deploy key**, paste the key, leave *Allow write access* off.

```bash
cat >> ~/.ssh/config <<'EOF'
Host github.com
  IdentityFile ~/.ssh/ims_deploy
  IdentitiesOnly yes
EOF
chmod 600 ~/.ssh/config

sudo mkdir -p /opt/ims && sudo chown $USER:$USER /opt/ims
git clone git@github.com:rajibhossainimran/ims-til.git /opt/ims/src
```

## 5. Folders and settings

```bash
sudo mkdir -p /var/www/ims /var/lib/ims/uploads /etc/ims
sudo chown -R www-data:www-data /var/www/ims /var/lib/ims

sudo cp /opt/ims/src/deploy/linux/appsettings.Production.example.json /etc/ims/appsettings.Production.json
sudo chmod 640 /etc/ims/appsettings.Production.json
sudo chown root:$USER /etc/ims/appsettings.Production.json

# A new random secret for the sign-in tokens; never reuse the development one
openssl rand -base64 48

sudo nano /etc/ims/appsettings.Production.json
```

| Setting | Value |
|---|---|
| `ConnectionStrings:DefaultConnection` | The `ims_app` password from step 3 |
| `JwtSettings:Secret` | The output of `openssl rand -base64 48` |
| `Storage:Root` | Leave `/var/lib/ims/uploads` |
| `SeedAdmin` | Only for a new database without an admin; remove it after the first run. With restored data, delete it now |

### Uploaded files from the development PC

Copy the contents of the PC's uploads folder (the `Storage:Root` of the development settings, by default
`ims-backend\src\IMS.API\App_Data\uploads`) to the server's `/tmp/uploads`, then:

```bash
sudo rsync -a /tmp/uploads/ /var/lib/ims/uploads/
sudo chown -R www-data:www-data /var/lib/ims/uploads
rm -rf /tmp/uploads
```

## 6. Service and nginx

```bash
sudo cp /opt/ims/src/deploy/linux/ims.service /etc/systemd/system/ims.service
sudo systemctl daemon-reload
sudo systemctl enable ims

sudo cp /opt/ims/src/deploy/linux/nginx-ims.conf /etc/nginx/sites-available/ims
sudo ln -sf /etc/nginx/sites-available/ims /etc/nginx/sites-enabled/ims
sudo rm -f /etc/nginx/sites-enabled/default
sudo nginx -t && sudo systemctl reload nginx
```

## 7. First build

```bash
bash /opt/ims/src/deploy/linux/update.sh
```

It builds everything, updates the database tables (`--migrate-database`, which also adds the Dhaka Cantonment zones
and the technicians) and starts the service. Open `http://172.25.2.63/` in a browser.

If SSH works but this page does not open, port 80 is not reaching the server: when the server is a virtual machine
whose SSH arrives through a forwarded port (2424 to 22), ports 80 and 443 have to be forwarded to it the same way. Ask
whoever manages the hypervisor or router.

**Only for a new, empty database**, add the starting roles, sub-stores, zone in-charges and users once:

```bash
cd /var/www/ims
sudo -u www-data env ASPNETCORE_ENVIRONMENT=Production dotnet IMS.API.dll --seed-defaults
```

It prints each new user's password once; note them.

### Check that everything works

1. `http://172.25.2.63/` shows the login page with the office photo.
2. Sign in: with restored data, the same users and passwords as on the development PC; with a new database, the
   `SeedAdmin` user from step 5.
3. Open an old purchase and view its attached invoice (the uploads were copied), then upload a small file.
4. `sudo systemctl status ims` says *active (running)*; after `sudo reboot` the site comes back by itself.
5. Remove `SeedAdmin` from `/etc/ims/appsettings.Production.json` if it is still there.

## 8. HTTPS for ims.tilbd.net (company certificate)

The company has a **wildcard certificate for `*.tilbd.net`** from GoGetSSL (valid until **16 March 2027**). It covers
`ims.tilbd.net`, so no Let's Encrypt is needed. Of the four files received, three are used:

| File | What it is | Used |
|---|---|---|
| `STAR_tilbd_net.crt` | The certificate for `*.tilbd.net` | Yes |
| `CABundle.crt` | The GoGetSSL chain that browsers need to trust it | Yes, joined after the certificate |
| `star_tilbd_net.key` | The **private key**. Secret: never into git, e-mail or chat | Yes |
| `_.tilbd.net.csr` | The request the certificate was ordered with | No, only for re-ordering |

### 8.1 The name points at the server

`ims.tilbd.net` must lead to the server (an `A` record to `172.25.2.63` for the office network, or to the public IP
that forwards to it). Check from a PC on the network:

```powershell
nslookup ims.tilbd.net
```

### 8.2 Copy the files to the server

With WinSCP (SFTP, `172.25.2.63`, port `2424`) copy `STAR_tilbd_net.crt`, `CABundle.crt` and `star_tilbd_net.key` to
`/tmp/ssl/` on the server. Or from PowerShell on the PC:

```powershell
ssh -p 2424 til-ims@172.25.2.63 "mkdir -p /tmp/ssl"
cd E:\Til_Final_certificates\Til_Final_certificates
scp -P 2424 STAR_tilbd_net.crt CABundle.crt star_tilbd_net.key til-ims@172.25.2.63:/tmp/ssl/
```

### 8.3 Install them

```bash
sudo mkdir -p /etc/ssl/tilbd

# The certificate first, then the chain, in one file
cat /tmp/ssl/STAR_tilbd_net.crt /tmp/ssl/CABundle.crt | sudo tee /etc/ssl/tilbd/fullchain.crt > /dev/null
sudo cp /tmp/ssl/star_tilbd_net.key /etc/ssl/tilbd/star_tilbd_net.key

# Only root may read the key (nginx reads it as root when it starts)
sudo chown -R root:root /etc/ssl/tilbd
sudo chmod 644 /etc/ssl/tilbd/fullchain.crt
sudo chmod 600 /etc/ssl/tilbd/star_tilbd_net.key

# The copies in /tmp are no longer needed
rm -rf /tmp/ssl
```

Check that the key belongs to the certificate (both lines must be the same):

```bash
sudo openssl x509 -in /etc/ssl/tilbd/fullchain.crt -noout -pubkey | openssl sha256
sudo openssl pkey -in /etc/ssl/tilbd/star_tilbd_net.key -pubout | openssl sha256
```

### 8.4 Switch nginx to HTTPS

```bash
cd /opt/ims/src && git pull
sudo cp /opt/ims/src/deploy/linux/nginx-ims-ssl.conf /etc/nginx/sites-available/ims
sudo nginx -t && sudo systemctl reload nginx
sudo ufw allow 'Nginx Full'     # ports 80 and 443, if not done in step 2
```

`nginx -t` must say *syntax is ok* and *test is successful* before the reload; if not, nothing changes and the old
site keeps working.

If ports 80 and 443 reach the server through forwarding (like SSH on 2424), port **443** must be forwarded as well.

### 8.5 Test

```bash
curl -I https://ims.tilbd.net        # HTTP/2 200
curl -I http://ims.tilbd.net         # 301, Location: https://ims.tilbd.net/
echo | openssl s_client -connect ims.tilbd.net:443 -servername ims.tilbd.net 2>/dev/null | grep -E "subject=|issuer=|Verify return"
#   subject=CN=*.tilbd.net, issuer=...GoGetSSL RSA DV CA, Verify return code: 0 (ok)
```

In a browser: **https://ims.tilbd.net/** shows the padlock, and `http://ims.tilbd.net` or `http://172.25.2.63` goes to it
by itself. Users should use the name from now on: opened by IP address over `https://`, the browser warns, because the
certificate is for the name.

### 8.6 Renewing before 16 March 2027

The certificate does **not** renew itself. Before it expires, order the renewal from GoGetSSL (the `.csr` file can be
used again), then repeat 8.2 and 8.3 with the new `STAR_tilbd_net.crt` and `CABundle.crt` (and the new key, if a new
one was made), and reload nginx:

```bash
sudo nginx -t && sudo systemctl reload nginx
```

See how long is left at any time:

```bash
sudo openssl x509 -in /etc/ssl/tilbd/fullchain.crt -noout -enddate
```

Put a reminder in the calendar for **February 2027**.

---

## Every update after a change

1. On the development PC: commit and push to GitHub (`main`).
2. On the server:

   ```bash
   bash /opt/ims/src/deploy/linux/update.sh
   ```

That is all: it pulls, builds, updates the database and restarts. Users are signed out for a few seconds.

## Useful commands

```bash
sudo systemctl status ims            # running?
sudo journalctl -u ims -f            # live log (Ctrl+C to stop)
sudo journalctl -u ims -n 200 --no-pager   # last 200 lines, after an error
sudo systemctl restart ims
```

### Daily database backup

```bash
sudo mkdir -p /var/backups/ims && sudo chown postgres:postgres /var/backups/ims
sudo crontab -u postgres -e
# add this line: every night at 02:00, keep 14 days
0 2 * * * pg_dump -Fc ims > /var/backups/ims/ims-$(date +\%F).dump && find /var/backups/ims -name '*.dump' -mtime +14 -delete
```

Copy `/var/backups/ims` and `/var/lib/ims/uploads` to another machine from time to time; a backup on the same server
is lost with the server.


## If something goes wrong

| Problem | Fix |
|---|---|
| `update.sh`: *A compatible .NET SDK was not found* | `dotnet --list-sdks` shows no 10.0.3xx: run the `dotnet-install` lines of step 1 again |
| `update.sh` stops in *npm ci* or *dotnet publish* with *Killed* | Not enough memory: add swap (step 0) |
| `Permission denied (publickey)` on `git` | The deploy key is not added on GitHub, or `~/.ssh/config` is missing (step 4) |
| The browser shows *502 Bad Gateway* | The service is not running: `sudo journalctl -u ims -n 100 --no-pager` shows why |
| Service log: *password authentication failed* | The password in `/etc/ims/appsettings.Production.json` does not match step 3 |
| `apt install postgresql-19`: *Unable to locate package* | The PostgreSQL repository was not added: run `apt.postgresql.org.sh -y` again and read its message; `apt-cache policy postgresql-19` shows where it comes from |
| `pg_restore`: *unsupported version* | The server's PostgreSQL is older than 19: `psql --version` |
| `nginx -t`: *cannot load certificate* or *key values mismatch* | The files in `/etc/ssl/tilbd` are wrong or swapped: repeat 8.3, and the key check there must give two equal lines |
| `nginx -t`: *unknown directive "http2"* | Older nginx: delete the line `http2 on;` from `/etc/nginx/sites-available/ims` |
| `https://` does not open at all, `http://` does | Port 443 is closed or not forwarded: `sudo ufw status`, and ask for 443 to be forwarded like 2424 |
| The browser warns *not secure* or *certificate not valid* | Opened by IP address: use `https://ims.tilbd.net`. Or the chain is missing: `fullchain.crt` must hold the certificate **and** `CABundle.crt` (8.3). Or the certificate has expired (8.6) |
| Uploading a file fails with *413* | The file is larger than nginx allows: `client_max_body_size` in `/etc/nginx/sites-available/ims` |
