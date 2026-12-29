# Backup/restore sidecar — BUG-13 (bugs-2026-12-28.md) javítása.
# A korábbi csupasz alpine:3.19 image-ben nem volt pg_dump/pg_restore/age, ezért a
# scripts/backup.sh a "Starting backup..." után azonnal elbukott. A postgres:16-alpine
# a pgvector/pgvector:pg16 szerverrel azonos fő verziójú kliens-eszközöket adja
# (pg_dump/pg_restore 16), az age a titkosított mentésekhez kell (BACKUP_AGE_PUBKEY).
# A busybox crond az alpine részeként elérhető — a napi ütemezést az adja.
FROM postgres:16-alpine
RUN apk add --no-cache age
# A scriptek bind-mounttal érkeznek (docker-compose.yml backup service):
#   ./scripts/backup.sh  -> /etc/periodic/daily/backup
#   ./scripts/restore.sh -> /restore.sh (make restore FILE=...)
ENTRYPOINT ["/bin/sh", "-c"]
CMD ["crond -f -d 8"]
