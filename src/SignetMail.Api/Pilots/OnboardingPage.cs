using System.Net;
using System.Text;
using SignetMail.Api.Data;

namespace SignetMail.Api.Pilots;

/// <summary>
/// Besedilo strani za uvajanje. Vsi koraki so izpisani z vrednostmi te stranke (poddomena, preusmeritve,
/// odtis certifikata), da skrbniku ni treba ničesar sestavljati sam. Oblika sledi pravnim stranem.
/// </summary>
public static class OnboardingPage
{
    public static string Render(PilotRequest request, string lang, SignetMailOptions options, string? thumbprint)
    {
        var en = lang == "en";
        string E(string? v) => WebUtility.HtmlEncode(v ?? "");
        var host = E(request.Host);
        var days = options.Pilots.Days;

        var redirects = new StringBuilder();
        foreach (var uri in new[]
        {
            $"https://{request.Host}/portal/",
            $"brk-multihub://{request.Host}",
            $"brk-9199bf20-a13f-4107-85dc-02114787ef48://{request.Host}",
        })
        {
            redirects.Append("<li><code>").Append(E(uri)).Append("</code></li>");
        }

        var certStep = thumbprint is null
            ? (en
                ? "<p class=\"wait\">The certificate appears here once we have reviewed your application. We will let you know; you can also reload this page later.</p>"
                : "<p class=\"wait\">Certifikat se tu pojavi, ko pregledamo vašo prijavo. Sporočimo vam; stran lahko tudi pozneje osvežite.</p>")
            : (en
                ? $"<p><a class=\"btn\" href=\"/api/public/pilot-request/{E(request.Token)}/cert\">Download certificate (.cer)</a></p><p class=\"hint\">Thumbprint (SHA-1): <code>{E(thumbprint)}</code></p>"
                : $"<p><a class=\"btn\" href=\"/api/public/pilot-request/{E(request.Token)}/cert\">Prenesi certifikat (.cer)</a></p><p class=\"hint\">Odtis (SHA-1): <code>{E(thumbprint)}</code></p>");

        string steps = en ? $"""
            <ol class="steps">
              <li>
                <h2>Register an application in your tenant</h2>
                <p>Entra ID → App registrations → <b>New registration</b>. Name it SignetMail, leave the defaults, and register.
                   The credential stays in your tenant: you can revoke it at any time, without us.</p>
              </li>
              <li>
                <h2>Upload our certificate</h2>
                <p>Certificates &amp; secrets → Certificates → Upload certificate. We hold the private key on our server;
                   this file is the public half.</p>
                {certStep}
              </li>
              <li>
                <h2>Add three redirect URIs</h2>
                <p>Authentication → Add a platform → <b>Single-page application</b>. Add all three, exactly as written
                   (the last two are how Outlook opens the add-in):</p>
                <ul class="uris">{redirects}</ul>
              </li>
              <li>
                <h2>Expose the API</h2>
                <p>Expose an API → set the Application ID URI to <code>api://&lt;application-id&gt;</code> and add a scope
                   named <code>access_as_user</code>. In Manifest, set <code>"requestedAccessTokenVersion": 2</code>.</p>
              </li>
              <li>
                <h2>Allow reading the directory</h2>
                <p>API permissions → Microsoft Graph → <b>Application permissions</b>:
                   <code>User.Read.All</code>, <code>Group.Read.All</code>, <code>GroupMember.Read.All</code> → Grant admin consent.
                   All three are read-only: names, job titles, phone numbers and group membership. Nothing is written back to your directory.</p>
              </li>
              <li>
                <h2>Tell us the two identifiers</h2>
                <p>They are on the application's Overview page.</p>
                <form id="ids">
                  <label>Directory (tenant) ID<input name="tenantId" value="{E(request.EntraTenantId)}" placeholder="00000000-0000-0000-0000-000000000000" required></label>
                  <label>Application (client) ID<input name="clientId" value="{E(request.EntraClientId)}" placeholder="00000000-0000-0000-0000-000000000000" required></label>
                  <button type="submit">Save</button>
                  <span id="saved" role="status"></span>
                </form>
              </li>
            </ol>
            """ : $"""
            <ol class="steps">
              <li>
                <h2>Registrirajte aplikacijo v svojem najemniku</h2>
                <p>Entra ID → App registrations → <b>New registration</b>. Poimenujte jo SignetMail, pustite privzeto in registrirajte.
                   Poverilnica ostane pri vas: dostop lahko kadar koli prekličete, brez nas.</p>
              </li>
              <li>
                <h2>Naložite naš certifikat</h2>
                <p>Certificates &amp; secrets → Certificates → Upload certificate. Zasebni ključ hranimo na svojem strežniku,
                   ta datoteka je njegov javni del.</p>
                {certStep}
              </li>
              <li>
                <h2>Dodajte tri preusmeritve</h2>
                <p>Authentication → Add a platform → <b>Single-page application</b>. Dodajte vse tri, natanko tako, kot so zapisane
                   (zadnji dve sta način, kako dodatek odpre Outlook):</p>
                <ul class="uris">{redirects}</ul>
              </li>
              <li>
                <h2>Izpostavite API</h2>
                <p>Expose an API → Application ID URI nastavite na <code>api://&lt;id-aplikacije&gt;</code> in dodajte obseg
                   <code>access_as_user</code>. V Manifest nastavite <code>"requestedAccessTokenVersion": 2</code>.</p>
              </li>
              <li>
                <h2>Dovolite branje imenika</h2>
                <p>API permissions → Microsoft Graph → <b>Application permissions</b>:
                   <code>User.Read.All</code>, <code>Group.Read.All</code>, <code>GroupMember.Read.All</code> → Grant admin consent.
                   Vse tri so samo za branje: imena, nazivi, telefonske številke in članstvo v skupinah. V vaš imenik ne pišemo ničesar.</p>
              </li>
              <li>
                <h2>Sporočite nam oba identifikatorja</h2>
                <p>Najdete ju na strani Overview te aplikacije.</p>
                <form id="ids">
                  <label>Directory (tenant) ID<input name="tenantId" value="{E(request.EntraTenantId)}" placeholder="00000000-0000-0000-0000-000000000000" required></label>
                  <label>Application (client) ID<input name="clientId" value="{E(request.EntraClientId)}" placeholder="00000000-0000-0000-0000-000000000000" required></label>
                  <button type="submit">Shrani</button>
                  <span id="saved" role="status"></span>
                </form>
              </li>
            </ol>
            """;


        var googleSteps = $$"""
            <ol class="steps">
              <li>
                <h2>Create a service account</h2>
                <p>In Google Cloud, create a project (or use an existing one), enable the <b>Admin SDK API</b> and the
                   <b>Gmail API</b>, then create a service account and a JSON key for it. The key stays in your hands:
                   send it to us over a channel we agree on, never through this page.</p>
              </li>
              <li>
                <h2>Authorize it in your Admin console</h2>
                <p>admin.google.com → Security → Access and data control → API controls → <b>Domain-wide delegation</b> →
                   Add new. Paste the service account's Client ID and these four scopes:</p>
                <ul class="uris">
                  <li><code>https://www.googleapis.com/auth/admin.directory.user.readonly</code></li>
                  <li><code>https://www.googleapis.com/auth/admin.directory.group.readonly</code></li>
                  <li><code>https://www.googleapis.com/auth/admin.directory.group.member.readonly</code></li>
                  <li><code>https://www.googleapis.com/auth/gmail.settings.basic</code></li>
                </ul>
                <p>The first three are read-only. <code>gmail.settings.basic</code> writes the signature into Gmail settings;
                   it does not allow reading mail.</p>
              </li>
              <li>
                <h2>Create an OAuth client for sign-in</h2>
                <p>Google Cloud → APIs &amp; Services → Credentials → Create credentials → <b>OAuth client ID</b> → Web application.
                   Under Authorized JavaScript origins add:</p>
                <ul class="uris"><li><code>https://{{host}}</code></li></ul>
                <p>This is what lets your people sign in to the portal with their Google account.</p>
              </li>
              <li>
                <h2>Tell us two things</h2>
                <p>The e-mail of a super admin whose directory the service account reads, and the OAuth client ID from the previous step.</p>
                <form id="ids">
                  <label>Super admin e-mail<input name="adminEmail" value="{{E(request.GoogleAdminEmail)}}" placeholder="admin@{{E(request.Domain)}}" required></label>
                  <label>OAuth client ID<input name="clientId" value="{{E(request.GoogleClientId)}}" placeholder="…apps.googleusercontent.com" required></label>
                  <button type="submit">Save</button>
                  <span id="saved" role="status"></span>
                </form>
              </li>
            </ol>
            """;

        var googleStepsSl = $$"""
            <ol class="steps">
              <li>
                <h2>Ustvarite servisni račun</h2>
                <p>V Google Cloud naredite projekt (ali uporabite obstoječega), vklopite <b>Admin SDK API</b> in
                   <b>Gmail API</b>, nato ustvarite servisni račun in zanj ključ JSON. Ključ ostane pri vas:
                   pošljite nam ga po dogovorjeni poti, nikoli prek te strani.</p>
              </li>
              <li>
                <h2>Pooblastite ga v svoji skrbniški konzoli</h2>
                <p>admin.google.com → Varnost → Nadzor dostopa in podatkov → Nadzor API → <b>Pooblastilo za celotno domeno</b> →
                   Dodaj novo. Prilepite Client ID servisnega računa in te štiri obsege:</p>
                <ul class="uris">
                  <li><code>https://www.googleapis.com/auth/admin.directory.user.readonly</code></li>
                  <li><code>https://www.googleapis.com/auth/admin.directory.group.readonly</code></li>
                  <li><code>https://www.googleapis.com/auth/admin.directory.group.member.readonly</code></li>
                  <li><code>https://www.googleapis.com/auth/gmail.settings.basic</code></li>
                </ul>
                <p>Prvi trije so samo za branje. <code>gmail.settings.basic</code> zapiše podpis v nastavitve Gmaila;
                   branja pošte ne dovoli.</p>
              </li>
              <li>
                <h2>Ustvarite odjemalca OAuth za prijavo</h2>
                <p>Google Cloud → API-ji in storitve → Poverilnice → Ustvari poverilnice → <b>ID odjemalca OAuth</b> → Spletna aplikacija.
                   Pod Authorized JavaScript origins dodajte:</p>
                <ul class="uris"><li><code>https://{{host}}</code></li></ul>
                <p>To omogoči vašim ljudem prijavo v portal z Google računom.</p>
              </li>
              <li>
                <h2>Sporočite nam dvoje</h2>
                <p>E-naslov super skrbnika, v imenu katerega servisni račun bere imenik, in ID odjemalca OAuth iz prejšnjega koraka.</p>
                <form id="ids">
                  <label>E-naslov super skrbnika<input name="adminEmail" value="{{E(request.GoogleAdminEmail)}}" placeholder="admin@{{E(request.Domain)}}" required></label>
                  <label>ID odjemalca OAuth<input name="clientId" value="{{E(request.GoogleClientId)}}" placeholder="…apps.googleusercontent.com" required></label>
                  <button type="submit">Shrani</button>
                  <span id="saved" role="status"></span>
                </form>
              </li>
            </ol>
            """;

        // Pri Google Workspace so koraki drugi: servisni račun, pooblastilo za celotno domeno in odjemalec OAuth.
        if (request.Platform == "google") steps = en ? googleSteps : googleStepsSl;

        var title = en ? "Setting up your trial" : "Postavitev vašega preizkusa";
        var intro = en
            ? $"<p class=\"lead\">{E(request.Company)} gets its own instance at <b>{host}</b> — its own container, its own database, its own certificate. It runs for {days} days and is then deleted in full.</p>"
            : $"<p class=\"lead\">{E(request.Company)} dobi svojo instanco na naslovu <b>{host}</b> — svoj vsebnik, svojo bazo, svoj certifikat. Teče {days} dni in se nato v celoti izbriše.</p>";

        var checkLabel = en ? "Check connection" : "Preveri povezavo";
        var other = en ? "sl" : "en";
        var otherName = en ? "Slovenščina" : "English";

        return Template
            .Replace("@@lang@@", lang, StringComparison.Ordinal)
            .Replace("@@title@@", E(title), StringComparison.Ordinal)
            .Replace("@@intro@@", intro, StringComparison.Ordinal)
            .Replace("@@steps@@", steps, StringComparison.Ordinal)
            .Replace("@@check@@", E(checkLabel), StringComparison.Ordinal)
            .Replace("@@token@@", E(request.Token), StringComparison.Ordinal)
            .Replace("@@host@@", host, StringComparison.Ordinal)
            .Replace("@@other@@", other, StringComparison.Ordinal)
            .Replace("@@otherName@@", otherName, StringComparison.Ordinal)
            .Replace("@@contact@@", E(options.Legal.ContactEmail), StringComparison.Ordinal)
            .Replace("@@en@@", en ? "1" : "0", StringComparison.Ordinal)
            .Replace("@@endpoint@@", request.Platform == "google" ? "google" : "entra", StringComparison.Ordinal);
    }

