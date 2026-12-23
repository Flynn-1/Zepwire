# Zepwire Multi-Node Free-Tier Deployment Guide

This branch (`multi-node`) builds a single self-contained Docker image (React/Vite frontend + .NET 10 server + SignalR) via the root [Dockerfile](../../Dockerfile) and pairs it with a free multi-node topology:

| Resource | Specs | Role |
| --- | --- | --- |
| **Altare #1** | 4 GB RAM, 2 Core CPU, 15 GB disk | Primary `zepwire` container |
| **Altare #2** | 4 GB RAM, 1 Core CPU, 15 GB disk | **Replica #2** (same Postgres + Redis) *or* **Staging** |
| **Oracle VPS #1** | 1 GB RAM, 2 vCPU, 38 GB disk | Dedicated PostgreSQL 15 (`ssl=on`, tuned for 1 GB RAM) |
| **Oracle VPS #2** | 1 GB RAM, 2 vCPU, 38 GB disk | Dedicated Redis 7 + nightly `pg_dump` backup cron |
| **Altare U3 #1** | 10 GB object storage | Primary S3 storage (`Zepwire_Storage__*`) |
| **Altare U3 #2** | 10 GB object storage | Offsite PostgreSQL backups |
| **Hostinger** | Unlimited hosting + domain | Domain/DNS, landing site, docs, email |

> **Reality check:** This setup comfortably handles early production (hundreds to low thousands of light-heartbeat devices) for $0/month. For **1 lakh (100,000) active devices**, you will need paid horizontally scaled compute, managed/high-IOPS PostgreSQL + PgBouncer, and HA Redis.

---

## Step 1: Build & Push the Docker Image (on your Mac or CI)

Never run `docker build` on the 1 GB Oracle VMs.

```bash
docker build --platform linux/amd64 -t YOUR_DOCKERHUB_USER/zepwire:latest .
docker login
docker push YOUR_DOCKERHUB_USER/zepwire:latest
```

---

## Step 2: Prepare Both Oracle VMs (1 GB RAM each)

Run on **both** Oracle VPS #1 and Oracle VPS #2:

```bash
# Add 2 GB swap to protect against OOM spikes
sudo fallocate -l 2G /swapfile && sudo chmod 600 /swapfile
sudo mkswap /swapfile && sudo swapon /swapfile
echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab

# Install Docker + Compose plugin
curl -fsSL https://get.docker.com | sh
sudo usermod -aG docker $USER
```

---

## Step 3: Deploy PostgreSQL on Oracle VPS #1

1. Copy `deploy/multi-node/oracle-postgres/` to VPS #1.
2. Create a self-signed TLS cert (or use your own CA cert):
   ```bash
   mkdir -p certs
   openssl req -x509 -nodes -days 3650 -newkey rsa:2048 \
     -keyout certs/server.key -out certs/server.crt \
     -subj "/CN=zepwire-postgres"
   sudo chown 999:999 certs/server.key certs/server.crt
   chmod 600 certs/server.key
   ```
3. Create `.env`:
   ```env
   POSTGRES_DB=zepwire
   POSTGRES_USER=zepwire
   POSTGRES_PASSWORD=<GENERATE_STRONG_PASSWORD>
   ```
4. Start PostgreSQL:
   ```bash
   docker compose up -d
   docker compose logs -f postgres
   ```
5. **Firewall:** In Oracle VCN Security List **and** Ubuntu firewall, allow TCP `5432` **only** from Altare #1 & #2 outbound IPs (and VPS #2 IP for backups). Never leave `5432` open to `0.0.0.0/0`.

---

## Step 4: Deploy Redis on Oracle VPS #2

1. Copy `deploy/multi-node/oracle-redis/` to VPS #2.
2. Create `.env`:
   ```env
   REDIS_PASSWORD=<GENERATE_STRONG_PASSWORD>
   ```
3. Start Redis:
   ```bash
   docker compose up -d
   docker compose logs -f redis
   ```
4. **Firewall:** Allow TCP `6379` **only** from Altare #1 & #2 outbound IPs.

---

## Step 5: Deploy Zepwire on Altare #1 (and #2)

1. Point both Altare apps to `YOUR_DOCKERHUB_USER/zepwire:latest`.
2. Set port `5000` (health check endpoint: `/health`).
3. Configure environment variables from [altare.env.example](./altare.env.example).
   - If **Altare #2 is Replica #2**: use the **exact same** `Zepwire_ConnectionStrings__PostgreSQL` and `Zepwire_ConnectionStrings__Redis` so SignalR, cache, and auth cookies (`PersistKeysToStackExchangeRedis`) stay synced.
   - If **Altare #2 is Staging**: use a different database name (e.g. `Database=zepwire_staging`) and leave Redis blank or use a separate Redis DB.
4. Mount persistent storage to `/app/AppData` (and `/app/ZepwireStorage` if not using S3).

---

## Step 6: Domain & Nightly Backups

1. **Hostinger / Cloudflare:** Point `rmm.yourdomain.com` to Altare (with Cloudflare proxy/SSL for WebSockets if routing across two nodes). Keep your landing site/docs/email on Hostinger.
2. **Nightly backups on Oracle VPS #2:** Install `postgresql-client` + `awscli`, copy `scripts/backup-postgres-to-u3.sh`, test it once, and schedule via `crontab -e`:
   ```cron
   0 3 * * * /opt/zepwire/backup-postgres-to-u3.sh >> /var/log/zepwire-backup.log 2>&1
   ```
