import { describe, expect, it } from "vitest";
import { lintSignature } from "../src/lib/lint";
import { joinStyle, splitStyle } from "../src/lib/templateParts";
import { canEditVisually, fromEditable, toEditable } from "../src/lib/visual";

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
    expect(editable).toContain('class="sm-field"');
    expect(editable).toContain("<!--lq:");
    expect(editable).toContain('data-lq-src="');
    expect(editable).toContain('href="mailto:{{ user.mail }}"'); // vrednosti atributov ostanejo
  });

  it("restores Liquid exactly where it was, including between table rows", () => {
    const restored = fromEditable(toEditable(template));
    expect(restored).toContain("{{ user.displayName }} &amp; co");
    expect(restored).toMatch(/<\/tr>\{% if user\.mobilePhone %\}<tr>/);
    expect(restored).toMatch(/<\/tr>\{% endif %\}/);
    expect(restored).toContain('src="{{ org.logoUrl }}"');
    expect(restored).not.toContain("data-lq");
    expect(restored).not.toContain("contenteditable");
  });

  it("keeps comparison operators in Liquid conditions intact", () => {
    const restored = fromEditable(toEditable('<p>{% if user.jobTitle != "x" and user.ext.n > 1 %}a{% endif %}</p>'));
    expect(restored).toBe('<p>{% if user.jobTitle != "x" and user.ext.n > 1 %}a{% endif %}</p>');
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
