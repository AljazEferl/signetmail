# SignetMail na Hetzner VPS (Rocky Linux 10) — varna namestitev

SignetMail vstavlja besedilo v **vsa** sporočila podjetja, zato ga obravnavaj kot varnostno kritičen sistem.
Spodaj: kako ga postaviš, kaj je zaščiteno in kaj mora narediti človek.

## 1. Postavitev

1. Hetzner Cloud: strežnik CX23, Rocky Linux 10, **SSH ključ** ob ustvarjanju (brez gesla za root).
2. **Hetzner Cloud Firewall** (konzola → Firewalls): dovoli samo TCP 22 (samo tvoj IP), 80, 443. To je plast *pred* strežnikom.
3. DNS pri Neoservu: A (in AAAA) za `app.signetmail.si` → IP strežnika.
4. Prijava kot root, nato:
   ```bash
   mkdir -p /opt/signetmail/cloud && cd /opt/signetmail/cloud
   curl -fsSL https://github.com/AljazEferl/signetmail-releases/releases/latest/download/signetmail-deploy.tar.gz | tar xz
   sudo ./harden.sh efi "ssh-ed25519 AAAA… efi@pc"      # glej spodaj, kaj naredi
   ```
   Skripta na koncu vpraša, ali prijava s ključem v drugem oknu deluje; šele po odgovoru `da` izklopi root in gesla.
5. `cp .env.example .env`, izpolni, `./setup.sh` (certifikat za Graph), `docker compose up -d`.
6. Entra: naloži `certs/graph.cer`, redirect URI `https://app.signetmail.si/portal/`.
7. Posodobitve: `./update.sh` (kopija, nov image, preverjanje `/health`, samodejni povratek; `--reboot-if-needed` za jedrske popravke). Caddy med zamenjavo vsebnika počaka do 30 s, zato uporabniki izpada ne opazijo.
8. Dnevna kopija: `crontab -e` → `0 3 * * * /opt/signetmail/cloud/backup.sh` (mapa je kjer je `docker-compose.yml`). Kopije v GitHub: glej razdelek 4.

## 2. Kaj je zaščiteno

