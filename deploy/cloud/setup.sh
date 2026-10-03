#!/usr/bin/env bash
# Pripravi mapo za vsebnik:
#   data/            baza portala, zapisljiva za uporabnika vsebnika (uid 1654)
# in ustvari certifikat za branje imenika prek Microsoft Graph:
#   certs/graph.pfx  zasebni ključ za vsebnik (ostane na strežniku)
#   certs/graph.cer  javni del → Entra ID → App registrations → SignetMail → Certificates & secrets → Upload
# Uporaba: ./setup.sh   (geslo prebere iz GRAPH_CERT_PASSWORD v .env)
set -euo pipefail
cd "$(dirname "$0")"
# shellcheck disable=SC1091
[ -f .env ] && set -a && . ./.env && set +a
: "${GRAPH_CERT_PASSWORD:?Nastavi GRAPH_CERT_PASSWORD v .env}"

as_root() { if [ "$(id -u)" = 0 ]; then "$@"; else sudo "$@"; fi; }

mkdir -p data certs
as_root chown 1654 data

if [ -f certs/graph.pfx ]; then
  echo "certs/graph.pfx že obstaja — certifikata ne ustvarjam znova."
  exit 0
fi

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
openssl req -x509 -newkey rsa:2048 -nodes -days 730 -subj "/CN=SignetMail Graph" \
  -keyout "$tmp/key.pem" -out "$tmp/cert.pem" 2>/dev/null
openssl pkcs12 -export -out certs/graph.pfx -inkey "$tmp/key.pem" -in "$tmp/cert.pem" -passout "pass:$GRAPH_CERT_PASSWORD"
openssl x509 -in "$tmp/cert.pem" -outform der -out certs/graph.cer

# Vsebnik teče kot uid 1654 ("app"): mapa in pfx morata biti berljiva zanj, ne pa za vse.
as_root chmod 755 certs
as_root chown 1654 certs/graph.pfx
as_root chmod 600 certs/graph.pfx

echo "Ustvarjeno. Naloži certs/graph.cer v Entra (Certificates & secrets → Certificates)."
echo "Odtis (SHA-1): $(openssl x509 -in "$tmp/cert.pem" -noout -fingerprint -sha1 | cut -d= -f2 | tr -d :)"
