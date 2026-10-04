"""Ustvari og.png (1200x630) in apple-touch-icon.png (180x180) v site/static/. Zahteva: pip install playwright (Chromium).
Zagon: python3 site/make-images.py"""
import pathlib
from playwright.sync_api import sync_playwright

here = pathlib.Path(__file__).resolve().parent
static = here / "static"
fonts = static / "fonts"
seal = (static / "favicon.svg").read_text()

og_html = f"""<!doctype html><meta charset="utf-8"><style>
@font-face{{font-family:"Young Serif";src:url("file://{fonts}/young-serif-latin-400-normal.woff2");unicode-range:U+0000-00FF,U+0131,U+2000-206F,U+20AC}}
@font-face{{font-family:"Young Serif";src:url("file://{fonts}/young-serif-latin-ext-400-normal.woff2");unicode-range:U+0100-02BA,U+1E00-1EFF}}
@font-face{{font-family:"Hanken";font-weight:600;src:url("file://{fonts}/hanken-grotesk-latin-600-normal.woff2");unicode-range:U+0000-00FF,U+0131,U+2000-206F,U+20AC}}
@font-face{{font-family:"Hanken";font-weight:600;src:url("file://{fonts}/hanken-grotesk-latin-ext-600-normal.woff2");unicode-range:U+0100-02BA,U+1E00-1EFF}}
html,body{{margin:0;width:1200px;height:630px;background:#f5f7f9;color:#13202e}}
.card{{box-sizing:border-box;width:1200px;height:630px;padding:72px 80px;display:flex;flex-direction:column;justify-content:space-between;border-left:18px solid #b02a37}}
.brand{{display:flex;align-items:center;gap:22px;font:400 56px "Young Serif",serif}}
.brand svg{{width:84px;height:84px}}
h1{{margin:0;font:400 66px/1.12 "Young Serif",serif;max-width:1040px}}
.sub{{font:600 32px "Hanken",sans-serif;color:#566475;display:flex;gap:28px}}
.sub span+span::before{{content:"·";margin-right:28px;color:#b02a37}}
</style><div class="card"><div class="brand">{seal}SignetMail</div>
<h1>Enotni e-poštni podpisi.<br><span style="color:#b02a37">Consistent e-mail signatures.</span></h1>
<div class="sub"><span>Microsoft 365</span><span>Google Workspace</span><span>Outlook</span><span>Gmail</span></div></div>"""

icon_html = f"""<!doctype html><meta charset="utf-8"><style>html,body{{margin:0;width:180px;height:180px;background:#f5f7f9}}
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
