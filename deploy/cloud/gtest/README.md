# Testna namestitev za Google Workspace (gtest)

Drugi SignetMail na produkcijskem strežniku, povezan z Google Workspace na poddomeni `g.signetmail.si`.
Portal: `https://gtest.signetmail.si/portal/`. Produkcija (Entra) ostane nespremenjena.

## 1. Google Workspace (preizkus 14 dni)

1. workspace.google.com → **Začni brezplačni preizkus** → Business Starter, 1 uporabnik (ti).
2. Domena: **g.signetmail.si**. Prvi uporabnik postane super skrbnik, npr. `admin@g.signetmail.si`.
3. Google zahteva potrditev domene: v DNS dodaj zapis **TXT** za `g.signetmail.si`, ki ga pokaže.
   Zapisov MX za `g.signetmail.si` ni treba dodati — pošiljanje in podpisi delujejo tudi brez njih.
4. V admin.google.com ustvari še 2 testna uporabnika (Direktorij → Uporabniki) in jim izpolni
   **Delovno mesto, Oddelek, Telefon (služben in mobilni)**; enemu pusti telefon prazen.

## 2. DNS za portal

Zapis **A**: `gtest.signetmail.si` → `91.98.198.64`.

## 3. Google Cloud (približno 15 minut)

Sledi `docs/content/google-workspace.md`, koraki 1–3, prijavljen kot `admin@g.signetmail.si`:
- servisni račun + ključ JSON, omogoči **Admin SDK API** in **Gmail API**,
- domain-wide delegation (Client ID servisnega računa + obsegi iz dokumentacije),
- OAuth odjemalec (Internal, Web), **Authorized JavaScript origins**: `https://gtest.signetmail.si`.

## 4. Strežnik

```bash
sudo docker cp cloud-signetmail-api-1:/opt/signetmail/deploy/gtest-setup.sh ~/gtest-setup.sh
bash ~/gtest-setup.sh                         # ustvari /opt/signetmail/gtest/.env
nano /opt/signetmail/gtest/.env               # izpolni
nano /opt/signetmail/gtest/google/service-account.json   # prilepi vsebino ključa JSON
bash ~/gtest-setup.sh                         # zažene in doda gtest v Caddy
```

`.env`: `GOOGLE_ADMIN_EMAIL=admin@g.signetmail.si`, `GOOGLE_CLIENT_ID=…apps.googleusercontent.com`,
`PORTAL_OWNER=admin@g.signetmail.si`.

Dnevnik: `cd /opt/signetmail/gtest && sudo docker compose logs -f gtest-api`.
Posodobitev: `cd /opt/signetmail/gtest && sudo docker compose pull && sudo docker compose up -d`.
Odstranitev: `bash ~/gtest-setup.sh --remove`.

## 5. Kaj preizkusiti

| # | Test | Pričakovano |
|---|---|---|
| 1 | `https://gtest.signetmail.si/health` | `ok` po prvi sinhronizaciji |
| 2 | Prijava v portal z Googlom | gumb »Sign in with Google«, vstop kot lastnik |
| 3 | Osebni Gmail račun se poskusi prijaviti | zavrnjen |
| 4 | Iskanje uporabnika v pravilih | naziv, oddelek, telefoni iz Googla |
| 5 | Podpis z oblikovalcem + pravilo »vsi« → **Pošlji podpise zdaj** | število posodobljenih = število uporabnikov, brez napak |
| 6 | Gmail testnega uporabnika → Nastavitve → Podpis | podpis z logotipom, pravilni podatki |
| 7 | Uporabnik brez telefona | brez prazne vrstice |
| 8 | Sprememba naziva v Googlu, počakaj na sinhronizacijo (ali Pošlji zdaj) | nov naziv v Gmailu |
| 9 | Pravilo za Google skupino | podpis dobijo samo člani |
| 10 | Kampanja s pasico (datum od–do) | pasica v obdobju, potem izgine |
| 11 | Zelo dolg podpis (več slik) | jasna napaka »longer than 10000 characters« |
| 12 | Uporabnik ročno spremeni podpis, nato sprememba predloge | podpis se ponastavi |
| 13 | Pošlji mail na zunanji naslov (npr. svoj Outlook) | podpis in logotip prikazana pravilno |

Ob koncu preizkusa: `bash ~/gtest-setup.sh --remove`, preizkus Workspace prekliči v admin.google.com → Obračunavanje.
