using System.Net;
using System.Text;

namespace SignetMail.Api.Legal;

/// <summary>
/// Pravna besedila storitve (pogoji uporabe, zasebnost, pogodba o obdelavi podatkov, podizvajalci) v slovenščini in angleščini.
/// Podatke ponudnika dobijo iz nastavitev (<see cref="LegalOptions"/>), nikoli niso vpisani v kodo.
/// Pri razlikah velja slovenska različica.
/// </summary>
public static class LegalPages
{
    public static readonly string[] Pages = ["terms", "privacy", "dpa", "subprocessors"];

    public static bool IsKnown(string page) => Pages.Contains(page, StringComparer.Ordinal);

    public static string Render(string page, string lang, LegalOptions legal)
    {
        var en = lang == "en";
        var (title, body) = page switch
        {
            "terms" => en ? ("Terms of Service", TermsEn) : ("Splošni pogoji uporabe", TermsSl),
            "privacy" => en ? ("Privacy Notice", PrivacyEn) : ("Obvestilo o zasebnosti", PrivacySl),
            "dpa" => en ? ("Data Processing Agreement", DpaEn) : ("Pogodba o obdelavi osebnih podatkov", DpaSl),
            _ => en ? ("Subprocessors", SubprocessorsEn) : ("Podizvajalci", SubprocessorsSl),
        };

        string Enc(string? value) => WebUtility.HtmlEncode(value ?? "");

        // Podatki ponudnika so neobvezni: kadar niso nastavljeni, besedila govorijo o ponudniku opisno,
        // namesto da bi strani sploh ne bilo. Vsak podatek se izpiše le, če obstaja.
        var operatorLine = new StringBuilder();
        if (string.IsNullOrWhiteSpace(legal.OperatorName))
        {
            operatorLine.Append(en ? "the provider of the SignetMail service" : "ponudnik storitve SignetMail");
        }
        else
        {
            operatorLine.Append(Enc(legal.OperatorName));
            if (!string.IsNullOrWhiteSpace(legal.Address))
            {
                operatorLine.Append(", ").Append(Enc(legal.Address));
            }

            if (!string.IsNullOrWhiteSpace(legal.RegistrationNumber))
            {
                operatorLine.Append(en ? ", registration no. " : ", matična št. ").Append(Enc(legal.RegistrationNumber));
            }

            if (!string.IsNullOrWhiteSpace(legal.VatId))
            {
                operatorLine.Append(en ? ", tax / VAT ID " : ", davčna št. / ID za DDV ").Append(Enc(legal.VatId));
            }
        }

        var html = body
            .Replace("{{operator}}", operatorLine.ToString(), StringComparison.Ordinal)
            .Replace("{{contact}}", Enc(legal.ContactEmail), StringComparison.Ordinal)
            .Replace("{{privacy}}", Enc(legal.PrivacyContact), StringComparison.Ordinal)
            .Replace("{{version}}", Enc(legal.TermsVersion), StringComparison.Ordinal);

        var other = en ? "sl" : "en";
        var nav = new StringBuilder();
        foreach (var (key, sl, enName) in new[] { ("terms", "Pogoji", "Terms"), ("privacy", "Zasebnost", "Privacy"), ("dpa", "DPA", "DPA"), ("subprocessors", "Podizvajalci", "Subprocessors") })
        {
            nav.Append($"<a href=\"/legal/{key}?lang={lang}\"{(key == page ? " aria-current=\"page\"" : "")}>{(en ? enName : sl)}</a>");
        }

