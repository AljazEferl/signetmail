"""Ustvari og.png (1200x630) in apple-touch-icon.png (180x180) v site/static/. Zahteva: pip install playwright (Chromium).
Zagon: python3 site/make-images.py"""
import pathlib
from playwright.sync_api import sync_playwright

here = pathlib.Path(__file__).resolve().parent
static = here / "static"
fonts = static / "fonts"
seal = (static / "favicon.svg").read_text()

og_html = f"""<!doctype html><meta charset="utf-8"><style>
@font-face{{font-family:"Familjen";font-weight:600;src:url("file://{fonts}/familjen-grotesk-latin-600-normal.woff2");unicode-range:U+0000-00FF,U+0131,U+2000-206F,U+20AC}}
@font-face{{font-family:"Familjen";font-weight:600;src:url("file://{fonts}/familjen-grotesk-latin-ext-600-normal.woff2");unicode-range:U+0100-02BA,U+1E00-1EFF}}
@font-face{{font-family:"Newsreader";font-style:italic;src:url("file://{fonts}/newsreader-latin-400-italic.woff2");unicode-range:U+0000-00FF,U+0131,U+2000-206F,U+20AC}}
@font-face{{font-family:"Newsreader";font-style:italic;src:url("file://{fonts}/newsreader-latin-ext-400-italic.woff2");unicode-range:U+0100-02BA,U+1E00-1EFF}}
html,body{{margin:0;width:1200px;height:630px;background:#eef0eb;color:#1a231f}}
.sheet{{position:absolute;left:70px;top:60px;width:1000px;height:470px;box-sizing:border-box;padding:56px 64px;background:#fbfcfa;border:1.5px solid #1a231f;box-shadow:14px 14px 0 #c9d0c8;display:flex;flex-direction:column;justify-content:space-between}}
.brand{{display:flex;align-items:center;gap:18px;font:600 40px "Familjen",sans-serif;letter-spacing:-.01em}}
.brand svg{{width:60px;height:60px}}
h1{{margin:0;font:600 70px/1.04 "Familjen",sans-serif;letter-spacing:-.025em}}
.hl{{background:linear-gradient(transparent 52%,#f3e35a 52%,#f3e35a 92%,transparent 92%)}}
.note{{font:italic 400 32px "Newsreader",serif;color:#2546c8}}
</style><div class="sheet"><div class="brand">{seal}SignetMail</div>
<h1>Podpis iz <span class="hl">imenika</span>,<br>za vsakega zaposlenega.</h1>
<div class="note">Outlook, Gmail in telefoni. Microsoft 365 in Google Workspace.</div></div>"""

icon_html = f"""<!doctype html><meta charset="utf-8"><style>html,body{{margin:0;width:180px;height:180px;background:#eef0eb}}
svg{{width:180px;height:180px;display:block}}</style>{seal}"""

with sync_playwright() as p:
    b = p.chromium.launch()
    page = b.new_page(viewport={"width": 1200, "height": 630})
    tmp = static / "_og.html"
    tmp.write_text(og_html)
    page.goto(tmp.as_uri())
    page.evaluate("document.fonts.ready")
    page.wait_for_timeout(300)
    page.screenshot(path=str(static / "og.png"))
    page = b.new_page(viewport={"width": 180, "height": 180})
    page.set_content(icon_html)
    page.screenshot(path=str(static / "apple-touch-icon.png"))
    tmp.unlink()
    b.close()
print("og.png, apple-touch-icon.png")
