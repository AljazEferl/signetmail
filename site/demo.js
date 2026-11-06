// Živi prikazi na pristajalni strani. Brez knjižnic in brez omrežja; vstavljeno v stran ob gradnji.
(function () {
  var en = /^en/i.test(document.documentElement.lang || "");
  var calm = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  // ---------- 1. Vrh strani: imenik posodobi podpis v treh odjemalcih ----------
  (function () {
    var root = document.getElementById("stage");
    if (!root) return;
    var tpl = document.getElementById("sig-tpl");
    var clients = Array.prototype.slice.call(root.querySelectorAll(".client"));
    clients.forEach(function (c) { c.querySelector(".sg").appendChild(tpl.content.cloneNode(true)); });
    var f = { name: document.getElementById("f-name"), title: document.getElementById("f-title"), phone: document.getElementById("f-phone") };
    var ban = document.getElementById("f-ban");
    var last = {}, timers = [];

    function render(animate) {
      var v = { name: f.name.value.trim() || " ", title: f.title.value.trim() || " ", phone: f.phone.value.trim() };
      timers.forEach(clearTimeout); timers = [];
      clients.forEach(function (c, i) {
        timers.push(setTimeout(function () {
          ["name", "title", "phone"].forEach(function (k) {
            var el = c.querySelector('[data-f="' + k + '"]');
            var changed = el.textContent !== v[k];
            el.textContent = v[k];
            el.classList.toggle("chg", changed);
          });
          c.querySelector(".ph").hidden = !v.phone;
          c.querySelector(".bn").hidden = !ban.checked;
          if (animate) {
            c.classList.remove("sweep", "on"); void c.offsetWidth; c.classList.add("sweep", "on");
            timers.push(setTimeout(function () { c.classList.remove("on"); }, 1800));
          }
        }, animate && !calm ? 260 + i * 220 : 0));
      });
    }
    render(false);

    // Zavihki (samo na telefonu vidni): en odjemalec naenkrat
    var tabs = Array.prototype.slice.call(root.querySelectorAll(".ctabs button"));
    function pick(i) {
      tabs.forEach(function (t, k) { t.setAttribute("aria-selected", String(k === i)); });
      clients.forEach(function (c, k) { c.classList.toggle("cur", k === i); });
    }
    tabs.forEach(function (t, i) { t.addEventListener("click", function () { pick(i); }); });
    pick(0);

    var deb = null;
    function changed() { clearTimeout(deb); deb = setTimeout(function () { render(true); }, 350); }
    [f.name, f.title, f.phone].forEach(function (i) { i.addEventListener("input", changed); });
    ban.addEventListener("change", function () { render(true); });

    // Samodejni prikaz: ob nalaganju se naziv sam prepiše, dokler obiskovalec ne poseže.
    if (calm) return;
    var touched = false;
    root.addEventListener("pointerdown", function () { touched = true; });
    root.addEventListener("focusin", function () { touched = true; });
    var seq = en ? ["Sales Director", "Board Member", "Head of Sales"] : ["Direktorica prodaje", "Članica uprave", "Vodja prodaje"];
    var step = 0;
    function typeTo(text, done) {
      var cur = f.title.value;
      (function erase() {
        if (touched) return;
        if (cur.length) { cur = cur.slice(0, -1); f.title.value = cur; setTimeout(erase, 28); return; }
        var k = 0;
        (function type() {
          if (touched) return;
          if (k <= text.length) { f.title.value = text.slice(0, k++); setTimeout(type, 55); return; }
          render(true); done();
        })();
      })();
    }
    function loop() { if (touched) return; typeTo(seq[step % seq.length], function () { step++; setTimeout(loop, 4200); }); }
    setTimeout(loop, 1800);
  })();

  // ---------- 2. Ena sprememba, vsi podpisi ----------
  (function () {
    var root = document.getElementById("fleet");
    if (!root) return;
    var T = en ? {
      m0: "Today: by hand", m1: "With SignetMail", c: ["The office moved", "Trade-fair banner, sales only", "New brand colour"], reset: "Reset",
      addr: ["Vzorčna ulica 12, Maribor", "Primerna cesta 20, Ljubljana"], ban: "Trade fair, 12–14 Nov", stale: "outdated", co: "Example Ltd.",
      idle: "Pick a change above.", modes: "Mode", changes: "Change",
      si: "Updated in {t} s: {n} {pod}. Nobody had to do anything.",
      hand: "{k} of {n} fixed so far. {m} stay out of date until people fix them by hand.",
      people: [["Ana Novak", "Head of Sales", 1], ["Marko Kranjc", "Account Manager", 1], ["Tina Horvat", "Accountant", 0], ["Luka Zupan", "Developer", 0], ["Maja Potočnik", "HR Lead", 0], ["Jure Kovač", "Sales Advisor", 1], ["Eva Bizjak", "Marketing Manager", 0], ["Nejc Vidmar", "Systems Engineer", 0], ["Sara Krajnc", "Legal Counsel", 0], ["Žiga Mlakar", "Logistics Lead", 0], ["Katja Oblak", "Sales Advisor", 1], ["Peter Golob", "Managing Director", 0]]
    } : {
      m0: "Danes: ročno", m1: "S SignetMail", c: ["Pisarna se je preselila", "Pasica za sejem, samo prodaja", "Nova barva znamke"], reset: "Ponastavi",
      addr: ["Vzorčna ulica 12, Maribor", "Primerna cesta 20, Ljubljana"], ban: "Sejem, 12.–14. nov", stale: "zastarelo", co: "Primer d.o.o.",
      idle: "Izberite spremembo zgoraj.", modes: "Način", changes: "Sprememba",
      si: "Posodobljeno v {t} s: {n} {pod}. Zaposleni niso naredili ničesar.",
      hand: "Do zdaj je popravljenih {k} od {n}. {m} jih ostaja zastarelih, dokler jih zaposleni ne popravijo sami.",
      people: [["Ana Novak", "Vodja prodaje", 1], ["Marko Kranjc", "Komercialist", 1], ["Tina Horvat", "Računovodja", 0], ["Luka Zupan", "Razvijalec", 0], ["Maja Potočnik", "Vodja kadrov", 0], ["Jure Kovač", "Prodajni svetovalec", 1], ["Eva Bizjak", "Vodja marketinga", 0], ["Nejc Vidmar", "Sistemski inženir", 0], ["Sara Krajnc", "Pravna svetovalka", 0], ["Žiga Mlakar", "Vodja logistike", 0], ["Katja Oblak", "Prodajna svetovalka", 1], ["Peter Golob", "Direktor", 0]]
    };
    var SEAL = '<svg viewBox="0 0 64 64" aria-hidden="true"><circle class="seal-bg" cx="32" cy="32" r="30"/><circle cx="32" cy="32" r="25" fill="none" stroke="#fff" stroke-width="1.6" stroke-dasharray="2.4 2.6" opacity=".85"/><path d="M40.5 23.5c-1.6-2.6-4.6-4-8.4-4-5 0-8.2 2.5-8.2 6.2 0 3.5 2.6 5.1 7.4 6.4 3.9 1.1 5.4 1.8 5.4 3.4 0 1.7-1.9 2.8-4.6 2.8-3 0-5.3-1.2-6.8-3.4" fill="none" stroke="#fff" stroke-width="3.4" stroke-linecap="round"/></svg>';
    var fixedByHand = [0, 5, 8]; // kdo bi si "v praksi" sam popravil podpis
    var state = [false, false, false]; // 0 pisarna, 1 pasica, 2 barva
    var mode = 1;
    var P = T.people;

    root.innerHTML = "";
    var ctl = document.createElement("div"); ctl.className = "fleet-ctl"; ctl.setAttribute("role", "group"); ctl.setAttribute("aria-label", T.changes);
    var tgs = T.c.map(function (label, k) {
      var b = document.createElement("button"); b.type = "button"; b.className = "tg"; b.textContent = label; b.setAttribute("aria-pressed", "false");
      b.addEventListener("click", function () { state[k] = !state[k]; b.setAttribute("aria-pressed", String(state[k])); update(k); });
      ctl.appendChild(b); return b;
    });
    var rs = document.createElement("button"); rs.type = "button"; rs.className = "rs"; rs.textContent = T.reset;
    rs.addEventListener("click", function () { state = [false, false, false]; tgs.forEach(function (b) { b.setAttribute("aria-pressed", "false"); }); update(-1); });
    ctl.appendChild(rs);
    var modes = document.createElement("div"); modes.className = "modes"; modes.setAttribute("role", "group"); modes.setAttribute("aria-label", T.modes);
    var mb = [T.m0, T.m1].map(function (label, m) {
      var b = document.createElement("button"); b.type = "button"; b.textContent = label; b.setAttribute("aria-pressed", String(m === mode));
      b.addEventListener("click", function () { mode = m; mb.forEach(function (x, k) { x.setAttribute("aria-pressed", String(k === m)); }); update(-2); });
      modes.appendChild(b); return b;
    });
    ctl.appendChild(modes);
    var grid = document.createElement("div"); grid.className = "fleet-grid";
    var status = document.createElement("p"); status.className = "fleet-status"; status.setAttribute("aria-live", "polite"); status.textContent = T.idle;
    root.appendChild(ctl); root.appendChild(grid); root.appendChild(status);

    var cards = P.map(function (p) {
      var d = document.createElement("div"); d.className = "fc";
      d.innerHTML = SEAL + '<div><b></b><br><span class="t"></span><span class="a"></span><span class="ban" hidden></span></div><span class="flag"></span>';
      d.querySelector(".flag").textContent = T.stale; d.querySelector("b").textContent = p[0];
      grid.appendChild(d); return d;
    });

    // Ali je podpis osebe i po izbrani spremembi k že "osvežen"?
    function affects(k, i) { return k === 1 ? P[i][2] === 1 : true; }
    function fresh(i) { return mode === 1 || fixedByHand.indexOf(i) >= 0; }
    function paint(i) {
      var d = cards[i], f = fresh(i);
      var addr = f && state[0] ? 1 : 0, ban = f && state[1] && P[i][2] === 1, brand = f && state[2];
      d.querySelector(".t").textContent = P[i][1] + " · " + T.co;
      d.querySelector(".a").textContent = T.addr[addr];
      var b = d.querySelector(".ban"); b.hidden = !ban; b.textContent = T.ban;
      d.style.setProperty("--fc", brand ? "#0f766e" : "#b02a37");
      var stale = !f && state.some(function (on, k) { return on && affects(k, i); });
      d.classList.toggle("stale", stale);
    }
    function pulse(i, delay) {
      var d = cards[i]; d.classList.remove("pulse");
      setTimeout(function () { void d.offsetWidth; d.classList.add("pulse"); }, delay);
    }
    function update(k) {
      var any = state.some(Boolean);
      var affected = [];
      for (var i = 0; i < P.length; i++) { if (k >= 0 && affects(k, i)) affected.push(i); else if (k === -2) affected.push(i); }
      var waveBase = calm ? 0 : 55;
      P.forEach(function (_, i) {
        var idx = affected.indexOf(i);
        if (idx < 0 || !any && k !== -2) { paint(i); return; }
        if (fresh(i)) { setTimeout(function () { paint(i); }, idx * waveBase); if (!calm) pulse(i, idx * waveBase); else cards[i].classList.add("pulse"); }
        else { setTimeout(function () { paint(i); }, mode === 1 ? 0 : 250); }
      });
      if (!any) { P.forEach(function (_, i) { paint(i); cards[i].classList.remove("pulse"); }); status.className = "fleet-status"; status.textContent = T.idle; return; }
      var n = k >= 0 ? affected.length : P.length;
      if (mode === 1) {
        var t = ((Math.max(n - 1, 0) * 55 + 550) / 1000).toFixed(1); if (en) { /* decimalna pika */ } else { t = t.replace(".", ","); }
        status.className = "fleet-status ok"; var pod = en ? "signatures" : (n === 1 ? "podpis" : n === 2 ? "podpisa" : n <= 4 ? "podpisi" : "podpisov");
        status.textContent = T.si.replace("{n}", String(n)).replace("{pod}", pod).replace("{t}", t);
      } else {
        var affectedAll = P.map(function (_, i) { return i; }).filter(function (i) { return state.some(function (on, kk) { return on && affects(kk, i); }); });
        var kfix = affectedAll.filter(fresh).length;
        status.className = "fleet-status warn"; status.textContent = T.hand.replace("{k}", String(kfix)).replace("{n}", String(affectedAll.length)).replace("{m}", String(affectedAll.length - kfix));
      }
    }
    P.forEach(function (_, i) { paint(i); });
  })();

  // ---------- 3. Pregled portala: zavihki zamenjajo posnetek in podnapis ----------
  (function () {
    var root = document.getElementById("shots");
    if (!root) return;
    var tabs = Array.prototype.slice.call(root.querySelectorAll("[role=tab]"));
    var figs = Array.prototype.slice.call(root.querySelectorAll("figure"));
    var caps = Array.prototype.slice.call(root.querySelectorAll(".shot-cap"));
    function select(i, focus) {
      tabs.forEach(function (t, k) { t.setAttribute("aria-selected", String(k === i)); t.tabIndex = k === i ? 0 : -1; if (k === i && focus) t.focus(); });
      figs.forEach(function (f, k) { f.hidden = k !== i; });
      caps.forEach(function (c, k) { c.hidden = k !== i; });
    }
    tabs.forEach(function (t, i) {
      t.tabIndex = i === 0 ? 0 : -1;
      t.addEventListener("click", function () { select(i, false); });
      t.addEventListener("keydown", function (e) {
        if (e.key === "ArrowRight") { e.preventDefault(); select((i + 1) % tabs.length, true); }
        if (e.key === "ArrowLeft") { e.preventDefault(); select((i + tabs.length - 1) % tabs.length, true); }
      });
    });
  })();
})();
