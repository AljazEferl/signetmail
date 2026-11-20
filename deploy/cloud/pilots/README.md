# Piloti: ločena instanca za vsako stranko

Stranka, ki hoče SignetMail preizkusiti brez namestitve pri sebi, dobi **svojo instanco** na našem
strežniku: svoj vsebnik, svojo bazo, svojo poddomeno in svoj certifikat. Nič si ne delijo.

```
/opt/signetmail/cloud/
├─ docker-compose.yml        Caddy + naša produkcijska instanca (app.signetmail.si)
├─ caddy-sites/              po ena datoteka na pilot (poddomena → vsebnik)
└─ pilots/
   ├─ docker-compose.pilot.yml   predloga za instanco pilota
   ├─ site.caddy.template        predloga za poddomeno
   └─ acme/                      pilot "acme"
      ├─ .env                    njegove nastavitve in geslo za pfx (chmod 600)
      ├─ docker-compose.yml      kopija predloge
      ├─ certs/graph.pfx         zasebni ključ za branje njihovega imenika
      └─ data/                   njihova baza
```

Zakaj tako in ne ena skupna večnajemniška instanca:

- **Obseg škode je ena stranka.** Napaka v filtriranju po najemniku ali vdor ne dosežeta drugih.
- **Teče po preizkušeni poti.** Enonajemniški način poganja našo produkcijo in Windows namestitev.
- **Izbris je dejanski.** Konec pilota je `down -v` in izbrisana mapa, ne poizvedba po skupni bazi.
- **Poverilnica ostane pri stranki.** Registracijo aplikacije naredijo v svojem najemniku in nam dajo
  client ID; preklic consenta v Entri je njihova odločitev in ne potrebuje nas. Nikoli nimamo ene
  aplikacije z dostopom v imenike več podjetij.

## Prijava z obrazca

Podjetje se prijavi na signetmail.si. Oddaja ne ustvari ničesar — zapiše se zahteva s potrjenimi pogoji in DPA,
podjetje pa takoj dobi naslov strani za uvajanje (`/uvod/<žeton>`), kjer so koraki za Entro izpisani z njihovimi
vrednostmi. Prijave pregledaš z:

```bash
./pilot-requests.sh          # tiste, ki čakajo na odločitev
./pilot-requests.sh --all    # vse
./new-pilot.sh acme --from-request   # zagon s podatki iz prijave
```

`--from-request` vzame poddomeno, kontakt in — ko ju stranka vpiše na strani za uvajanje — ID najemnika in
aplikacije. Prvi zagon jih prepiše, kolikor jih je, drugi zagon pa ju osveži, preden dvigne instanco.
Javni del certifikata se ob tem skopira v `data/pilots/<ime>.cer`, da ga stran za uvajanje ponudi v prenos.

Na strežniku ponudnika mora biti v `.env` vklopljeno `SIGNETMAIL_PILOTS=true`; brez tega obrazca in strani
za uvajanje ni.

## Nov pilot (brez obrazca)

```bash
cd /opt/signetmail/cloud
./new-pilot.sh acme                 # naredi mapo, certifikat in .env; izpiše navodila za Entro
# stranka naredi registracijo aplikacije in naloži certs/graph.cer
# v pilots/acme/.env vpiši ENTRA_TENANT_ID, ENTRA_CLIENT_ID, PORTAL_OWNER
# po podpisu pogojev in DPA: ACCEPT_EULA=true
./new-pilot.sh acme                 # zažene instanco in poddomeno
```

Prvi zagon samo pripravi; drugi zažene. Skripta je idempotentna in certifikata ne povozi.
Za svojo domeno stranke: `./new-pilot.sh acme --host podpisi.acme.si` (CNAME na ta strežnik).

Rok pilota se zapiše v `PILOT_ENDS` (privzeto 30 dni, `--days N` za drugače). Vgrajena licenca
neodvisno od tega omeji preizkus na 30 dni in 50 aktivnih uporabnikov.

## Google Workspace

Prijava na obrazcu vpraša, ali podjetje uporablja Microsoft 365 ali Google Workspace, in stran za uvajanje
izpiše ustrezne korake. Pri Googlu certifikata za Graph ni; imenik bere servisni račun stranke:

1. stranka naredi servisni račun in ključ JSON v svojem Google Cloud projektu,
2. v skrbniški konzoli mu da pooblastilo za celotno domeno s štirimi obsegi (trije za branje imenika,
   `gmail.settings.basic` za zapis podpisa),
3. naredi odjemalca OAuth za prijavo v portal,
4. na strani za uvajanje vpiše e-naslov super skrbnika in ID odjemalca OAuth.

Ključ JSON **ne gre prek obrazca** — stranka ti ga pošlje po dogovorjeni poti, ti pa ga prilepiš v
`pilots/<ime>/google/service-account.json`. Brez te datoteke se instanca ne zažene.

## Omrežje

Instanca pilota se priklopi na omrežje glavne namestitve (`cloud_default`, torej `<ime mape>_default`)
kot na zunanje omrežje — isto počne `gtest/setup.sh`. Tega omrežja **ne preimenujemo**: Docker ga ne
more odstraniti, dokler je nanj priklopljen tuj vsebnik, zato bi preimenovanje ustavilo produkcijo
na pol poti. Če glavna namestitev stoji v drugače imenovani mapi, `new-pilot.sh` pravo ime zapiše v
`EDGE_NETWORK` v `.env` pilota.

## Vzdrževanje

```bash
./update-pilots.sh            # posodobi vse in preveri /health; opozori na potekle roke
./update-pilots.sh acme       # samo enega
./remove-pilot.sh acme        # konec pilota: kopija, nato izbris vsebnika, baze in poddomene
```

## Pravila, ki si jih postavimo

1. **Največ pet hkratnih pilotov.** Omejitev ni tehnična, ampak zato, da jih zmoremo podpirati.
2. **Brez `ACCEPT_EULA=true` se instanca ne zažene.** Pogoji in DPA so podpisani pred prvim zagonom,
   ne po njem.
3. **Rok je zapisan vnaprej.** Po `PILOT_ENDS` se pilot bodisi podaljša zavestno bodisi odstrani.
4. **Kopije pilotov ne hranimo dlje, kot je treba.** Ob izbrisu na zahtevo stranke odstranimo tudi
   `backups/pilot-*.tar.gz`.
5. **V `.env` in `certs/` sta geslo in zasebni ključ.** Ne gresta v kopije, ne v dnevnike, ne v klepet.
