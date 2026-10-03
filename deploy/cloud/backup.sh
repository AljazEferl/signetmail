#!/usr/bin/env bash
# Dnevna varnostna kopija baze portala in naloženih logotipov (mapa data/).
# Uporaba (cron, kot uporabnik z dostopom do docker): 0 3 * * * /opt/signetmail/deploy/cloud/backup.sh
# Kopije so v ./backups, starejše od 14 dni se brišejo. Kopije prenesi tudi izven strežnika (rsync/scp)
# ali vklopi Hetzner Backups (+20 % cene strežnika) — kopija na istem disku ne zaščiti pred izgubo strežnika.
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p backups
stamp=$(date +%Y%m%d-%H%M%S)
umask 077
if command -v sqlite3 >/dev/null && [ -f data/signetmail.db ]; then
  sqlite3 data/signetmail.db ".backup 'backups/signetmail-$stamp.db'"
  tar -czf "backups/signetmail-$stamp.tar.gz" -C backups "signetmail-$stamp.db" -C ../data uploads 2>/dev/null || tar -czf "backups/signetmail-$stamp.tar.gz" -C backups "signetmail-$stamp.db"
  rm -f "backups/signetmail-$stamp.db"
else
  # Brez sqlite3: kopija cele mape (baza je med kopiranjem lahko nedosledna; sqlite3 priporočen).
  tar -czf "backups/signetmail-$stamp.tar.gz" data
fi
find backups -name 'signetmail-*.tar.gz' -mtime +14 -delete
echo "Kopija: backups/signetmail-$stamp.tar.gz"
