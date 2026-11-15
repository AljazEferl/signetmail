#!/usr/bin/env bash
# Posodobi vse instance pilotov na nov image in preveri, ali se odzivajo.
# Opozori tudi na pilote, ki jim je dogovorjeni rok (PILOT_ENDS) že potekel.
#
# Uporaba:  ./update-pilots.sh            posodobi vse
#           ./update-pilots.sh acme beta  posodobi samo navedene
#
# Primer za cron, teden dni za glavno posodobitvijo (ne ob istem času, da napaka ne zajame vsega hkrati):
#   30 4 * * 1 /opt/signetmail/cloud/update-pilots.sh >> /var/log/signetmail-pilots.log 2>&1
set -uo pipefail
cd "$(dirname "$0")" || exit 1

docker=(docker); [ "$(id -u)" = 0 ] || docker=(sudo docker)

if [ $# -gt 0 ]; then
  pilots=("$@")
else
  pilots=()
  for d in pilots/*/; do
    [ -f "$d/.env" ] && pilots+=("$(basename "$d")")
  done
fi

[ ${#pilots[@]} -gt 0 ] || { echo "Ni nobenega pilota."; exit 0; }

today=$(date +%F)
failed=()

for slug in "${pilots[@]}"; do
  dir="pilots/$slug"
  if [ ! -f "$dir/.env" ]; then
    echo "[$slug] preskočeno: $dir/.env ne obstaja"
    failed+=("$slug")
    continue
  fi

  # Iz .env potrebujemo samo ime gostitelja in rok; gesla ne beremo in ne izpisujemo.
  host=$(grep -E '^PILOT_HOST=' "$dir/.env" | cut -d= -f2-)
  ends=$(grep -E '^PILOT_ENDS=' "$dir/.env" | cut -d= -f2-)

  echo "== $slug ($host) =="
  if [ -n "$ends" ] && [ "$ends" \< "$today" ]; then
    echo "[$slug] OPOZORILO: dogovorjeni rok je potekel $ends — ./remove-pilot.sh $slug ali podaljšaj v .env"
  fi

  (cd "$dir" && "${docker[@]}" compose pull -q && "${docker[@]}" compose up -d) || {
    echo "[$slug] posodobitev ni uspela"; failed+=("$slug"); continue; }

  ok=0
  for _ in $(seq 1 20); do
    curl -fsS --max-time 5 "https://$host/health" >/dev/null 2>&1 && { ok=1; break; }
    sleep 3
  done
  if [ "$ok" = 1 ]; then
    echo "[$slug] v redu"
  else
    echo "[$slug] se ne odziva na https://$host/health"
    failed+=("$slug")
  fi
done

"${docker[@]}" image prune -f >/dev/null 2>&1 || true

if [ ${#failed[@]} -gt 0 ]; then
  echo "Težave pri: ${failed[*]}"
  exit 1
fi
echo "Vsi piloti (${#pilots[@]}) so posodobljeni."
