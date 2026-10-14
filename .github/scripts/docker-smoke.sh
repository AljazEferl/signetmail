#!/usr/bin/env bash
# Dimni preizkus Docker imagea: zažene API v vsebniku (HTTP in HTTPS) in preveri ključne odgovore.
# Uporaba: .github/scripts/docker-smoke.sh <image>
set -uo pipefail
image=$1
failures=()

fail() { failures+=("$1"); echo "FAIL: $1"; }

wait_healthy() { # url, container
  for _ in $(seq 1 60); do
    code=$(curl -sk -o /dev/null -w '%{http_code}' "$1/health" || true)
    [ "$code" = "200" ] && return 0
    sleep 1
  done
  logs=$(docker logs "$2" 2>&1 | grep -vE '^\s*$' | tail -n 15 | tr '\n' ' ' | cut -c1-1200)
  fail "$2: /health ni vrnil 200 v 60 s (zadnji: $code). Dnevnik: $logs"
  return 1
}

expect_status() { # url, expected, label
  code=$(curl -sk -o /dev/null -w '%{http_code}' "$1" || true)
  [ "$code" = "$2" ] && echo "OK   $3 ($code)" || fail "$3: pričakovano $2, dobljeno $code"
}

# ---------- Brez sprejema licenčnih pogojev se strežnik ne sme zagnati ----------
if timeout 60 docker run --rm --name smoke-eula "$image" >/dev/null 2>&1; then fail "brez ACCEPT_EULA se je strežnik zagnal"; else echo "OK   brez sprejema pogojev se ne zažene"; fi

# ---------- HTTP (privzeto) ----------
docker run -d --name smoke-http -p 18080:8080 -e SignetMail__AcceptEula=true "$image" >/dev/null
if wait_healthy http://localhost:18080 smoke-http; then
  expect_status http://localhost:18080/health 200 "health"
  expect_status http://localhost:18080/api/v1/signature 401 "podpis brez prijave"
  www=$(curl -s -D - -o /dev/null http://localhost:18080/api/v1/signature | tr -d '\r' | grep -i '^www-authenticate:' || true)
  [[ "$www" == *Negotiate* ]] && echo "OK   izziv Negotiate" || fail "manjka WWW-Authenticate: Negotiate (dobljeno: '$www')"
  expect_status http://localhost:18080/dev 404 "razvojni endpointi izklopljeni v Production"
  expect_status http://localhost:18080/assets/logo-primer.png 200 "statični logo"
  expect_status http://localhost:18080/portal/ 200 "portal"
  expect_status http://localhost:18080/portal/rules 200 "portal: usmerjanje v brskalniku (SPA fallback)"
  expect_status http://localhost:18080/portal/config.json 200 "nastavitve portala"
  curl -s http://localhost:18080/portal/ | grep -q '<div id="root">' && echo "OK   portal index.html" || fail "portal ne vrne index.html"
  expect_status http://localhost:18080/uploads/00000000000000000000000000000000.png 404 "naložene slike: neobstoječa datoteka"
  expect_status http://localhost:18080/docs/ 200 "dokumentacija"
  expect_status http://localhost:18080/docs/install-server.html 200 "dokumentacija: podstran"
  expect_status http://localhost:18080/docs/assets/search-index.json 200 "dokumentacija: iskanje"
  docs_html=$(curl -s http://localhost:18080/docs/)
  [[ "$docs_html" == *"SignetMail documentation"* ]] && echo "OK   dokumentacija: vsebina" || fail "dokumentacija ne vrne vsebine"
  expect_status http://localhost:18080/addin/taskpane.html 200 "add-in: podokno"
  expect_status http://localhost:18080/addin/commands-classic.js 200 "add-in: klasični Outlook"
  expect_status http://localhost:18080/addin/config.json 200 "add-in: nastavitve"
  manifest=$(curl -s http://localhost:18080/addin/manifest.xml)
  [[ "$manifest" == *"http://localhost:18080/addin/taskpane.html"* && "$manifest" != *"{{ADDIN_URL}}"* ]] \
    && echo "OK   add-in: manifest z naslovom strežnika" || fail "add-in: manifest nima pravih URL-jev"
  uid=$(docker exec smoke-http id -u)
  [ "$uid" != "0" ] && echo "OK   teče kot uid $uid (ne root)" || fail "vsebnik teče kot root"
  docker exec smoke-http sh -c 'ls /usr/lib/x86_64-linux-gnu/libgssapi_krb5.so.2' >/dev/null 2>&1 \
    && echo "OK   GSSAPI knjižnica" || fail "manjka libgssapi_krb5 (Kerberos)"
fi

# ---------- Za reverse proxyjem (Caddy) kot v deploy/cloud ----------
docker run -d --name smoke-proxy -p 18081:8080 -e ASPNETCORE_FORWARDEDHEADERS_ENABLED=true -e SignetMail__AcceptEula=true "$image" >/dev/null
if wait_healthy http://localhost:18081 smoke-proxy; then
  manifest=$(curl -s -H "Host: app.signetmail.si" -H "X-Forwarded-Proto: https" http://localhost:18081/addin/manifest.xml)
  [[ "$manifest" == *"https://app.signetmail.si/addin/commands.html"* ]] \
    && echo "OK   za proxyjem: https naslov iz X-Forwarded-Proto" || fail "za proxyjem manifest nima https://app.signetmail.si/addin"
fi

# ---------- HTTPS kot v docker-compose.yml ----------
certdir=$(mktemp -d)
openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj "/CN=localhost" \
  -keyout "$certdir/key.pem" -out "$certdir/cert.pem" 2>/dev/null
openssl pkcs12 -export -out "$certdir/signetmail.pfx" -inkey "$certdir/key.pem" -in "$certdir/cert.pem" -passout pass:smoke
# Vsebnik teče kot neprivilegiran uporabnik: mapa in datoteka morata biti berljivi zanj.
chmod 755 "$certdir"
chmod 644 "$certdir/signetmail.pfx"

docker run -d --name smoke-https -p 18443:8443 -e SignetMail__AcceptEula=true \
  -e ASPNETCORE_HTTP_PORTS= -e ASPNETCORE_HTTPS_PORTS=8443 \
  -e ASPNETCORE_Kestrel__Certificates__Default__Path=/certs/signetmail.pfx \
  -e ASPNETCORE_Kestrel__Certificates__Default__Password=smoke \
  -v "$certdir:/certs:ro" "$image" >/dev/null
if wait_healthy https://localhost:18443 smoke-https; then
  expect_status https://localhost:18443/health 200 "health prek HTTPS"
  issuer=$(echo | openssl s_client -connect localhost:18443 2>/dev/null | openssl x509 -noout -subject 2>/dev/null || true)
  [[ "$issuer" == *localhost* ]] && echo "OK   uporablja priklopljen certifikat" || fail "HTTPS ne uporablja priklopljenega certifikata ($issuer)"
fi

docker rm -f smoke-http smoke-https smoke-proxy >/dev/null 2>&1

if [ ${#failures[@]} -gt 0 ]; then
  msg=$(printf '%s%%0A' "${failures[@]}")
  echo "::error title=Docker smoke test::$msg"
  exit 1
fi
echo "Vsi dimni preizkusi uspešni."
