#!/bin/bash
set -u
while true; do
  umask 077
  stamp=$(date -u +%Y%m%d-%H%M%S)
  if /opt/mssql-tools18/bin/sqlcmd -S db -U taheri_home_backup -C -I -b -l 30 -t 180 -d TaheriHomeTest -Q "DECLARE @path nvarchar(400)=N'/backups/TaheriHomeTest-$stamp.bak'; BACKUP DATABASE [TaheriHomeTest] TO DISK=@path WITH COPY_ONLY,CHECKSUM;"; then
    if ! tar -czf "/backups/TaheriHomeTest-$stamp-state.tar.gz" -C / state certificates; then
      echo "State archive failed; retrying the complete backup in one minute." >&2
      sleep 60
      continue
    fi
    echo "Home test database and persistent-state backup completed."
    sleep 21600
  else
    echo "Backup failed; retrying in one minute." >&2
    sleep 60
  fi
done
