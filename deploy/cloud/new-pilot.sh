#!/usr/bin/env bash
# Pripravi in zažene LOČENO instanco za en pilot: svoj vsebnik, svoja baza, svoj certifikat.
#
# Uporaba:
#   ./new-pilot.sh acme                        prvi zagon: naredi mapo, certifikat in .env, izpiše navodila za Entro
#   ./new-pilot.sh acme                        drugi zagon (ko je .env izpolnjen): zažene instanco in poddomeno
#   ./new-pilot.sh acme --host podpisi.acme.si  svoja domena namesto acme.signetmail.si (CNAME na ta strežnik)
#   ./new-pilot.sh acme --from-request         podatke vzame iz prijave z obrazca (glej ./pilot-requests.sh)
#
# Skripta je idempotentna: certifikata in .env ne povozi, ponovni zagon samo nadaljuje tam, kjer je obstal.
# Konec pilota: ./remove-pilot.sh acme
set -euo pipefail
cd "$(dirname "$0")"

slug=""
host=""
days=30
from_request=0
while [ $# -gt 0 ]; do
  case "$1" in
    --host) host="${2:?--host potrebuje vrednost}"; shift 2 ;;
    --days) days="${2:?--days potrebuje vrednost}"; shift 2 ;;
    --from-request) from_request=1; shift ;;
    -h|--help) sed -n '2,12p' "$0"; exit 0 ;;
    -*) echo "Neznana možnost: $1" >&2; exit 2 ;;
    *) [ -z "$slug" ] || { echo "Ime pilota navedite samo enkrat." >&2; exit 2; }; slug="$1"; shift ;;
  esac
done

[ -n "$slug" ] || { echo "Uporaba: ./new-pilot.sh <ime> [--host domena] [--days 30] [--from-request]" >&2; exit 2; }
# Ime konča v imenu vsebnika in v poddomeni, zato dovolimo samo male črke, številke in vezaj.
[[ "$slug" =~ ^[a-z0-9][a-z0-9-]{1,30}$ ]] || {
  echo "Ime '$slug' ni veljavno: male črke, številke in vezaj, 2–31 znakov." >&2; exit 2; }

: "${host:=${slug}.signetmail.si}"
dir="pilots/$slug"
db="${SIGNETMAIL_DB:-data/signetmail.db}"

# Iz prijave preberemo eno polje; brez prijave ali baze vrne prazno in skripta teče naprej kot prej.
request_field() {
  [ "$from_request" = 1 ] && [ -f "$db" ] || return 0
  python3 - "$db" "$slug" "$1" <<'SQL' 2>/dev/null || true
import sqlite3, sys
db, slug, field = sys.argv[1], sys.argv[2], sys.argv[3]
try:
    con = sqlite3.connect(f"file:{db}?mode=ro", uri=True)
    row = con.execute(f'SELECT "{field}" FROM "PilotRequests" WHERE "Slug" = ?', (slug,)).fetchone()
except sqlite3.Error:
    row = None
print((row[0] if row and row[0] else "") or "")
SQL
}

platform=entra
if [ "$from_request" = 1 ]; then
  from_host=$(request_field Host | tr -d "[:space:]")
  [ -n "$from_host" ] && host="$from_host"
  from_platform=$(request_field Platform | tr -d "[:space:]")
  [ -n "$from_platform" ] && platform="$from_platform"
fi
[ "${PILOT_PLATFORM:-}" = "" ] || platform="$PILOT_PLATFORM"
docker=(docker); [ "$(id -u)" = 0 ] || docker=(sudo docker)
as_root() { if [ "$(id -u)" = 0 ]; then "$@"; else sudo "$@"; fi; }

# --- 1. Mapa, certifikat in .env (samo prvič) ------------------------------------------------

