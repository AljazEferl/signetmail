#!/usr/bin/env bash
# Varna posodobitev SignetMail: kopija, nov image, preverjanje /health, samodejni povratek ob napaki.
# Uporaba:  ./update.sh                 posodobi aplikacijo
#           ./update.sh --reboot-if-needed   po posodobitvi ponovno zažene strežnik, če to zahteva jedro
# Primer za nočni cron (ponovni zagon samo, če je res potreben):
#   30 3 * * 0 /opt/signetmail/cloud/update.sh --reboot-if-needed
set -euo pipefail
cd "$(dirname "$0")"
# shellcheck disable=SC1091
[ -f .env ] && set -a && . ./.env && set +a
: "${SIGNETMAIL_HOST:?Nastavi SIGNETMAIL_HOST v .env}"

if [ "${ACCEPT_EULA:-false}" != "true" ]; then
  echo "Licenčni pogoji (EULA) niso potrjeni. Preberi jih (https://app.signetmail.si/docs/licensing.html) in dodaj ACCEPT_EULA=true v .env; brez tega se nova različica ne zažene."
  exit 1
fi

version="${SIGNETMAIL_VERSION:-latest}"
image="ghcr.io/aljazeferl/signetmail-api:${version}"
docker=(docker); [ "$(id -u)" = 0 ] || docker=(sudo docker)

health() { curl -fsS --max-time 5 "https://${SIGNETMAIL_HOST}/health" >/dev/null 2>&1; }

if [ -x ./backup.sh ]; then echo "== Kopija =="; ./backup.sh || echo "Opozorilo: kopija ni uspela."; fi

previous=$("${docker[@]}" image inspect --format '{{.Id}}' "$image" 2>/dev/null || true)

echo "== Nov image ($version) =="
"${docker[@]}" compose pull signetmail-api
"${docker[@]}" compose up -d

echo "== Preverjanje /health =="
ok=0
for _ in $(seq 1 30); do
  if health; then ok=1; break; fi
  sleep 2
done

if [ "$ok" = 1 ]; then
  echo "Posodobitev uspela."
  # Samo strežnik ponudnika (SIGNETMAIL_LANDING=true v .env ali datoteka landing.enabled): predstavitvena stran in ta skripta iz nove slike.
  if [ "${SIGNETMAIL_LANDING:-false}" = "true" ] || [ -f landing.enabled ]; then
    echo "== Predstavitvena stran =="
    cid=$("${docker[@]}" create "$image")
    mkdir -p site
    "${docker[@]}" cp "$cid:/opt/signetmail/landing/." site/
    "${docker[@]}" cp "$cid:/opt/signetmail/deploy/update.sh" update.sh.new && chmod +x update.sh.new && mv update.sh.new update.sh
    "${docker[@]}" rm "$cid" >/dev/null
    echo "Stran posodobljena."
  fi
  "${docker[@]}" image prune -f >/dev/null
else
  echo "NAPAKA: /health ne odgovarja. Vračam prejšnjo različico."
  if [ -n "$previous" ]; then
    "${docker[@]}" tag "$previous" "$image"
    "${docker[@]}" compose up -d --no-deps --force-recreate signetmail-api
    sleep 10
    health && echo "Prejšnja različica deluje." || echo "Povratek ni pomagal: glej 'docker compose logs signetmail-api'."
  else
    echo "Prejšnje različice ni (prva namestitev?)."
  fi
  exit 1
fi

if [ "${1:-}" = "--reboot-if-needed" ]; then
  if command -v needs-restarting >/dev/null && ! sudo needs-restarting -r >/dev/null 2>&1; then
    echo "Jedro zahteva ponovni zagon; zaganjam. Vsebniki se dvignejo sami (restart: unless-stopped)."
    sudo systemctl reboot
  fi
fi
