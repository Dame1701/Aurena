#!/usr/bin/env node
// Builds the combined Aurena User Guide PDF from the per-feature Markdown files.
//
//   node build.mjs
//
// Pipeline: read guides.json (order) -> marked (md -> html) -> wrap with cover +
// auto TOC + stylesheet -> write combined HTML -> headless Chrome --print-to-pdf.
// No system installs required beyond Node + Google Chrome.

import { readFileSync, writeFileSync, existsSync } from "node:fs";
import { execFileSync } from "node:child_process";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { Marked } from "marked";

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, "..");           // docs/UserGuide
const guidesDir = join(root, "guides");
const outHtml = join(here, "user-guide.html");
const outPdf = join(root, "Aurena-User-Guide.pdf");

const config = JSON.parse(readFileSync(join(here, "guides.json"), "utf8"));
const css = readFileSync(join(here, "style.css"), "utf8");

// Turn [SCREENSHOT: ...] markers on their own line into visible placeholder boxes.
function expandPlaceholders(md) {
  return md.replace(
    /^\[SCREENSHOT:\s*(.+?)\]\s*$/gim,
    (_, label) => `<div class="screenshot-placeholder">📷 SCREENSHOT — ${label}</div>`
  );
}

const slug = (s) => s.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "");

let toc = [];
let bodies = [];

for (const file of config.guides) {
  const path = join(guidesDir, file);
  if (!existsSync(path)) {
    console.warn(`⚠  missing guide, skipping: ${file}`);
    continue;
  }
  const raw = expandPlaceholders(readFileSync(path, "utf8"));

  // Per-guide heading ids + TOC collection (h1 + h2 only). marked v18 passes a
  // token object to renderer methods, with `this.parser` available for inline HTML.
  const guideId = slug(file.replace(/\.md$/, ""));
  let sub = [];
  const m = new Marked();
  m.use({
    renderer: {
      heading({ tokens, depth, text }) {
        const html = this.parser.parseInline(tokens);
        const id = `${guideId}--${slug(text)}`;
        if (depth === 1) toc.push({ id, text: html, children: sub = [] });
        else if (depth === 2) sub.push({ id, text: html });
        return `<h${depth} id="${id}">${html}</h${depth}>`;
      },
      image({ href, title, text }) {
        const t = title ? ` title="${title}"` : "";
        const cap = text ? `<figcaption>${text}</figcaption>` : "";
        return `<figure><img src="${href}" alt="${text}"${t}>${cap}</figure>`;
      },
    },
  });

  bodies.push(`<section class="guide">${m.parse(raw)}</section>`);
}

const tocHtml = `<nav class="toc"><h2>Contents</h2><ol>${toc
  .map(
    (t) =>
      `<li><a href="#${t.id}">${t.text}</a>${
        t.children.length
          ? `<ol>${t.children.map((c) => `<li><a href="#${c.id}">${c.text}</a></li>`).join("")}</ol>`
          : ""
      }</li>`
  )
  .join("")}</ol></nav>`;

const today = new Date().toISOString().slice(0, 10);
const html = `<!doctype html><html><head><meta charset="utf-8">
<title>${config.title}</title><style>${css}</style></head><body>
<div class="cover"><h1>${config.title}</h1><div class="subtitle">${config.subtitle}</div>
<div class="meta">Generated ${today}</div></div>
${tocHtml}
${bodies.join("\n")}
</body></html>`;

writeFileSync(outHtml, html);
console.log(`✓ HTML written: ${outHtml}`);

// Locate Chrome and print to PDF.
const chrome =
  process.env.CHROME_PATH ||
  "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";

execFileSync(
  chrome,
  [
    "--headless",
    "--disable-gpu",
    "--no-pdf-header-footer",
    `--print-to-pdf=${outPdf}`,
    "--no-margins",
    `file://${outHtml}`,
  ],
  { stdio: "inherit" }
);

console.log(`✓ PDF written: ${outPdf}`);
