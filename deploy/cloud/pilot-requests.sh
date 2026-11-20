#!/usr/bin/env bash
# Prijave podjetij na pilot, kot jih je zapisal obrazec na signetmail.si.
#
# Uporaba:  ./pilot-requests.sh            vse, ki čakajo na odločitev
#           ./pilot-requests.sh --all      vse, tudi obdelane
#
# Bere bazo glavne namestitve (SQLite) z Pythonovim modulom sqlite3, zato ne potrebuje ničesar nameščenega.
# Potrditev prijave je nato: ./new-pilot.sh <ime> --from-request
set -euo pipefail
cd "$(dirname "$0")"

db="${SIGNETMAIL_DB:-data/signetmail.db}"
[ -f "$db" ] || { echo "Baze $db ni. Če uporabljaš PostgreSQL, prijave poglej v portalu (Stranke)." >&2; exit 1; }

all=0
case "${1:-}" in
  --all) all=1 ;;
  --delete)
    slug="${2:?Uporaba: ./pilot-requests.sh --delete <ime>}"
    # Instanca pilota je ločena od prijave: če teče, jo odstrani remove-pilot.sh, tu brišemo samo zapis.
    [ -d "pilots/$slug" ] && echo "Opozorilo: mapa pilots/$slug obstaja — instanco odstrani z ./remove-pilot.sh $slug"
    python3 - "$db" "$slug" <<'PY'
import sqlite3, sys
db, slug = sys.argv[1], sys.argv[2]
con = sqlite3.connect(db)
n = con.execute('DELETE FROM "PilotRequests" WHERE "Slug" = ?', (slug,)).rowcount
con.commit()
print(f"Izbrisanih prijav: {n}" if n else f"Prijave '{slug}' ni.")
PY
    exit 0 ;;
esac

python3 - "$db" "$all" <<'PY'
import sqlite3, sys
db, show_all = sys.argv[1], sys.argv[2] == "1"
states = {0: "čaka", 1: "potrjena", 2: "teče", 3: "zavrnjena"}
con = sqlite3.connect(f"file:{db}?mode=ro", uri=True)
rows = con.execute(
    'SELECT "Slug","Host","Company","Domain","ContactName","ContactEmail","Status",'
    '"CreatedUtc","TermsAcceptedUtc","EntraTenantId","EntraClientId" '
    'FROM "PilotRequests" ' + ("" if show_all else 'WHERE "Status" IN (0,1) ') +
    'ORDER BY "CreatedUtc" DESC').fetchall()
if not rows:
    print("Ni prijav." if show_all else "Nobena prijava ne čaka.")
for slug, host, company, domain, name, email, status, created, accepted, tid, cid in rows:
    print(f"\n{slug}  [{states.get(status, status)}]  {host}")
    print(f"  {company} ({domain}) · {name} <{email}>")
    print(f"  oddano {created[:16]} · pogoji in DPA potrjeni {accepted[:16]}")
    print(f"  Entra: {'najemnik ' + tid + ', aplikacija ' + cid if tid and cid else 'še ni vpisan'}")
    if status in (0, 1):
        print(f"  zagon: ./new-pilot.sh {slug} --from-request")
PY