if [ ! -d "$dir" ]; then
  echo "== Pripravljam $dir =="
  mkdir -p "$dir/data" "$dir/certs"
  cp pilots/docker-compose.pilot.yml "$dir/docker-compose.yml"

  mkdir -p "$dir/google"

  # Certifikat za branje imenika prek Microsoft Graph. Zasebni ključ ostane na tem strežniku,
  # javni del (graph.cer) naloži STRANKA v svojo registracijo aplikacije. Pri Google Workspace
  # tega ni: tam imenik bere servisni račun, katerega ključ JSON nam pošlje stranka.
  password=$(openssl rand -hex 24)
  tmp=$(mktemp -d)
  trap 'rm -rf "$tmp"' EXIT
  openssl req -x509 -newkey rsa:2048 -nodes -days 730 -subj "/CN=SignetMail $slug" \
    -keyout "$tmp/key.pem" -out "$tmp/cert.pem" 2>/dev/null
  openssl pkcs12 -export -out "$dir/certs/graph.pfx" -inkey "$tmp/key.pem" -in "$tmp/cert.pem" -passout "pass:$password"
  openssl x509 -in "$tmp/cert.pem" -outform der -out "$dir/certs/graph.cer"
  thumbprint=$(openssl x509 -in "$tmp/cert.pem" -noout -fingerprint -sha1 | cut -d= -f2 | tr -d :)

  # Podeduj pravne podatke ponudnika iz glavnega .env, da jih ni treba prepisovati za vsak pilot.
  legal=""
  if [ -f .env ]; then
    legal=$(grep -E '^(LEGAL_[A-Z]+)=' .env || true)
  fi

  umask 077
  cat > "$dir/.env" <<ENV
# Pilot: $slug · poddomena: $host · nastavljeno: $(date +%F)
# Pilot se po dogovoru konča: $(date -d "+$days days" +%F 2>/dev/null || date -v "+${days}d" +%F)
PILOT_SLUG=$slug
PILOT_HOST=$host
# entra = Microsoft 365, google = Google Workspace
PILOT_PLATFORM=$platform
PILOT_ENDS=$(date -d "+$days days" +%F 2>/dev/null || date -v "+${days}d" +%F)
SIGNETMAIL_VERSION=latest

# Izpolni iz registracije aplikacije, ki jo naredi STRANKA v svojem najemniku (navodila spodaj v izpisu).
ENTRA_TENANT_ID=
ENTRA_CLIENT_ID=
# Prvi lastnik portala (UPN osebe pri stranki, ki bo upravljala podpise)
PORTAL_OWNER=

# Geslo za certs/graph.pfx (ustvarjeno samodejno, ne spreminjaj)
GRAPH_CERT_PASSWORD=$password

# Licenčni pogoji in pogodba o obdelavi osebnih podatkov (DPA).
# Nastavi na true šele, ko jih je stranka res sprejela — brez tega se instanca ne zažene.
ACCEPT_EULA=false

# Google Workspace (pri Microsoft 365 pusti prazno): ključ servisnega računa prilepi v
# google/service-account.json, oboje spodaj pa vpiše stranka na strani za uvajanje.
DIRECTORY_SOURCE=$([ "$platform" = google ] && echo Google || echo Graph)
GOOGLE_KEY_FILE=$([ "$platform" = google ] && echo /google/service-account.json || echo "")
GOOGLE_ADMIN_EMAIL=
GOOGLE_CLIENT_ID=
GOOGLE_DOMAIN=
# Pisanje podpisov v Gmail povozi, kar imajo uporabniki nastavljeno. Vklopi sele, ko se stranka odloci.
GOOGLE_PUSH=false

# Omejitve vira za ta vsebnik (da en pilot ne poje strežnika)
PILOT_MEMORY=768m
PILOT_CPUS=1.0

# Zasilno stikalo ob incidentu: true = instanca odgovarja samo na /health
LOCKDOWN=false

$legal
ENV
  umask 022

  # Vsebnik teče kot uid 1654 ("app"): baza mora biti zapisljiva zanj, pfx berljiv samo zanj.
  # Javni del certifikata dobi še glavna instanca, da ga stran za uvajanje (/uvod/<žeton>) ponudi v prenos.
  as_root mkdir -p data/pilots
  as_root cp "$dir/certs/graph.cer" "data/pilots/$slug.cer"
  as_root chmod 644 "data/pilots/$slug.cer"

  as_root chown 1654 "$dir/data"
  as_root chmod 755 "$dir/certs"
  as_root chown 1654 "$dir/certs/graph.pfx"
  as_root chmod 600 "$dir/certs/graph.pfx"

  if [ "$from_request" = 1 ]; then
    tenant=$(request_field EntraTenantId | tr -d "[:space:]")
    client=$(request_field EntraClientId | tr -d "[:space:]")
    owner=$(request_field ContactEmail | tr -d "[:space:]")
    [ -n "$tenant" ] && sed -i "s|^ENTRA_TENANT_ID=.*|ENTRA_TENANT_ID=$tenant|" "$dir/.env"
    [ -n "$client" ] && sed -i "s|^ENTRA_CLIENT_ID=.*|ENTRA_CLIENT_ID=$client|" "$dir/.env"
    [ -n "$owner" ] && sed -i "s|^PORTAL_OWNER=.*|PORTAL_OWNER=$owner|" "$dir/.env"
    echo "Iz prijave prepisano: $( [ -n "$tenant" ] && echo -n "ID najemnika, " )$( [ -n "$client" ] && echo -n "ID aplikacije, " )kontakt."
  fi

  if [ "$platform" = google ]; then
    : > "$dir/google/service-account.json"
    as_root chown 1654 "$dir/google/service-account.json"
    as_root chmod 600 "$dir/google/service-account.json"
    cat <<INFO

