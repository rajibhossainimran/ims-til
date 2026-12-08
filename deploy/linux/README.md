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

## 8. Domain and HTTPS: ims.tilbd.net

The server's address `172.25.2.63` is private, so first decide who will use the system:

| | **A. Office network only** (and VPN) | **B. Also from outside, over the internet** |
|---|---|---|
| DNS record `ims.tilbd.net` points to | `172.25.2.63` | The office's **public** IP |
| Network admin must | Nothing | Forward ports **80 and 443** of the public IP to `172.25.2.63` |
| Certificate (8.2) | **DNS check** (Let's Encrypt cannot reach a private address) | The simple web check |

### 8.1 Point the domain at the server

Where `tilbd.net`'s DNS is managed (the domain registrar or Cloudflare), add one record:

| Type | Name | Value | TTL |
|---|---|---|---|
| `A` | `ims` | **A:** `172.25.2.63` / **B:** the office's public IP | Auto / 3600 |

For **B**, the public IP is what `curl -4 ifconfig.me` prints on the server; confirm with the network admin that it is
fixed (static) and that ports 80 and 443 are forwarded to `172.25.2.63`.

Wait until the name resolves (minutes, sometimes a few hours):

```bash
nslookup ims.tilbd.net
```

`http://ims.tilbd.net/` should now show the login page. The nginx site from step 6 already answers to this name.

If Cloudflare manages the DNS, set the record to **DNS only** (grey cloud) until the certificate is issued.

### 8.2 Certificate (free, Let's Encrypt)

**B. Reachable from the internet**, the web check:

```bash
sudo apt install -y certbot python3-certbot-nginx
sudo certbot --nginx -d ims.tilbd.net
```

**A. Office network only**, the DNS check: Let's Encrypt proves you own the domain through a DNS record instead of
visiting the server. Automatic renewal needs the DNS of `tilbd.net` to be on **Cloudflare** (free), because certbot then
adds that record by itself every time:

1. Cloudflare → My Profile → API Tokens → Create Token → template **Edit zone DNS**, zone `tilbd.net`. Copy the token.
2. On the server:

   ```bash
   sudo apt install -y certbot python3-certbot-nginx python3-certbot-dns-cloudflare
   echo 'dns_cloudflare_api_token = PASTE-THE-TOKEN' | sudo tee /etc/letsencrypt/cloudflare.ini
   sudo chmod 600 /etc/letsencrypt/cloudflare.ini
   sudo certbot run -a dns-cloudflare --dns-cloudflare-credentials /etc/letsencrypt/cloudflare.ini \
     -i nginx -d ims.tilbd.net
   ```

If the DNS is elsewhere and cannot move to Cloudflare, `sudo certbot certonly --manual --preferred-challenges dns -d
ims.tilbd.net` works too, but you must add the TXT record it asks for by hand **every 90 days**; stay with plain
`http://` or move the DNS rather than forget it.

Either way: give an email for expiry warnings, agree to the terms, and choose to **redirect** HTTP to HTTPS when asked.
Certbot adds the certificate to `/etc/nginx/sites-available/ims` and renews it on its own. Check the renewal:

```bash
sudo certbot renew --dry-run
systemctl list-timers | grep certbot
```

Open **https://ims.tilbd.net/**: the padlock shows, and `http://` goes to `https://` by itself.

Do not copy `deploy/linux/nginx-ims.conf` over `/etc/nginx/sites-available/ims` again after this: it would remove the
certificate lines. If you ever must, run `sudo certbot --nginx -d ims.tilbd.net` again afterwards.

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
| `certbot`: *Timeout during connect* or *unauthorized* | The web check cannot reach this server from the internet. With the office-only setup (A) that is expected: use the DNS check in 8.2. With B: check `nslookup`, the port forwarding and `sudo ufw status` |
| The browser warns *not secure* on `https://` | The certificate is not installed yet, or the address is typed with the IP: use `https://ims.tilbd.net` |
| Uploading a file fails with *413* | The file is larger than nginx allows: `client_max_body_size` in `/etc/nginx/sites-available/ims` |