        var version = (en ? "Version " : "Različica ") + Enc(legal.TermsVersion) + (en ? ". The Slovenian version prevails." : "");
        return Template
            .Replace("@@lang@@", lang, StringComparison.Ordinal)
            .Replace("@@title@@", title, StringComparison.Ordinal)
            .Replace("@@nav@@", nav.ToString(), StringComparison.Ordinal)
            .Replace("@@page@@", page, StringComparison.Ordinal)
            .Replace("@@other@@", other, StringComparison.Ordinal)
            .Replace("@@otherName@@", en ? "Slovenščina" : "English", StringComparison.Ordinal)
            .Replace("@@version@@", version, StringComparison.Ordinal)
            .Replace("@@body@@", html, StringComparison.Ordinal);
    }

    private const string Template = """
        <!doctype html>
        <html lang="@@lang@@"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <title>@@title@@ · SignetMail</title>
        <style>
        :root{--bg:#fff;--fg:#1c1b1a;--muted:#6a6561;--line:#e3dfda;--accent:#1e5eff}
        @media (prefers-color-scheme:dark){:root{--bg:#161514;--fg:#ecebe9;--muted:#a09a94;--line:#2e2c2a;--accent:#7aa2ff}}
        body{margin:0;background:var(--bg);color:var(--fg);font:16px/1.65 system-ui,-apple-system,"Segoe UI",sans-serif}
        main{max-width:46rem;margin:0 auto;padding:24px 16px 64px}
        nav{display:flex;gap:16px;flex-wrap:wrap;border-bottom:1px solid var(--line);padding-bottom:12px;margin-bottom:24px}
        nav a{color:var(--muted);text-decoration:none}nav a[aria-current]{color:var(--fg);font-weight:600}
        a{color:var(--accent)}h1{font-size:1.7rem;margin:0 0 4px}h2{font-size:1.15rem;margin:28px 0 6px}
        .meta{color:var(--muted);font-size:.9rem}table{border-collapse:collapse;width:100%}td,th{border:1px solid var(--line);padding:8px;text-align:left;vertical-align:top;font-size:.93rem}
        </style></head><body><main>
        <nav>@@nav@@<span style="flex:1"></span><a href="/legal/@@page@@?lang=@@other@@">@@otherName@@</a></nav>
        <h1>@@title@@</h1>
        <p class="meta">@@version@@</p>
        @@body@@
        </main></body></html>
        """;

    // ------------------------------------------------------------------ slovenščina

    private const string TermsSl = """
        <p>Ponudnik storitve SignetMail je {{operator}} (v nadaljevanju: ponudnik). Kontakt: <a href="mailto:{{contact}}">{{contact}}</a>. Storitev je namenjena podjetjem in drugim organizacijam (poslovnim uporabnikom), ne potrošnikom.</p>
        <h2>1. Storitev</h2>
        <p>SignetMail je spletna storitev za upravljanje e-poštnih podpisov: iz imenika stranke (Microsoft Entra ID / Microsoft 365, po izbiri Google Workspace) prebere profile uporabnikov, jih vstavi v predloge podpisov po pravilih, ki jih določi stranka, in podpis dostavi v Outlook (dodatek) ali Gmail. Storitev bere samo profile uporabnikov imenika (ime, e-poštni naslov, delovno mesto, oddelek, telefon in podobno). E-poštnih sporočil ne bere in ne shranjuje.</p>
        <h2>2. Vpis in pooblastilo</h2>
        <p>Stranka je organizacija, ki se vpiše v storitev. Oseba, ki vpiše organizacijo, izjavlja, da je za to pooblaščena in da ta pogoji ter pogodba o obdelavi podatkov veljajo za organizacijo. Prvi vpisan uporabnik postane Lastnik, ki upravlja dostope. Dostop do imenika se odobri z administratorskim soglasjem v Microsoft 365; stranka ga lahko kadarkoli prekliče v Microsoft Entra.</p>
        <h2>3. Preizkus, cene in plačilo</h2>
        <p>Vsaka nova stranka dobi brezplačen preizkus (30 dni, do 50 aktivnih uporabnikov). Po izteku preizkusa ali licence se v portalu zaklenejo spremembe; že objavljeni podpisi delujejo naprej. Cene in način plačila se dogovorijo ločeno pred koncem preizkusa (ponudba ali cenik na spletni strani); do dogovora storitev ničesar ne zaračuna.</p>
        <h2>4. Dopustna raba</h2>
        <p>Stranka ne sme uporabljati storitve za nezakonito vsebino, preslepitev ali nadlegovanje, ne sme oteževati delovanja storitve in ne sme poskušati dostopati do podatkov drugih strank. Za vsebino podpisov (besedila, povezave, pasice) odgovarja stranka.</p>
        <h2>5. Razpoložljivost</h2>
        <p>Ponudnik storitev nudi z običajno skrbnostjo in jo vzdržuje po najboljših močeh, vendar ne jamči neprekinjenega delovanja, razen če je v pisni ponudbi dogovorjeno drugače. Storitev je zasnovana tako, da ob izpadu že objavljeni podpisi ne prenehajo delovati. Vzdrževalna dela se po možnosti opravijo izven delovnega časa.</p>
        <h2>6. Podatki stranke</h2>
        <p>Podatki stranke (predloge, pravila, kampanje, imenik) ostanejo last stranke. Ponudnik jih uporablja samo za izvajanje storitve in v skladu s <a href="/legal/dpa?lang=sl">pogodbo o obdelavi osebnih podatkov</a> ter <a href="/legal/privacy?lang=sl">obvestilom o zasebnosti</a>. Stranka lahko na zahtevo dobi izvoz podatkov. Po prenehanju uporabe se podatki izbrišejo, kot je opredeljeno v pogodbi o obdelavi.</p>
        <h2>7. Odgovornost</h2>
        <p>Ponudnik odgovarja za škodo, ki jo povzroči namenoma ali iz hude malomarnosti. V drugih primerih je odgovornost ponudnika omejena na znesek, ki ga je stranka plačala v zadnjih 12 mesecih pred škodnim dogodkom (pri brezplačnem preizkusu: storitev se nudi »kot je«). Ponudnik ne odgovarja za posredno škodo ali izgubljen dobiček, v obsegu, ki ga dovoljuje zakon.</p>
        <h2>8. Prenehanje</h2>
        <p>Stranka lahko uporabo kadarkoli opusti in zahteva izbris podatkov. Ponudnik lahko dostop začasno ustavi ali konča ob hudi ali ponavljajoči se kršitvi teh pogojev ali neplačilu dogovorjenih zneskov, po predhodnem obvestilu, razen kadar je takojšnji ukrep nujen zaradi varnosti.</p>
        <h2>9. Spremembe pogojev</h2>
        <p>Ponudnik lahko pogoje spremeni; o bistvenih spremembah obvesti Lastnika stranke po e-pošti ali v portalu najmanj 30 dni vnaprej. Če stranka s spremembo ne soglaša, lahko uporabo konča pred začetkom veljavnosti.</p>
        <h2>10. Pravo in pristojnost</h2>
        <p>Za razmerje velja pravo Republike Slovenije. Za reševanje sporov je pristojno stvarno pristojno sodišče po sedežu ponudnika.</p>
        """;

    private const string PrivacySl = """
        <p>Upravljavec podatkov o uporabnikih portala je {{operator}} (kontakt za zasebnost: <a href="mailto:{{privacy}}">{{privacy}}</a>). Za podatke iz imenika stranke, ki jih storitev obdeluje za stranko, je ponudnik obdelovalec; zanje velja <a href="/legal/dpa?lang=sl">pogodba o obdelavi osebnih podatkov</a>.</p>
        <h2>Katere podatke obdelujemo</h2>
        <table><tr><th>Podatki</th><th>Namen</th><th>Pravna podlaga</th></tr>
        <tr><td>Uporabniki portala: ime, UPN / e-poštni naslov, ID uporabnika in imenika (tenant) iz prijave Microsoft ali Google, vloge in dnevnik sprememb</td><td>Prijava, dodeljevanje pravic, sledljivost sprememb</td><td>Izvajanje pogodbe, zakoniti interes (varnost)</td></tr>
        <tr><td>Profili uporabnikov imenika stranke (ime, naslov e-pošte, delovno mesto, oddelek, podjetje, lokacija, telefon, članstvo v skupinah)</td><td>Izpolnitev podpisov</td><td>Ponudnik je obdelovalec; podlago določi stranka</td></tr>
        <tr><td>Štetje aktivnih uporabnikov (solni razpršek naslova in dan, brez imen)</td><td>Licenciranje</td><td>Izvajanje pogodbe</td></tr>
        <tr><td>Statistika kampanj (število vstavitev in klikov na dan, brez podatkov o prejemnikih)</td><td>Prikaz učinka kampanj</td><td>Izvajanje pogodbe</td></tr>
        <tr><td>Tehnični dnevniki strežnika (IP naslov, čas, naslov zahteve)</td><td>Varnost in odpravljanje napak</td><td>Zakoniti interes</td></tr></table>
        <p>Storitev ne bere e-pošte in ne uporablja sledilnih piškotkov ali oglaševalskih orodij. Portal ob prijavi shrani prijavni žeton v pomnilnik brskalnika, kar je nujno za delovanje.</p>
        <h2>Kdo prejme podatke</h2>
        <p>Podatke prejemajo samo podizvajalci s <a href="/legal/subprocessors?lang=sl">seznama podizvajalcev</a>. Podatkov ne prodajamo in ne uporabljamo za oglaševanje.</p>
        <h2>Kako dolgo hranimo</h2>
        <p>Podatke stranke hranimo, dokler stranka uporablja storitev; po prenehanju jih izbrišemo v 30 dneh, šifrirane varnostne kopije pa se prepišejo v rednem kroženju (najkasneje v 60 dneh). Dnevnik sprememb v portalu hranimo, dokler stranka uporablja storitev. Zapisi o štetju uporabnikov se po 60 dneh izbrišejo.</p>
        <h2>Prenosi izven EU</h2>
        <p>Podatki se obdelujejo v Evropski uniji. Varnostne kopije so pred prenosom k podizvajalcu šifrirane z ključem, ki ga podizvajalec nima. Kadar ponudniki, navedeni v seznamu podizvajalcev, podatke prenašajo izven EU, se opirajo na odločitev o ustreznosti (EU–ZDA okvir za zasebnost podatkov) ali standardne pogodbene klavzule.</p>
        <h2>Vaše pravice</h2>
        <p>Posameznik ima pravico do dostopa, popravka, izbrisa, omejitve, ugovora in prenosljivosti. Če so vaši podatki v imeniku podjetja, ki uporablja SignetMail, se najprej obrnite na to podjetje. Pritožbo lahko vložite pri Informacijskem pooblaščencu (www.ip-rs.si). Kontakt: <a href="mailto:{{privacy}}">{{privacy}}</a>.</p>
        """;

    private const string DpaSl = """
        <p>Ta pogodba po 28. členu Splošne uredbe o varstvu podatkov (GDPR) velja med stranko (upravljavec) in ponudnikom {{operator}} (obdelovalec) od vpisa stranke v storitev, in sicer za čas uporabe storitve. Je sestavni del <a href="/legal/terms?lang=sl">splošnih pogojev</a>.</p>
        <h2>1. Predmet in trajanje</h2>
        <p>Obdelovalec za upravljavca obdeluje osebne podatke, ki so potrebni za izvajanje storitve SignetMail (upravljanje in dostava e-poštnih podpisov), za čas uporabe storitve.</p>
        <h2>2. Vrsta obdelave, podatki in posamezniki</h2>
        <p>Obdelava: branje, shranjevanje v pomnilniku in bazi, uporaba za izpolnitev predlog podpisov, posredovanje v poštne odjemalce. Podatki: ime, e-poštni naslov (UPN), delovno mesto, oddelek, podjetje, lokacija, telefon, članstvo v skupinah. Posamezniki: zaposleni in drugi uporabniki imenika upravljavca ter uporabniki portala.</p>
        <h2>3. Navodila upravljavca</h2>
        <p>Obdelovalec podatke obdeluje samo po dokumentiranih navodilih upravljavca; ta pogodba in uporaba funkcij storitve so navodila. Če meni, da navodilo krši predpise, upravljavca obvesti.</p>
        <h2>4. Zaupnost</h2>
        <p>Osebe, ki imajo dostop do podatkov, so zavezane k zaupnosti.</p>
        <h2>5. Varnost</h2>
        <p>Obdelovalec izvaja ustrezne ukrepe, med drugim: šifriran prenos (TLS); ločitev podatkov strank na ravni baze (vsaka poizvedba je omejena na stranko); omejen dostop po vlogah in dnevnik sprememb; samo bralni dostop do imenika; šifrirane varnostne kopije; nobenih podatkov o prejemnikih e-pošte; štetje uporabnikov z razpršilom; redne posodobitve in samodejni testi, vključno s testi ločenosti strank.</p>
        <h2>6. Podizvajalci</h2>
        <p>Upravljavec daje splošno pooblastilo za podizvajalce s <a href="/legal/subprocessors?lang=sl">seznama</a>. O nameravani spremembi obdelovalec obvesti najmanj 30 dni vnaprej; upravljavec lahko iz utemeljenih razlogov ugovarja, sicer lahko pogodbo prekine. Obdelovalec podizvajalcem naloži enake obveznosti varstva podatkov.</p>
        <h2>7. Pomoč upravljavcu</h2>
        <p>Obdelovalec upravljavcu pomaga pri uveljavljanju pravic posameznikov, oceni učinkov in posvetovanju z nadzornim organom, kolikor je mogoče ob upoštevanju narave obdelave.</p>
        <h2>8. Kršitve varstva podatkov</h2>
        <p>Obdelovalec o kršitvi varstva osebnih podatkov upravljavca obvesti brez nepotrebnega odlašanja, praviloma v 48 urah po seznanitvi, in posreduje podatke, ki jih ima.</p>
        <h2>9. Prenehanje</h2>
        <p>Po prenehanju storitve obdelovalec na zahtevo upravljavca vrne podatke (izvoz) ter jih izbriše v 30 dneh; šifrirane varnostne kopije se prepišejo v rednem kroženju, najkasneje v 60 dneh, razen če zakon zahteva hrambo.</p>
        <h2>10. Revizija</h2>
        <p>Obdelovalec upravljavcu da na zahtevo vse informacije, potrebne za dokaz skladnosti, in omogoči preglede, vključno s pregledi, ki jih opravi upravljavec ali od njega pooblaščena oseba, po predhodnem dogovoru in brez nesorazmernih motenj.</p>
        <h2>11. Kontakt</h2>
        <p><a href="mailto:{{privacy}}">{{privacy}}</a></p>
        """;

    private const string SubprocessorsSl = """
        <p>Podizvajalci, ki obdelujejo podatke strank po pogodbi o obdelavi. Seznam se spreminja po postopku iz pogodbe (obvestilo najmanj 30 dni vnaprej).</p>
        <table><tr><th>Podizvajalec</th><th>Namen</th><th>Podatki</th><th>Lokacija</th></tr>
        <tr><td>Hetzner Online GmbH</td><td>Gostovanje strežnika in baze</td><td>Vsi podatki storitve</td><td>podatkovni center v Evropski uniji</td></tr>
        <tr><td>Microsoft Ireland Operations Ltd</td><td>Prijava (Entra ID) in branje imenika prek Microsoft Graph; to je vir, ki ga stranka sama poveže</td><td>Prijavni podatki, profili imenika (samo branje)</td><td>EU</td></tr>
        <tr><td>GitHub, Inc.</td><td>Hramba šifriranih varnostnih kopij (vsebina je šifrirana pred prenosom, GitHub nima ključa)</td><td>Šifrirane kopije baze</td><td>ZDA (EU–ZDA okvir za zasebnost podatkov / standardne pogodbene klavzule)</td></tr>
        <tr><td>Google Ireland Ltd (samo če stranka poveže Google Workspace)</td><td>Prijava in branje imenika prek Google API</td><td>Prijavni podatki, profili imenika</td><td>EU / ZDA</td></tr></table>
        """;

    // ------------------------------------------------------------------ English

    private const string TermsEn = """
        <p>The provider of SignetMail is {{operator}} (the "Provider"). Contact: <a href="mailto:{{contact}}">{{contact}}</a>. The service is for businesses and other organizations, not consumers.</p>
        <h2>1. Service</h2>
        <p>SignetMail is an online service for managing e-mail signatures. It reads user profiles from the customer's directory (Microsoft Entra ID / Microsoft 365, optionally Google Workspace), fills them into signature templates according to rules set by the customer, and delivers the signature to Outlook (add-in) or Gmail. It reads only directory profiles (name, e-mail address, job title, department, phone and similar). It does not read or store e-mail messages.</p>
        <h2>2. Registration and authority</h2>
        <p>The customer is the organization that registers. The person registering confirms they are authorized to do so and that these terms and the data processing agreement bind the organization. The first registered user becomes the Owner, who manages access. Directory access is granted through administrator consent in Microsoft 365, which the customer can revoke at any time in Microsoft Entra.</p>
        <h2>3. Trial, prices and payment</h2>
        <p>Each new customer receives a free trial (30 days, up to 50 active users). When the trial or license ends, changes in the portal are locked; already published signatures keep working. Prices and payment terms are agreed separately before the trial ends (offer or price list on the website); nothing is charged until then.</p>
        <h2>4. Acceptable use</h2>
        <p>The customer must not use the service for unlawful content, deception or harassment, must not impair the service, and must not try to access other customers' data. The customer is responsible for signature content (texts, links, banners).</p>
        <h2>5. Availability</h2>
        <p>The Provider performs the service with reasonable care and best efforts but does not guarantee uninterrupted operation unless agreed otherwise in a written offer. The service is designed so that already published signatures keep working during an outage.</p>
        <h2>6. Customer data</h2>
        <p>Customer data (templates, rules, campaigns, directory) remains the customer's property. The Provider uses it only to provide the service, under the <a href="/legal/dpa?lang=en">data processing agreement</a> and the <a href="/legal/privacy?lang=en">privacy notice</a>. On request the customer can obtain an export. After use ends, data is deleted as set out in the data processing agreement.</p>
        <h2>7. Liability</h2>
        <p>The Provider is liable for damage caused intentionally or by gross negligence. Otherwise liability is limited to the amount the customer paid in the 12 months before the event (for the free trial the service is provided "as is"). The Provider is not liable for indirect damage or lost profit to the extent permitted by law.</p>
        <h2>8. Termination</h2>
        <p>The customer may stop using the service and request deletion at any time. The Provider may suspend or end access on serious or repeated breach of these terms or non-payment, after notice, except where immediate action is needed for security.</p>
        <h2>9. Changes</h2>
        <p>The Provider may change these terms and will notify the customer's Owner by e-mail or in the portal at least 30 days before material changes take effect. If the customer disagrees, it may end use before then.</p>
        <h2>10. Governing law</h2>
        <p>Slovenian law applies. Disputes go to the competent court at the Provider's registered seat.</p>
        """;

    private const string PrivacyEn = """
        <p>The controller for portal users' data is {{operator}} (privacy contact: <a href="mailto:{{privacy}}">{{privacy}}</a>). For directory data the service processes on behalf of a customer, the Provider is a processor; the <a href="/legal/dpa?lang=en">data processing agreement</a> applies.</p>
        <h2>What we process</h2>
        <table><tr><th>Data</th><th>Purpose</th><th>Legal basis</th></tr>
        <tr><td>Portal users: name, UPN / e-mail address, user and directory (tenant) ID from Microsoft or Google sign-in, roles and change log</td><td>Sign-in, access rights, traceability</td><td>Contract, legitimate interest (security)</td></tr>
        <tr><td>Directory user profiles of the customer (name, e-mail, job title, department, company, location, phone, group membership)</td><td>Filling in signatures</td><td>Provider is processor; basis set by the customer</td></tr>
        <tr><td>Active-user counting (salted hash of the address and a day, no names)</td><td>Licensing</td><td>Contract</td></tr>
        <tr><td>Campaign statistics (insertions and clicks per day, no recipient data)</td><td>Showing campaign results</td><td>Contract</td></tr>
        <tr><td>Technical server logs (IP address, time, request address)</td><td>Security and troubleshooting</td><td>Legitimate interest</td></tr></table>
        <p>The service does not read e-mail and uses no tracking cookies or advertising tools. After sign-in the portal keeps the sign-in token in browser memory, which is necessary for it to work.</p>
        <h2>Recipients</h2>
        <p>Only the subprocessors on the <a href="/legal/subprocessors?lang=en">subprocessor list</a> receive data. We do not sell data or use it for advertising.</p>
        <h2>Retention</h2>
        <p>Customer data is kept while the customer uses the service; after that it is deleted within 30 days, and encrypted backups are overwritten in the regular rotation (at the latest within 60 days). The change log is kept while the customer uses the service. User-counting records are deleted after 60 days.</p>
        <h2>Transfers outside the EU</h2>
        <p>Data is processed in the European Union. Backups are encrypted before transfer with a key the subprocessor does not hold. Where the providers listed transfer data outside the EU, they rely on an adequacy decision (EU–US Data Privacy Framework) or standard contractual clauses.</p>
        <h2>Your rights</h2>
        <p>Individuals have the rights of access, rectification, erasure, restriction, objection and portability. If your data is in the directory of a company that uses SignetMail, contact that company first. You may complain to the Information Commissioner of Slovenia (www.ip-rs.si). Contact: <a href="mailto:{{privacy}}">{{privacy}}</a>.</p>
        """;

    private const string DpaEn = """
        <p>This agreement under Article 28 of the General Data Protection Regulation (GDPR) applies between the customer (controller) and the Provider {{operator}} (processor) from the customer's registration for as long as the service is used. It forms part of the <a href="/legal/terms?lang=en">terms of service</a>.</p>
        <h2>1. Subject matter and duration</h2>
        <p>The processor processes, for the controller, the personal data needed to provide SignetMail (managing and delivering e-mail signatures) for the duration of the service.</p>
        <h2>2. Nature of processing, data and individuals</h2>
        <p>Processing: reading, storing in memory and database, using to fill signature templates, passing to mail clients. Data: name, e-mail address (UPN), job title, department, company, location, phone, group membership. Individuals: the controller's employees and other directory users, and portal users.</p>
        <h2>3. Instructions</h2>
        <p>The processor processes data only on the controller's documented instructions; this agreement and the use of the service's functions are the instructions. It informs the controller if it believes an instruction infringes the law.</p>
        <h2>4. Confidentiality</h2>
        <p>Persons with access to the data are bound by confidentiality.</p>
        <h2>5. Security</h2>
        <p>The processor applies appropriate measures, including: encryption in transit (TLS); separation of customers' data at database level (every query is restricted to the customer); role-based access and a change log; read-only directory access; encrypted backups; no data about e-mail recipients; hashed user counting; regular updates and automated tests, including customer-isolation tests.</p>
        <h2>6. Subprocessors</h2>
        <p>The controller gives general authorization for the subprocessors on the <a href="/legal/subprocessors?lang=en">list</a>. The processor gives at least 30 days' notice of changes; the controller may object on reasonable grounds, otherwise it may terminate. The processor imposes the same data protection obligations on subprocessors.</p>
        <h2>7. Assistance</h2>
        <p>The processor assists the controller with data subject requests, impact assessments and consultation with the supervisory authority, as far as possible given the nature of the processing.</p>
        <h2>8. Personal data breaches</h2>
        <p>The processor notifies the controller of a personal data breach without undue delay, normally within 48 hours of becoming aware, and provides the information it has.</p>
        <h2>9. Termination</h2>
        <p>When the service ends, the processor returns data (export) on request and deletes it within 30 days; encrypted backups are overwritten in the regular rotation, at the latest within 60 days, unless the law requires retention.</p>
        <h2>10. Audit</h2>
        <p>The processor provides, on request, all information necessary to demonstrate compliance and allows audits, including by the controller or an auditor it appoints, by prior arrangement and without disproportionate disruption.</p>
        <h2>11. Contact</h2>
        <p><a href="mailto:{{privacy}}">{{privacy}}</a></p>
        """;

    private const string SubprocessorsEn = """
        <p>Subprocessors that process customer data under the data processing agreement. The list changes under the procedure in the agreement (at least 30 days' notice).</p>
        <table><tr><th>Subprocessor</th><th>Purpose</th><th>Data</th><th>Location</th></tr>
        <tr><td>Hetzner Online GmbH</td><td>Server and database hosting</td><td>All service data</td><td>data centre in the European Union</td></tr>
        <tr><td>Microsoft Ireland Operations Ltd</td><td>Sign-in (Entra ID) and directory reading via Microsoft Graph; the source the customer connects</td><td>Sign-in data, directory profiles (read-only)</td><td>EU</td></tr>
        <tr><td>GitHub, Inc.</td><td>Storing encrypted backups (content is encrypted before transfer; GitHub has no key)</td><td>Encrypted database copies</td><td>USA (EU–US Data Privacy Framework / standard contractual clauses)</td></tr>
        <tr><td>Google Ireland Ltd (only if the customer connects Google Workspace)</td><td>Sign-in and directory reading via Google APIs</td><td>Sign-in data, directory profiles</td><td>EU / USA</td></tr></table>
        """;
}
