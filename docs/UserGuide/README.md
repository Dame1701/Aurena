# Aurena User Guide

End-user guides for configuring and testing Aurena's features. Each feature is one
Markdown file in `guides/`; the build stitches them into a single PDF anyone can read
without installing anything.

```
UserGuide/
├── guides/                 ← one Markdown file per feature (numbered for order)
│   └── 01-remote-web.md
├── images/                 ← screenshots, grouped by feature
│   └── remote-web/
├── build/
│   ├── guides.json         ← title + the ordered list of guides to include
│   ├── build.mjs           ← Markdown → combined HTML → PDF (headless Chrome)
│   └── style.css           ← print stylesheet (cover, TOC, layout)
└── Aurena-User-Guide.pdf   ← generated output
```

## Build the PDF

Requires **Node** and **Google Chrome** (already on the dev machines — no other installs).

```bash
cd docs/UserGuide/build
npm install        # first time only — pulls in `marked`
node build.mjs
```

Output: `docs/UserGuide/Aurena-User-Guide.pdf`. If Chrome isn't at the default macOS
path, set `CHROME_PATH=/path/to/chrome` before the command.

## Add a screenshot

1. Drop the image in `images/<feature>/`, e.g. `images/remote-web/02-https.png`.
2. Reference it in the guide. The **alt text becomes the printed caption**:

   ```markdown
   ![Settings → Remote API with HTTPS enabled](../images/remote-web/02-https.png)
   ```

   The `../images/...` path is correct from both the raw `.md` (viewed in `guides/`)
   and the generated PDF.

### Screenshot placeholders

Anywhere a screenshot still needs to be taken, write a marker on its own line:

```
[SCREENSHOT: Settings window with the Remote API section selected]
```

The build turns it into a visible dashed box in the PDF, so nothing is silently
missing. Replace the marker with a real `![...](...)` image when you have the shot.

## Add a new feature guide

1. Create `guides/NN-feature-name.md` (the leading number sets its order).
2. Add the filename to the `"guides"` array in `build/guides.json`.
3. Rebuild.

Headings (`#` and `##`) are picked up automatically into the table of contents.
