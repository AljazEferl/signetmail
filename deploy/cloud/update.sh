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

# Kopija teče kot pravi uporabnik (kot dnevni cron), ne kot root: tako najde svoj ključ za GitHub
# in datoteke v backups/ ostanejo njegove.
if [ -x ./backup.sh ]; then
  echo "== Kopija =="
  if [ "$(id -u)" = 0 ] && [ -n "${SUDO_USER:-}" ] && [ "$SUDO_USER" != root ]; then
    chown -R "$SUDO_USER": backups 2>/dev/null || true
    sudo -u "$SUDO_USER" ./backup.sh || echo "Opozorilo: kopija ni uspela."
  else
    ./backup.sh || echo "Opozorilo: kopija ni uspela."
  fi
fi

previous=$("${docker[@]}" image inspect --format '{{.Id}}' "$image" 2>/dev/null || true)

echo "== Nov image ($version) =="
# Tudi Caddy (spletni strežnik pred aplikacijo) dobi varnostne popravke.
"${docker[@]}" compose pull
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
    if "${docker[@]}" cp "$cid:/opt/signetmail/deploy/backup.sh" backup.sh.new 2>/dev/null; then
      chmod +x backup.sh.new && mv backup.sh.new backup.sh
      [ -n "${SUDO_USER:-}" ] && chown "$SUDO_USER": backup.sh update.sh 2>/dev/null || true
    fi
    # Skripte za pilote: osvežimo samo te datoteke, mape posameznih pilotov (pilots/<ime>/) se ne dotaknemo.
    for s in new-pilot.sh remove-pilot.sh update-pilots.sh pilot-requests.sh; do
      if "${docker[@]}" cp "$cid:/opt/signetmail/deploy/$s" "$s.new" 2>/dev/null; then
        chmod +x "$s.new" && mv "$s.new" "$s"
        [ -n "${SUDO_USER:-}" ] && chown "$SUDO_USER": "$s" 2>/dev/null || true
      fi
    done
    mkdir -p pilots caddy-sites
    for f in docker-compose.pilot.yml site.caddy.template README.md; do
      "${docker[@]}" cp "$cid:/opt/signetmail/deploy/pilots/$f" "pilots/$f" 2>/dev/null || true
    done
    "${docker[@]}" cp "$cid:/opt/signetmail/deploy/caddy-sites/000-brez-pilotov.caddy" caddy-sites/ 2>/dev/null || true
    "${docker[@]}" rm "$cid" >/dev/null
    echo "Stran posodobljena."
  fi
  # Caddyfile je priklopljen kot ena datoteka: po urejanju (npr. sed -i) vsebnik še bere staro različico.
  # Če se vsebina razlikuje, vsebnik Caddy ustvarimo na novo (nekaj sekund prekinitve).
  if [ -f Caddyfile ]; then
    inside=$("${docker[@]}" compose exec -T caddy cat /etc/caddy/Caddyfile 2>/dev/null | sha256sum | cut -d' ' -f1)
    ondisk=$(sha256sum Caddyfile | cut -d' ' -f1)
    if [ -n "$inside" ] && [ "$inside" != "$ondisk" ]; then
      echo "== Caddyfile se je spremenil: ponovno ustvarjam Caddy =="
      "${docker[@]}" compose up -d --force-recreate caddy
    fi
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
