#!/usr/bin/env bash
set -euo pipefail

# Nightly PostgreSQL backup script (run on Oracle VPS #2 via cron).
# Uploads a compressed dump to Altare U3 Bucket #2 (S3-compatible) and keeps 7 days locally.
#
# Required env vars:
#   PGHOST, PGPORT (default 5432), PGUSER, PGDATABASE, PGPASSWORD
#   BACKUP_S3_BUCKET, BACKUP_S3_ENDPOINT
#   AWS_ACCESS_KEY_ID, AWS_SECRET_ACCESS_KEY (for aws cli)

BACKUP_DIR="${BACKUP_DIR:-/var/backups/zepwire}"
TIMESTAMP="$(date -u +%Y%m%d_%H%M%S)"
DUMP_FILE="${BACKUP_DIR}/zepwire_${TIMESTAMP}.sql.gz"
RETENTION_DAYS="${RETENTION_DAYS:-7}"

mkdir -p "${BACKUP_DIR}"

PGSSLMODE="${PGSSLMODE:-require}" \
  pg_dump -h "${PGHOST}" -p "${PGPORT:-5432}" -U "${PGUSER}" -d "${PGDATABASE}" \
  | gzip -9 > "${DUMP_FILE}"

echo "Created local backup: ${DUMP_FILE}"

if [[ -n "${BACKUP_S3_BUCKET:-}" && -n "${BACKUP_S3_ENDPOINT:-}" ]]; then
  aws --endpoint-url "${BACKUP_S3_ENDPOINT}" s3 cp \
    "${DUMP_FILE}" \
    "s3://${BACKUP_S3_BUCKET}/postgres/zepwire_${TIMESTAMP}.sql.gz"
  echo "Uploaded to s3://${BACKUP_S3_BUCKET}/postgres/zepwire_${TIMESTAMP}.sql.gz"
fi

find "${BACKUP_DIR}" -name "zepwire_*.sql.gz" -type f -mtime +"${RETENTION_DAYS}" -delete