    private const string Template = """
        <!doctype html>
        <html lang="@@lang@@">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="robots" content="noindex, nofollow">
        <title>@@title@@ · SignetMail</title>
        <style>
          :root { --ink: #16191d; --muted: #5b6168; --line: #e3e5e8; --accent: #b4232c; --bg: #f3f2ef; }
          * { box-sizing: border-box; }
          body { margin: 0; background: var(--bg); color: var(--ink); font: 16px/1.6 system-ui, -apple-system, "Segoe UI", sans-serif; }
          main { max-width: 46rem; margin: 0 auto; padding: 2.5rem 1rem 4rem; }
          h1 { font-size: 1.9rem; line-height: 1.2; margin: 0 0 .75rem; }
          h2 { font-size: 1.05rem; margin: 0 0 .35rem; }
          .lead { color: var(--muted); margin: 0 0 2rem; }
          .steps { list-style: none; counter-reset: s; padding: 0; margin: 0; }
          .steps > li { counter-increment: s; position: relative; padding: 1.25rem 0 1.25rem 3rem; border-top: 1px solid var(--line); }
          .steps > li::before { content: counter(s); position: absolute; left: 0; top: 1.3rem; width: 1.9rem; height: 1.9rem;
            border-radius: 50%; background: var(--ink); color: #fff; display: grid; place-items: center; font-size: .9rem; }
          p { margin: .4rem 0; }
          code { background: #fff; border: 1px solid var(--line); border-radius: 4px; padding: .1rem .35rem; font-size: .9em; word-break: break-all; }
          .uris { list-style: none; padding: 0; margin: .5rem 0; }
          .uris li { margin: .3rem 0; }
          .hint { color: var(--muted); font-size: .9rem; }
          .wait { color: var(--muted); }
          .btn { display: inline-block; background: var(--ink); color: #fff; text-decoration: none; padding: .5rem .9rem; border-radius: 6px; }
          form { display: grid; gap: .6rem; margin-top: .8rem; }
          label { display: grid; gap: .25rem; font-size: .9rem; color: var(--muted); }
          input { font: inherit; padding: .5rem .6rem; border: 1px solid var(--line); border-radius: 6px; background: #fff; color: var(--ink); }
          button { font: inherit; justify-self: start; background: var(--accent); color: #fff; border: 0; padding: .5rem 1rem; border-radius: 6px; cursor: pointer; }
          #saved, #state { font-size: .9rem; color: var(--muted); }
          .status { border-top: 1px solid var(--line); padding-top: 1.25rem; margin-top: 1.25rem; }
          footer { color: var(--muted); font-size: .85rem; border-top: 1px solid var(--line); margin-top: 2rem; padding-top: 1rem; }
          a { color: var(--accent); }
          @media (prefers-color-scheme: dark) {
            :root { --ink: #ecedef; --muted: #a2a8b0; --line: #2b2f35; --bg: #15181c; }
            code, input { background: #1d2126; }
            .steps > li::before { background: var(--accent); }
            .btn { background: var(--accent); }
          }
        </style>
        </head>
        <body>
        <main>
          <h1>@@title@@</h1>
          @@intro@@
          @@steps@@
          <div class="status">
            <button type="button" id="check">@@check@@</button>
            <p id="state"></p>
          </div>
          <footer>
            <a href="/legal/terms?lang=@@lang@@">Pogoji</a> · <a href="/legal/dpa?lang=@@lang@@">DPA</a> ·
            <a href="/legal/privacy?lang=@@lang@@">Zasebnost</a> · <a href="?lang=@@other@@">@@otherName@@</a> ·
            <a href="mailto:@@contact@@">@@contact@@</a>
          </footer>
        </main>
        <script>
        (function () {
          var en = @@en@@, token = "@@token@@", host = "@@host@@";
          var T = en
            ? { saved: "Saved.", failed: "Could not save: ", waiting: "Your instance is not running yet. We start it once the identifiers are in and we have reviewed the application; we will write to you at the address from the form.",
                starting: "The instance is running but cannot read your directory yet. The usual cause is missing admin consent (step 5).",
                ok: "Everything works. Sign in at ", error: "The instance answered with an error. Write to us and we will look at it." }
            : { saved: "Shranjeno.", failed: "Shranjevanje ni uspelo: ", waiting: "Vaša instanca še ne teče. Zaženemo jo, ko so podatki vpisani in ko prijavo pregledamo; pišemo vam na naslov iz obrazca.",
                starting: "Instanca teče, a vašega imenika še ne more prebrati. Navadno manjka admin consent (korak 5).",
                ok: "Vse deluje. Prijavite se na ", error: "Instanca je odgovorila z napako. Pišite nam in pogledamo." };

          var form = document.getElementById("ids");
          form.addEventListener("submit", function (e) {
            e.preventDefault();
            var out = document.getElementById("saved");
            out.textContent = "…";
            fetch("/api/public/pilot-request/" + token + "/@@endpoint@@", {
              method: "POST", headers: { "Content-Type": "application/json" },
              body: JSON.stringify(form.tenantId
                ? { tenantId: form.tenantId.value.trim(), clientId: form.clientId.value.trim() }
                : { adminEmail: form.adminEmail.value.trim(), clientId: form.clientId.value.trim() })
            }).then(function (r) {
              out.textContent = r.ok ? T.saved : T.failed + r.status;
            }).catch(function (err) { out.textContent = T.failed + err; });
          });

          document.getElementById("check").addEventListener("click", function () {
            var out = document.getElementById("state");
            out.textContent = "…";
            fetch("/api/public/pilot-request/" + token + "/status").then(function (r) { return r.json(); }).then(function (s) {
              if (s.instance === "ok") { out.innerHTML = T.ok + '<a href="https://' + host + '/portal/">' + host + '</a>'; }
              else if (s.instance === "starting") { out.textContent = T.starting; }
              else if (s.instance === "error") { out.textContent = T.error; }
              else { out.textContent = T.waiting; }
            }).catch(function () { out.textContent = T.waiting; });
          });
        })();
        </script>
        </body>
        </html>
        """;
}