| Plast | Ukrep |
|---|---|
| Omrežje | Hetzner firewall + firewalld (22 z omejitvijo hitrosti, 80, 443); API vsebnika ni objavljen na gostitelju, dosegljiv je samo prek Caddyja |
| Gostitelj | SSH samo s ključem, brez root; fail2ban; samodejne varnostne posodobitve; SELinux enforcing; sysctl utrditev |
| Vsebniki | `cap_drop: ALL`, `no-new-privileges`, omejitve pomnilnika in procesov, rotacija dnevnikov, aplikacija teče kot neroot (uid 1654) |
| Proxy (Caddy) | samodejni HTTPS (Let's Encrypt), HSTS, omejitev telesa zahtevka 2 MB, skrit `Server`, `/dev` blokiran, neobvezna omejitev portala na IP naslove (`PORTAL_ALLOWED_IPS`) |
| Aplikacija | CSP za portal (brez inline skript), `X-Frame-Options: DENY`, `nosniff`, `no-store` za API, omejitev števila zahtevkov (600/min/IP, javne poti 120/min), omejitev velikosti zahtevkov in glav, `/health` brez podatkov o uporabnikih/napakah |
| Predloge | izpis polj HTML-kodiran, Liquid z omejitvijo ukazov in gnezdenja (zanke), brez dostopa do .NET objektov, podpis ne sme vsebovati skript/dogodkov/`javascript:`, logotipi samo PNG/JPEG/GIF po vsebini (ne SVG), kampanje samo https |
| Podatki | SQL samo prek EF Core (parametri); preusmeritve pasic so shranjene na strežniku (brez odprte preusmeritve); statistika samo zbirna |
| Dostop | Entra ID (Bearer žetoni), vloge Viewer/Editor/Admin/Owner, potrditveni potek objave, revizijska sled |

## 3. Kar mora narediti človek (aplikacija tega ne more)

- **Entra ID → Enterprise applications → SignetMail → Properties → "Assignment required" = Yes**, in dodeli samo skrbnike.
- **Conditional Access**: MFA za skrbnike portala (in po možnosti samo skladne naprave).
- Graph dovoljenja samo `User.Read.All`, `Group.Read.All`, `GroupMember.Read.All` (aplikacijska), certifikat namesto skrivnosti. Certifikat poteče po 730 dneh — zapiši si datum.
- `PORTAL_ALLOWED_IPS` nastavi na naslov pisarne/VPN, ko ni več potreben dostop od drugod.
- Redno `docker compose pull && docker compose up -d` (nove različice slike) in preverjanje `docker compose logs`.
- Obnovitev: vsaj enkrat preizkusi, da kopija iz `backups/` res deluje na čistem strežniku.
- Nikoli ne vklopi `ASPNETCORE_ENVIRONMENT=Development` na javnem strežniku (razvojna prijava z glavo in `/dev` poti).

## 4. Šifrirane kopije v zaseben GitHub repozitorij

Kopija vsebuje organizacije, pravila, dostope in revizijsko sled, zato gre v GitHub samo **šifrirana** (AES-256) in v **zaseben** repozitorij.

1. GitHub: nov **zaseben** repozitorij `signetmail-backups` (prazen).
2. Na strežniku ustvari ključ samo za ta repozitorij:
   ```bash
   ssh-keygen -t ed25519 -N "" -f ~/.ssh/backup_deploy
   cat ~/.ssh/backup_deploy.pub
   ```
   Javni del dodaj v repozitoriju: Settings → Deploy keys → Add → **Allow write access**. Ključ tako velja samo za ta repozitorij.
3. Geslo za šifriranje (shrani ga v upravitelj gesel — brez njega kopije ni mogoče odpreti):
   ```bash
   cd /opt/signetmail/cloud
   openssl rand -base64 32 > .backup-passphrase && chmod 600 .backup-passphrase
   echo 'BACKUP_GIT_REMOTE=git@github.com:<uporabnik>/signetmail-backups.git' >> .env
   ./backup.sh
   ```
4. Obnovitev:
   ```bash
   git clone git@github.com:<uporabnik>/signetmail-backups.git
   openssl enc -d -aes-256-cbc -pbkdf2 -iter 600000 -in signetmail-<čas>.tar.gz.enc -pass file:.backup-passphrase | tar -xz
   ```
   Dobiš `signetmail.db` in `uploads/`; ustavi vsebnik, vsebino skopiraj v `data/` (lastnik uid 1654) in ga zaženi.

## Predstavitvena stran (signetmail.si)

Stran je statična in jo streže Caddy iz `./site`. Zgradi se iz `site/index.html` in vsebuje slovensko (`/`) in angleško (`/en/`) različico, `sitemap.xml`, `robots.txt`, pisave in slike:

```
node site/build.mjs          # v korenu repozitorija; zapiše v deploy/cloud/site/
```

Na strežnik prenesi celotno mapo (z `scp -r deploy/cloud/site/*` v `/opt/signetmail/cloud/site/`), `Caddyfile` in `sudo docker compose up -d`. Pisave so lokalne (brez Google Fonts). Sliki `og.png` in `apple-touch-icon.png` se ponovno ustvarita z `python3 site/make-images.py`.

## Piloti: ločena instanca za vsako stranko (priporočeno)

Stranka, ki hoče produkt preizkusiti brez namestitve pri sebi, dobi svojo instanco na tem strežniku: svoj vsebnik, svojo bazo, svojo poddomeno in svoj certifikat. Registracijo aplikacije naredi stranka v svojem najemniku, zato poverilnica ostane pri njej in jo lahko kadar koli prekliče. Konec pilota je dejanski izbris.

```
./new-pilot.sh acme          # pripravi mapo, certifikat in .env; izpiše navodila za Entro
./new-pilot.sh acme          # po izpolnjenem .env zažene instanco in poddomeno
./update-pilots.sh           # posodobi vse pilote in preveri /health
./remove-pilot.sh acme       # konec pilota: kopija, nato izbris
```

Podrobno (razporeditev map, zakaj ločeno in ne skupno, pravila glede rokov in DPA): [`pilots/README.md`](pilots/README.md).

## Večnajemniški način (SaaS) — spremenljivke v `.env`

Za pilote tega ni treba vklapljati — ločene instance so varnejša pot. Smiselno postane šele, ko je strank toliko, da je ena instanca na stranko predrago vzdrževati. Privzeto vse ostane enonajemniško. Za več strank dodaj v `.env`: `SIGNETMAIL_MULTITENANT=true`, `AUTH_TENANT=organizations`, `PLATFORM_ADMIN=<tvoj UPN>`, podatke ponudnika `LEGAL_OPERATOR`, `LEGAL_ADDRESS`, `LEGAL_REG` ali `LEGAL_VAT`, `LEGAL_EMAIL`. Nove stranke čakajo na tvojo odobritev v portalu (Stranke). Ob incidentu: `LOCKDOWN=true` in `docker compose up -d`.