Mapa $dir je pripravljena za Google Workspace.

Stranka v SVOJEM okolju naredi (koraki so izpisani tudi na strani za uvajanje):
  1. Google Cloud: projekt, vklop Admin SDK API in Gmail API, servisni račun in zanj ključ JSON
  2. admin.google.com → Varnost → Nadzor API → Pooblastilo za celotno domeno: Client ID servisnega
     računa in obsegi admin.directory.user/group/group.member (branje) ter gmail.settings.basic
  3. Google Cloud → Poverilnice → ID odjemalca OAuth (spletna aplikacija),
     Authorized JavaScript origins: https://$host

Ko ti pošlje ključ JSON, ga prilepi v:
  $dir/google/service-account.json

V $dir/.env vpiši GOOGLE_ADMIN_EMAIL, GOOGLE_CLIENT_ID in GOOGLE_DOMAIN (ali počakaj, da jih
stranka vpiše na strani za uvajanje in uporabi --from-request), nastavi ACCEPT_EULA=true in poženi:
  ./new-pilot.sh $slug${from_request:+ --from-request}

Ne pozabi na zapis v DNS: $host → ta strežnik.
INFO
    exit 0
  fi

  cat <<INFO

Mapa $dir je pripravljena. Certifikat za Graph je ustvarjen; odtis (SHA-1):
  $thumbprint

Stranka v SVOJEM najemniku naredi registracijo aplikacije (Entra ID → App registrations → New):
  1. Certificates & secrets → Certificates → Upload: $dir/certs/graph.cer
  2. Authentication → Add a platform → Single-page application, tri preusmeritve:
       https://$host/portal/
       brk-multihub://$host
       brk-9199bf20-a13f-4107-85dc-02114787ef48://$host
  3. Expose an API → Application ID URI: api://<client-id>, doda scope access_as_user
  4. Manifest → "requestedAccessTokenVersion": 2
  5. API permissions → Microsoft Graph → Application permissions:
       User.Read.All, Group.Read.All, GroupMember.Read.All → Grant admin consent
     (vse so samo za branje; consent lahko kadar koli prekličejo v Entri)

Nato v $dir/.env vpiši ENTRA_TENANT_ID, ENTRA_CLIENT_ID in PORTAL_OWNER,
po podpisu pogojev in DPA nastavi ACCEPT_EULA=true in znova poženi:
  ./new-pilot.sh $slug

Ne pozabi na zapis v DNS: $host → ta strežnik (A oziroma CNAME).
INFO
  exit 0
fi

# --- 2. Preverjanje .env ---------------------------------------------------------------------

[ -f "$dir/.env" ] || { echo "Manjka $dir/.env — mapo odstrani in poženi skripto znova." >&2; exit 1; }

# Ob ponovnem zagonu z --from-request osvežimo ID-ja: stranka ju je vpisala na strani za uvajanje po prvem zagonu.
if [ "$from_request" = 1 ]; then
  if [ "${PILOT_PLATFORM:-entra}" = google ]; then
    admin=$(request_field GoogleAdminEmail | tr -d "[:space:]")
    client=$(request_field GoogleClientId | tr -d "[:space:]")
    domain=$(request_field Domain | tr -d "[:space:]")
    [ -n "$admin" ] && sed -i "s|^GOOGLE_ADMIN_EMAIL=.*|GOOGLE_ADMIN_EMAIL=$admin|" "$dir/.env"
    [ -n "$client" ] && sed -i "s|^GOOGLE_CLIENT_ID=.*|GOOGLE_CLIENT_ID=$client|" "$dir/.env"
    [ -n "$domain" ] && sed -i "s|^GOOGLE_DOMAIN=.*|GOOGLE_DOMAIN=$domain|" "$dir/.env"
  else
    tenant=$(request_field EntraTenantId | tr -d "[:space:]")
    client=$(request_field EntraClientId | tr -d "[:space:]")
    [ -n "$tenant" ] && sed -i "s|^ENTRA_TENANT_ID=.*|ENTRA_TENANT_ID=$tenant|" "$dir/.env"
    [ -n "$client" ] && sed -i "s|^ENTRA_CLIENT_ID=.*|ENTRA_CLIENT_ID=$client|" "$dir/.env"
  fi
  # shellcheck disable=SC1090
  set -a && . "./$dir/.env" && set +a
