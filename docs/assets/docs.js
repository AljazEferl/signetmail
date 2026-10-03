(function () {
  "use strict";
  var btn = document.querySelector(".menu-btn");
  var side = document.getElementById("side");
  if (btn && side) {
    btn.addEventListener("click", function () {
      var open = side.classList.toggle("open");
      btn.setAttribute("aria-expanded", open ? "true" : "false");
    });
  }

  var input = document.getElementById("q");
  var box = document.getElementById("results");
  if (!input || !box) return;
  var index = null;
  var loading = null;

  function load() {
    if (index) return Promise.resolve(index);
    if (!loading) {
      loading = fetch("assets/search-index.json")
        .then(function (r) { return r.json(); })
        .then(function (data) { index = data; return data; })
        .catch(function () { index = []; return index; });
    }
    return loading;
  }

  function snippet(text, terms) {
    var lower = text.toLowerCase();
    var pos = -1;
    for (var i = 0; i < terms.length && pos < 0; i++) pos = lower.indexOf(terms[i]);
    if (pos < 0) return text.slice(0, 120);
    var start = Math.max(0, pos - 50);
    return (start > 0 ? "…" : "") + text.slice(start, start + 140) + "…";
  }

  function render(query) {
    var terms = query.toLowerCase().split(/\s+/).filter(Boolean);
    box.textContent = "";
    if (!terms.length) { box.hidden = true; return; }
    var hits = [];
    index.forEach(function (p) {
      var title = p.title.toLowerCase();
      var text = p.text.toLowerCase();
      var score = 0;
      var ok = terms.every(function (t) {
        var inTitle = title.indexOf(t) >= 0;
        var inText = text.indexOf(t) >= 0;
        if (inTitle) score += 10;
        if (inText) score += 1;
        return inTitle || inText;
      });
      if (!ok) return;
      var target = p.page;
      p.sections.forEach(function (s) {
        if (terms.every(function (t) { return s.title.toLowerCase().indexOf(t) >= 0; })) { target = p.page + "#" + s.id; score += 5; }
      });
      hits.push({ p: p, target: target, score: score });
    });
    hits.sort(function (a, b) { return b.score - a.score; });
    if (!hits.length) {
      var none = document.createElement("div");
      none.className = "none";
      none.textContent = "No results.";
      box.appendChild(none);
    }
    hits.slice(0, 8).forEach(function (h) {
      var a = document.createElement("a");
      a.href = h.target;
      var t = document.createElement("strong");
      t.textContent = h.p.title;
      var s = document.createElement("span");
      s.textContent = snippet(h.p.text, terms);
      a.appendChild(t);
      a.appendChild(s);
      box.appendChild(a);
    });
    box.hidden = false;
  }

  input.addEventListener("input", function () { load().then(function () { render(input.value.trim()); }); });
  input.addEventListener("focus", function () { load(); });
  document.addEventListener("keydown", function (e) {
    if (e.key === "/" && document.activeElement !== input && !/input|textarea/i.test(document.activeElement.tagName)) {
      e.preventDefault();
      input.focus();
    }
    if (e.key === "Escape") { box.hidden = true; input.blur(); }
  });
  document.addEventListener("click", function (e) {
    if (!box.contains(e.target) && e.target !== input) box.hidden = true;
  });
})();
