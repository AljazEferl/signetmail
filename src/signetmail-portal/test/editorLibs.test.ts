import { describe, expect, it } from "vitest";
import { lintSignature } from "../src/lib/lint";
import { joinStyle, splitStyle } from "../src/lib/templateParts";
import { canEditVisually, applyValues, fromEditable, toEditable } from "../src/lib/visual";
import { defaultDesign, generateDesign, LAYOUTS, parseDesign, renderSample } from "../src/lib/designer";

describe("splitStyle / joinStyle", () => {
  it("separates plain <style> blocks from the markup and joins them back", () => {
    const { css, body } = splitStyle("<style>\n.a{color:red}\n</style>\n<p class=\"a\">x</p>");
    expect(css).toBe(".a{color:red}");
    expect(body).toBe('<p class="a">x</p>');
    expect(joinStyle(css, body)).toBe("<style>\n.a{color:red}\n</style>\n<p class=\"a\">x</p>");
  });

  it("leaves styles with attributes in the markup and omits an empty block", () => {
    const html = '<style media="print">p{}</style><p>x</p>';
    expect(splitStyle(html)).toEqual({ css: "", body: html });
    expect(joinStyle("  ", "<p>x</p>")).toBe("<p>x</p>");
  });
});

describe("visual editing round trip", () => {
  const template =
    '<table><tr><td>{{ user.displayName }} &amp; co</td></tr>{% if user.mobilePhone %}<tr><td>M {{ user.mobilePhone }}</td></tr>{% endif %}</table><img src="{{ org.logoUrl }}" width="96"><a href="mailto:{{ user.mail }}">mail</a>';

  it("protects Liquid in the editable form", () => {
    const editable = toEditable(template);
    expect(editable).not.toContain("{%");
    expect(editable).toContain('class="sm-field');
    expect(editable).toContain("<!--lq:");
    expect(editable).toContain('data-lq-attr-src="');
    expect(editable).toContain('data-lq-attr-href="');
    expect(editable).not.toContain("{{ user.mail }}");
  });

  it("restores Liquid exactly where it was, including between table rows", () => {
    const restored = fromEditable(toEditable(template));
    expect(restored).toContain("{{ user.displayName }} &amp; co");
    expect(restored).toMatch(/<\/tr>\{% if user\.mobilePhone %\}<tr>/);
    expect(restored).toMatch(/<\/tr>\{% endif %\}/);
    expect(restored).toContain('src="{{ org.logoUrl }}"');
    expect(restored).toContain('href="mailto:{{ user.mail }}"');
    expect(restored).not.toContain("data-lq");
    expect(restored).not.toContain("contenteditable");
  });

  it("keeps comparison operators in Liquid conditions intact", () => {
    const restored = fromEditable(toEditable('<p>{% if user.jobTitle != "x" and user.ext.n > 1 %}a{% endif %}</p>'));
    expect(restored).toBe('<p>{% if user.jobTitle != "x" and user.ext.n > 1 %}a{% endif %}</p>');
  });

  it("hides Liquid comment blocks and shows real values", () => {
    const html = '{%- comment -%} Note {{ x }} {%- endcomment -%}<td style="border-left:3px solid {{ accent }}">{{ user.displayName }}</td>';
    const editable = toEditable(html);
    expect(editable).not.toContain("Note");
    const doc = new DOMParser().parseFromString(`<body><table><tr>${editable}</tr></table></body>`, "text/html");
    applyValues(doc, { "user.displayName": "Ana Novak", accent: "#ff0000" });
    expect(doc.querySelector(".sm-field")?.textContent).toBe("Ana Novak");
    expect(doc.querySelector("td")?.getAttribute("style")).toBe("border-left:3px solid #ff0000");
    expect(fromEditable(doc.body.querySelector("table")!.outerHTML)).toContain('style="border-left:3px solid {{ accent }}"');
    expect(fromEditable(doc.body.querySelector("table")!.outerHTML)).toContain("{{ user.displayName }}");
  });

  it("refuses visual editing when Liquid sits inside an HTML tag", () => {
    expect(canEditVisually(template).ok).toBe(true);
    expect(canEditVisually('<td {% if a %}style="x"{% endif %}>x</td>').ok).toBe(false);
    expect(canEditVisually('<td style="{% if a %}x{% endif %}">x</td>').ok).toBe(false);
    expect(canEditVisually("<td {{ attr }}>x</td>").ok).toBe(false);
  });
});

describe("lintSignature", () => {
  it("reports client-compatibility problems", () => {
    const codes = lintSignature(
      '<style>.a{display:flex} a:hover{color:red}</style><img src="http://x/a.png"><script>1</script><p onclick="x()">t</p>',
    ).map((i) => i.code);
    expect(codes).toEqual(expect.arrayContaining(["script", "eventHandler", "layoutCss", "imageHttp", "imageAlt", "imageSize", "residualCss"]));
  });

  it("is quiet for a clean table signature", () => {
    expect(lintSignature('<table><tr><td style="color:#333"><img src="https://x/a.png" alt="a" width="96"></td></tr></table>')).toEqual([]);
  });
});

describe("signature designer", () => {
  const org = { accentColor: "#123456", logoUrl: "https://x/logo.png", linkedinUrl: "https://linkedin.com/x" };

  it("round-trips the model and produces Outlook-safe, visually editable HTML for every layout", () => {
    for (const layout of LAYOUTS) {
      const model = { ...defaultDesign(org, "sl", layout), ctaText: "Rezervirajte <sestanek>", ctaUrl: "https://cal.example/x" };
      const content = generateDesign(model);
      expect(parseDesign(content.newHtml)).toEqual(model);
      expect(canEditVisually(content.newHtml).ok).toBe(true);
      expect(lintSignature(content.newHtml).filter((i) => i.level === "warning")).toEqual([]);
      expect(content.newHtml).toContain("#123456");
      expect(content.newHtml).toContain("&lt;sestanek&gt;");
      expect(content.replyHtml).toContain("{{ user.displayName }}");
    }
  });

  it("returns null for hand-written templates", () => {
    expect(parseDesign("<p>{{ user.displayName }}</p>")).toBeNull();
  });

  it("renders a local sample with conditions and filters", () => {
    const html = renderSample(generateDesign(defaultDesign(org, "en")).newHtml, {
      "user.displayName": "Ana <Novak>",
      "user.businessPhone": "01 234",
      "org.name": "Acme",
      "org.logoUrl": "https://x/logo.png",
    });
    expect(html).toContain("Ana &lt;Novak&gt;");
    expect(html).toContain("tel:01234");
    expect(html).toContain("Acme");
    expect(html).not.toContain("{{");
    expect(html).not.toContain("{%");
    expect(html).not.toContain("M</span>"); // brez mobilne številke ni vrstice M
  });
});
