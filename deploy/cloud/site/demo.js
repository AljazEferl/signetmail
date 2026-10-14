// Živi prikaz v vrhu strani: sprememba naziva v imeniku preoblikuje podpis. Brez knjižnic, brez omrežja.
(function () {
  var root = document.getElementById("demo");
  if (!root) return;
  var en = /^en/i.test(document.documentElement.lang || "");
  var titles = en ? ["Head of Sales", "Sales Director", "Board member"] : ["Vodja prodaje", "Direktorica prodaje", "Članica uprave"];
  var chips = Array.prototype.slice.call(root.querySelectorAll(".chip"));
  var dirTitle = document.getElementById("demo-title");
  var sigTitle = document.getElementById("demo-role-t");
  var role = document.getElementById("demo-role");
  var sig = document.getElementById("demo-sig");
  var current = 0, timer = null, busy = null;
  var calm = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  chips.forEach(function (c, i) { c.textContent = titles[i]; });
  dirTitle.textContent = titles[0];
  sigTitle.textContent = titles[0];

  function show(i, replay) {
    current = i;
    chips.forEach(function (c, k) { c.setAttribute("aria-pressed", String(k === i)); });
    dirTitle.textContent = titles[i];
    // Podpis se posodobi z rahlo zamudo, kot pri pravi sinhronizaciji.
    clearTimeout(busy);
    sig.classList.remove("restamp");
    role.classList.remove("flash");
    busy = setTimeout(function () {
      sigTitle.textContent = titles[i];
      void sig.offsetWidth;
      if (replay) { sig.classList.add("restamp"); role.classList.add("flash"); }
    }, calm ? 0 : 450);
  }

  chips.forEach(function (c, i) {
    c.addEventListener("click", function () { stop(); show(i, true); });
  });
  function stop() { if (timer) { clearInterval(timer); timer = null; } }
  if (!calm) {
    timer = setInterval(function () { show((current + 1) % titles.length, true); }, 4200);
    root.addEventListener("pointerenter", stop);
    root.addEventListener("focusin", stop);
  }
})();
