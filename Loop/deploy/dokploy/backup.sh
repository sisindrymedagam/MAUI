#!/bin/bash
# Every night at 02:00 (container time): back up the database, copy the videos, delete anything older than 7 days.
set -u
while true; do
  now=$(date +%s)
  next=$(date -d "tomorrow 02:00" +%s)
  [ "$(date +%H)" -lt 2 ] && next=$(date -d "today 02:00" +%s)
  sleep $((next - now))
  stamp=$(date +%Y%m%d)
  /opt/mssql-tools18/bin/sqlcmd -C -S db -U sa -P "$MSSQL_SA_PASSWORD" \
    -Q "BACKUP DATABASE [Loop] TO DISK = N'/var/opt/mssql/backup-$stamp.bak' WITH INIT, COMPRESSION" \
    && cp "/var/opt/mssql/backup-$stamp.bak" "/backups/db-$stamp.bak" \
    && rm -f "/var/opt/mssql/backup-$stamp.bak"
  mkdir -p "/backups/videos-$stamp" && cp -ru /data/videos/. "/backups/videos-$stamp/"
  find /backups -maxdepth 1 -mtime +7 -exec rm -rf {} +
done
