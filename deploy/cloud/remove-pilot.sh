#!/usr/bin/env bash
# Konča pilot: ustavi vsebnik, odstrani volume, poddomeno in mapo z bazo.
#
# Uporaba:
#   ./remove-pilot.sh acme              naredi še zadnjo kopijo v backups/ in nato izbriše
#   ./remove-pilot.sh acme --no-backup  izbriše brez kopije (stranka je zahtevala izbris podatkov)
#
# Izbris je dejanski in nepovraten: po njem podatkov tega pilota na strežniku ni več.
set -euo pipefail
cd "$(dirname "$0")"

slug=""
backup=1
while [ $# -gt 0 ]; do
  case "$1" in
    --no-backup) backup=0; shift ;;
    -h|--help) sed -n '2,10p' "$0"; exit 0 ;;
    -*) echo "Neznana možnost: $1" >&2; exit 2 ;;
    *) slug="$1"; shift ;;
  esac
done

[ -n "$slug" ] || { echo "Uporaba: ./remove-pilot.sh <ime> [--no-backup]" >&2; exit 2; }
dir="pilots/$slug"
[ -d "$dir" ] || { echo "Pilota '$slug' ni ($dir ne obstaja)." >&2; exit 1; }

docker=(docker); [ "$(id -u)" = 0 ] || docker=(sudo docker)
as_root() { if [ "$(id -u)" = 0 ]; then "$@"; else sudo "$@"; fi; }

echo "To bo izbrisalo vsebnik, bazo in poddomeno pilota '$slug'. Za potrditev vpiši ime pilota:"
read -r confirm
[ "$confirm" = "$slug" ] || { echo "Prekinjeno."; exit 1; }

if [ "$backup" = 1 ]; then
  echo "== Zadnja kopija =="
  mkdir -p backups
  stamp=$(date +%Y%m%d-%H%M%S)
  # Kopija brez certifikata in brez .env: v njiju sta zasebni ključ in geslo.
  as_root tar czf "backups/pilot-$slug-$stamp.tar.gz" -C "$dir" data
  as_root chown "$(id -u):$(id -g)" "backups/pilot-$slug-$stamp.tar.gz" 2>/dev/null || true
  echo "backups/pilot-$slug-$stamp.tar.gz"
fi

echo "== Ustavljam in brišem =="
(cd "$dir" && "${docker[@]}" compose down -v) || echo "Opozorilo: vsebnika ni bilo mogoče ustaviti; nadaljujem z brisanjem."
rm -f "caddy-sites/$slug.caddy"
as_root rm -rf "$dir"

"${docker[@]}" compose exec -T caddy caddy reload --config /etc/caddy/Caddyfile >/dev/null || \
  echo "Opozorilo: Caddyja ni bilo mogoče osvežiti; poženi ${docker[*]} compose up -d --force-recreate caddy."

echo "Pilot $slug je odstranjen. Stranki povej, naj v Entri izbriše registracijo aplikacije (poverilnica je bila v njihovem najemniku)."
[ "$backup" = 1 ] && echo "Če je stranka zahtevala izbris podatkov, odstrani še kopijo v backups/."
exit 0
