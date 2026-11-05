#!/usr/bin/env bash
# Dnevna varnostna kopija baze portala in naloženih logotipov (mapa data/).
# Uporaba (cron kot uporabnik, ki ima dostop do mape): 0 3 * * * /opt/signetmail/cloud/backup.sh
#
# Lokalno: ./backups/signetmail-<čas>.tar.gz (starejše od 14 dni se brišejo).
# Neobvezno v GitHub (zaseben repozitorij) — kopija se PREJ ŠIFRIRA (AES-256), v repozitorij gre samo .enc:
#   BACKUP_GIT_REMOTE=git@github.com:<uporabnik>/signetmail-backups.git      (v .env)
#   BACKUP_PASSPHRASE_FILE=./.backup-passphrase                              (privzeto; geslo za šifriranje)
#   BACKUP_SSH_KEY=~/.ssh/backup_deploy                                      (deploy ključ z pravico pisanja)
# Brez gesla ni mogoče obnoviti kopije — shrani ga tudi v upravitelj gesel.
set -euo pipefail
cd "$(dirname "$0")"
# shellcheck disable=SC1091
[ -f .env ] && set -a && . ./.env && set +a

umask 077
mkdir -p backups
stamp=$(date +%Y%m%d-%H%M%S)
archive="backups/signetmail-$stamp.tar.gz"

if command -v sqlite3 >/dev/null && [ -f data/signetmail.db ]; then
  tmp=$(mktemp -d)
  trap 'rm -rf "$tmp"' EXIT
  # .backup naredi dosledno kopijo tudi med delovanjem aplikacije
  sqlite3 data/signetmail.db ".backup '$tmp/signetmail.db'"
  if [ -d data/uploads ]; then
    cp -r data/uploads "$tmp/uploads"
    tar -czf "$archive" -C "$tmp" signetmail.db uploads
  else
    tar -czf "$archive" -C "$tmp" signetmail.db
  fi
else
  echo "Opozorilo: sqlite3 ni nameščen ali baza ne obstaja; kopiram celo mapo data (lahko je nedosledna)." >&2
  tar -czf "$archive" data
fi
find backups -maxdepth 1 -name 'signetmail-*.tar.gz' -mtime +14 -delete
echo "Kopija: $archive"

if [ -n "${BACKUP_GIT_REMOTE:-}" ]; then
  pass_file=${BACKUP_PASSPHRASE_FILE:-./.backup-passphrase}
  [ -s "$pass_file" ] || { echo "Manjka geslo za šifriranje ($pass_file)." >&2; exit 1; }
  # Ob zagonu prek sudo (npr. iz update.sh) je $HOME /root — ključ je v domači mapi pravega uporabnika.
  # Kot navaden uporabnik (update.sh zažene »sudo -u efi«, takrat je SUDO_USER=root) velja on sam; SUDO_USER samo, če teče kot root.
  if [ "$(id -u)" = 0 ]; then owner=${SUDO_USER:-root}; else owner=$(id -un); fi
  owner_home=$(getent passwd "$owner" | cut -d: -f6)
  key=${BACKUP_SSH_KEY:-${owner_home:-$HOME}/.ssh/backup_deploy}
  key=${key/#\~/${owner_home:-$HOME}}
  [ -r "$key" ] || { echo "Ključ za GitHub ($key) ne obstaja ali ni berljiv." >&2; exit 1; }
  # root na repozitoriju drugega uporabnika: git bi sicer zavrnil »dubious ownership«
  export GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0=safe.directory GIT_CONFIG_VALUE_0='*'
  export GIT_SSH_COMMAND="ssh -i $key -o IdentitiesOnly=yes -o StrictHostKeyChecking=accept-new"

  repo=backups/git
  if [ ! -d "$repo/.git" ]; then
    git init -q -b main "$repo"
    git -C "$repo" remote add origin "$BACKUP_GIT_REMOTE"
    # če v oddaljenem repozitoriju že kaj je (npr. po ponovni namestitvi), to najprej povleci
    git -C "$repo" pull -q origin main 2>/dev/null || true
  fi
  git -C "$repo" config user.name "SignetMail backup"
  git -C "$repo" config user.email "backup@localhost"

  enc="$repo/signetmail-$stamp.tar.gz.enc"
  openssl enc -aes-256-cbc -pbkdf2 -iter 600000 -salt -in "$archive" -out "$enc" -pass "file:$pass_file"
  # v git hranimo samo zadnjih 30 šifriranih kopij
  ls -1t "$repo"/signetmail-*.tar.gz.enc | tail -n +31 | xargs -r rm -f
  git -C "$repo" add -A
  git -C "$repo" commit -q -m "Backup $stamp"
  git -C "$repo" push -q origin main
  echo "Šifrirana kopija poslana v $BACKUP_GIT_REMOTE"
fi

# Prek sudo ustvarjene datoteke vrni lastniku, da jih dnevni cron (brez sudo) lahko ureja.
if [ -n "${SUDO_USER:-}" ] && [ "$(id -u)" = 0 ]; then chown -R "$SUDO_USER": backups; fi
