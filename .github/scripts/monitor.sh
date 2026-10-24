#!/usr/bin/env bash
# Dnevna preverba produkcije (app.signetmail.si in signetmail.si). Izpiše napake in vrne 1, če kaj ne deluje.
set -uo pipefail
APP="${APP_URL:-https://app.signetmail.si}"
SITE="${SITE_URL:-https://signetmail.si}"
fail=0
report=""
check() { # opis, ukaz
  if eval "$2" >/dev/null 2>&1; then echo "OK   $1"; else echo "NAPAKA $1"; report+="- $1"$'\n'; fail=1; fi
}
get() { curl -fsSL --compressed --max-time 20 "$1"; }

check "API /health"                         "get $APP/health"
check "Portal /portal/"                     "get $APP/portal/ | grep -qi '<html'"
check "Dokumentacija /docs/"                "get $APP/docs/ | grep -qi 'SignetMail'"
check "Manifest dodatka (Mailbox 1.5)"      "get $APP/addin/manifest.xml | grep -q 'DefaultMinVersion=\"1.5\"'"
check "Manifest ima različico > 1.0.0.0"    "get $APP/addin/manifest.xml | grep -qE '<Version>1\.[1-9][0-9]*\.'"
check "Dodatek: commands-classic.js"        "get $APP/addin/commands-classic.js | grep -q 'signetmail'"
check "Dodatek: config.json"                "get $APP/addin/config.json | grep -q apiBaseUrl"
check "Stran: domača (SL)"                  "get $SITE/ | grep -q 'SignetMail'"
check "Stran: domača (EN)"                  "get $SITE/en/ | grep -q 'SignetMail'"
check "Stran: vodiči"                       "get $SITE/vodici/"
check "Stran: primerjava"                   "get $SITE/primerjava/"
check "Stran: sitemap.xml"                  "get $SITE/sitemap.xml | grep -q '<urlset'"
for host in "${APP#https://}" "${SITE#https://}"; do
  check "TLS certifikat $host velja še vsaj 14 dni" \
    "echo | openssl s_client -servername $host -connect $host:443 2>/dev/null | openssl x509 -noout -checkend 1209600"
done

if [ "$fail" = 1 ]; then
  printf '%s' "$report" > monitor-report.md
  exit 1
fi
