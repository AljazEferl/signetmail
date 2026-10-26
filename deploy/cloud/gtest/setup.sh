#!/usr/bin/env bash
# Testna namestitev SignetMail za Google Workspace na istem strežniku kot produkcija.
# Teče kot ločen vsebnik (gtest-api) v omrežju produkcijskega Caddyja, ki ga doda na naslov GTEST_HOST.
# Produkcija (/opt/signetmail/cloud) ostane nespremenjena, razen enega bloka v Caddyfile.
#
# Uporaba (kot efi):  bash setup.sh            prvi zagon: ustvari mapo in .env, nato ga izpolni
#                     bash setup.sh            drugi zagon: preveri .env, ključ, zažene in doda Caddy blok
# Odstranitev:        bash setup.sh --remove
set -euo pipefail

DIR=/opt/signetmail/gtest
PROD=/opt/signetmail/cloud
GTEST_HOST=${GTEST_HOST:-gtest.signetmail.si}
MARK="# --- gtest (testna namestitev Google Workspace) ---"

if [ "${1:-}" = "--remove" ]; then
  cd "$DIR" && sudo docker compose down || true
  if grep -qF "$MARK" "$PROD/Caddyfile"; then
    sudo sed -i "/^$MARK\$/,/^# --- konec gtest ---\$/d" "$PROD/Caddyfile"
    (cd "$PROD" && sudo docker compose exec -T caddy caddy reload --config /etc/caddy/Caddyfile)
  fi
  echo "Testna namestitev ustavljena. Podatki ostanejo v $DIR (izbriši z: sudo rm -rf $DIR)."
  exit 0
fi

sudo mkdir -p "$DIR/data" "$DIR/google"
sudo chown "$(id -un):" "$DIR"
cd "$DIR"

if [ ! -f .env ]; then
  cat > .env <<EOF
# Izpolni in ponovno poženi: bash setup.sh
GOOGLE_DOMAIN=g.signetmail.si
GOOGLE_ADMIN_EMAIL=
GOOGLE_CLIENT_ID=
PORTAL_OWNER=
GTEST_HOST=$GTEST_HOST
EOF
  chmod 600 .env
  echo "Ustvarjen $DIR/.env — izpolni ga (nano $DIR/.env) in v $DIR/google/ shrani service-account.json, nato znova: bash setup.sh"
  exit 0
fi

# shellcheck disable=SC1091
set -a && . ./.env && set +a
missing=""
for v in GOOGLE_DOMAIN GOOGLE_ADMIN_EMAIL GOOGLE_CLIENT_ID PORTAL_OWNER GTEST_HOST; do
  [ -n "${!v:-}" ] || missing="$missing $v"
done
[ -z "$missing" ] || { echo "V .env manjka:$missing"; exit 1; }
[ -s google/service-account.json ] || { echo "Manjka $DIR/google/service-account.json"; exit 1; }

# Vsebnik teče kot uid 1654: bere ključ, piše v data/.
sudo chown -R root:1654 google && sudo chmod 750 google && sudo chmod 640 google/service-account.json
sudo chown -R 1654:1654 data

cat > docker-compose.yml <<'EOF'
# Ustvari setup.sh — ročne spremembe se ob naslednjem zagonu prepišejo.
services:
  gtest-api:
    image: ghcr.io/aljazeferl/signetmail-api:${SIGNETMAIL_VERSION:-latest}
    restart: unless-stopped
    expose:
      - "8080"
    cap_drop:
      - ALL
    security_opt:
      - no-new-privileges:true
    mem_limit: 768m
    pids_limit: 512
    logging:
      driver: json-file
      options:
        max-size: "10m"
        max-file: "3"
    environment:
      ASPNETCORE_ENVIRONMENT: Production
      ASPNETCORE_FORWARDEDHEADERS_ENABLED: "true"
      SignetMail__AcceptEula: "true"
      SignetMail__PublicUrl: https://${GTEST_HOST}
      SignetMail__Portal__Owners__0: ${PORTAL_OWNER}
      SignetMail__Directory__Source: Google
      SignetMail__Google__ServiceAccountKeyFile: /google/service-account.json
      SignetMail__Google__AdminEmail: ${GOOGLE_ADMIN_EMAIL}
      SignetMail__Google__ClientId: ${GOOGLE_CLIENT_ID}
      SignetMail__Google__AllowedDomains__0: ${GOOGLE_DOMAIN}
      SignetMail__Google__PushSignatures: "true"
    volumes:
      - ./data:/app/data
      - ./google:/google:ro
    networks:
      - prod
networks:
  prod:
    external: true
    name: cloud_default
EOF

sudo docker compose pull -q
sudo docker compose up -d

if ! grep -qF "$MARK" "$PROD/Caddyfile"; then
  # >> ohrani datoteko (inode), ki jo ima Caddy priklopljeno.
  sudo tee -a "$PROD/Caddyfile" >/dev/null <<EOF

$MARK
$GTEST_HOST {
	encode zstd gzip
	header -Server
	reverse_proxy gtest-api:8080 {
		lb_try_duration 30s
	}
}
# --- konec gtest ---
EOF
fi
(cd "$PROD" && sudo docker compose exec -T caddy caddy reload --config /etc/caddy/Caddyfile)

echo "Čakam na zagon …"
for _ in $(seq 1 30); do
  state=$(curl -s --max-time 5 "https://$GTEST_HOST/health" || true)
  [ -n "$state" ] && break
  sleep 4
done
echo "/health: ${state:-ni odgovora}"
echo "Dnevnik: cd $DIR && sudo docker compose logs -f gtest-api"
echo "Portal:  https://$GTEST_HOST/portal/"
