/**
 * HTML iz odložišča (Outlook, Word, brskalnik) je obdan s celotnim dokumentom in oznakama
 * <!--StartFragment--> / <!--EndFragment-->; za uvoz vzamemo samo ta del.
 */
export function extractHtmlFragment(html: string): string {
  const start = html.indexOf("<!--StartFragment-->");
  const end = html.indexOf("<!--EndFragment-->");
  if (start >= 0 && end > start) return html.slice(start + "<!--StartFragment-->".length, end).trim();
  return html.trim();
}
