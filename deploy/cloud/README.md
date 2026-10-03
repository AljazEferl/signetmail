# SignetMail na Hetzner VPS (Rocky Linux 10) — varna namestitev

SignetMail vstavlja besedilo v **vsa** sporočila podjetja, zato ga obravnavaj kot varnostno kritičen sistem.
Spodaj: kako ga postaviš, kaj je zaščiteno in kaj mora narediti človek.

## 1. Postavitev

1. Hetzner Cloud: strežnik CX23, Rocky Linux 10, **SSH ključ** ob ustvarjanju (brez gesla za root).
2. **Hetzner Cloud Firewall** (konzola → Firewalls): dovoli samo TCP 22 (samo tvoj IP), 80, 443. To je plast *pred* strežnikom.
3. DNS pri Neoservu: A (in AAAA) za `app.signetmail.si` → IP strežnika.
4. Prijava kot root, nato:
   ```bash
   dnf -y install git
   git clone https://github.com/AljazEferl/signetmail.git /opt/signetmail
   cd /opt/signetmail/deploy/cloud
   sudo ./harden.sh efi "ssh-ed25519 AAAA… efi@pc"      # glej spodaj, kaj naredi
   ```
   Skripta na koncu vpraša, ali prijava s ključem v drugem oknu deluje; šele po odgovoru `da` izklopi root in gesla.
5. `cp .env.example .env`, izpolni, `./setup.sh` (certifikat za Graph), `docker compose up -d`.
6. Entra: naloži `certs/graph.cer`, redirect URI `https://app.signetmail.si/portal/`.
7. Dnevna kopija: `crontab -e` → `0 3 * * * /opt/signetmail/deploy/cloud/backup.sh`, in kopije prenašaj izven strežnika (ali vklopi Hetzner Backups).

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
