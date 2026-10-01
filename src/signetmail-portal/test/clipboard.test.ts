import { describe, expect, it } from "vitest";
import { extractHtmlFragment } from "../src/lib/clipboard";

describe("extractHtmlFragment", () => {
  it("keeps only the fragment of an Outlook/Word clipboard document", () => {
    const html = "<html><body><!--StartFragment--><p>Ana</p><!--EndFragment--></body></html>";
    expect(extractHtmlFragment(html)).toBe("<p>Ana</p>");
  });

  it("returns plain HTML trimmed when there are no fragment markers", () => {
    expect(extractHtmlFragment("  <b>x</b>\n")).toBe("<b>x</b>");
  });
});