fi
# shellcheck disable=SC1090
set -a && . "./$dir/.env" && set +a

missing=""
if [ "${PILOT_PLATFORM:-entra}" = google ]; then
  for v in GOOGLE_ADMIN_EMAIL GOOGLE_CLIENT_ID PORTAL_OWNER; do
    [ -n "${!v:-}" ] || missing="$missing $v"
  done
  [ -s "$dir/google/service-account.json" ] || missing="$missing google/service-account.json"
else
  for v in ENTRA_TENANT_ID ENTRA_CLIENT_ID PORTAL_OWNER; do
    [ -n "${!v:-}" ] || missing="$missing $v"
  done
fi
[ -z "$missing" ] || { echo "V $dir manjka:$missing" >&2; exit 1; }

# Pri prijavi prek obrazca je potrditev pogojev in DPA že zapisana z datumom in različico,
# zato je ročno prepisovanje v .env samo še korak, ki uči klikati brez branja.
if [ "$from_request" = 1 ] && [ "${ACCEPT_EULA:-false}" != "true" ]; then
  accepted=$(request_field TermsAcceptedUtc)
  if [ -n "$accepted" ]; then
    sed -i "s|^ACCEPT_EULA=.*|ACCEPT_EULA=true|" "$dir/.env"
    ACCEPT_EULA=true
    echo "Pogoji in DPA: potrjeni ob oddaji prijave (${accepted%%.*})."
  fi
fi

if [ "${ACCEPT_EULA:-false}" != "true" ]; then
  echo "ACCEPT_EULA v $dir/.env ni true. Instanco zaženi šele, ko je stranka sprejela licenčne pogoje in DPA." >&2
  echo "Pri pilotu, ki je nastal iz prijave na obrazcu, to uredi --from-request." >&2
  exit 1
fi

# Pilot se priklopi na omrežje glavne namestitve. Njegovo ime je <ime mape>_default (npr. cloud_default);
# omrežja namenoma ne preimenujemo, ker so nanj po imenu priklopljene tudi druge instance (gtest).
edge="${EDGE_NETWORK:-$(basename "$PWD")_default}"
if ! "${docker[@]}" network inspect "$edge" >/dev/null 2>&1; then
  echo "Omrežja $edge ni. Preveri '${docker[*]} network ls' in po potrebi nastavi EDGE_NETWORK v $dir/.env." >&2
  exit 1
fi
grep -q '^EDGE_NETWORK=' "$dir/.env" || echo "EDGE_NETWORK=$edge" >> "$dir/.env"

# --- 3. Poddomena v Caddyju in zagon vsebnika ------------------------------------------------

echo "== Poddomena $host =="
mkdir -p caddy-sites
sed -e "s/__SLUG__/$slug/g" -e "s/__HOST__/$host/g" pilots/site.caddy.template > "caddy-sites/$slug.caddy"

echo "== Zagon instance =="
(cd "$dir" && "${docker[@]}" compose pull -q && "${docker[@]}" compose up -d)

# Caddy prebere mapo s poddomenami ob vsakem reloadu; datoteka je priklopljena kot mapa, zato zadostuje reload.
"${docker[@]}" compose exec -T caddy caddy reload --config /etc/caddy/Caddyfile >/dev/null

echo "== Preverjanje /health =="
for _ in $(seq 1 30); do
  if curl -fsS --max-time 5 "https://$host/health" >/dev/null 2>&1; then
    echo "Pilot $slug teče na https://$host/portal/ (preizkus do ${PILOT_ENDS:-?}, vgrajeni trial: 30 dni, do 50 uporabnikov)."
    exit 0
  fi
  sleep 3
done

echo "Instanca se ni odzvala na https://$host/health." >&2
echo "Preveri: zapis v DNS za $host, dnevnik z (cd $dir && ${docker[*]} compose logs --tail 50)." >&2
exit 1
