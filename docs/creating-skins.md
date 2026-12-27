# Creating a skin for Aurena

A **skin** is a user-authored appearance pack — the Winamp / Windows Media Player-era idea,
brought forward. One folder of files recolours the whole app, swaps its fonts, paints textured
panel backgrounds, redraws the ornamental panel borders and nudges a couple of layout choices
around. Everything is hot-swappable at runtime: switch skins (or edit one with live-reload on) and
the UI repaints instantly, no restart.

This guide has four parts:

1. [Tutorial — your first skin](#1-tutorial--your-first-skin), step by step.
2. [Directory layout & asset files](#2-directory-layout--asset-files) — where files go and what
   formats are accepted.
3. [`skin.json` reference](#3-skinjson-reference) — every property, what it does, example JSON.
4. [Palette key glossary](#4-palette-key-glossary) — every colour key you can override.

> **Theme vs skin.** "Theme" in Aurena means only the *light / dark variant* (Avalonia's built-in
> notion). A **skin** sits *above* that: it can restyle both variants at once, and light/dark still
> toggles within it. Mental model: *"Midnight skin, in dark mode."*

---

## 1. Tutorial — your first skin

### Step 1 — find the skins folder

Skins live in a `skins/` folder next to Aurena's database and logs, in your OS local-app-data
directory:

| Platform | Path |
| --- | --- |
| Windows  | `%LOCALAPPDATA%\Aurena\skins\` |
| macOS    | `~/Library/Application Support/Aurena.App/skins/` |
| Linux    | `~/.local/share/Aurena.App/skins/` |

On first launch Aurena seeds this folder with the bundled example skins (**Arcade**, **Aurora**, **Baroque**, **Xenolith**,
**Clockwork**, **Ember**, **Phosphor** and more) — open any of them to see a complete, working skin. Installing a skin is
just dropping its folder in here; the skin's **name in the picker is its folder name**.

### Step 2 — create the folder and manifest

Make a new folder for your skin and add a single `skin.json` inside it:

```
skins/
└── Midnight/
    └── skin.json
```

Start with the smallest useful manifest — a name and one colour override:

```json
{
  "name": "Midnight",
  "schemaVersion": 1,
  "colours": {
    "dark": {
      "MainWindowBackgroundBrush": "#0A0B14"
    }
  }
}
```

Every section is **optional**. A missing section means *"keep the app defaults"*, so a skin can be
as small as this, or override colours-only, fonts-only, textures-only — whatever you need.

### Step 3 — apply it

Open **Appearance** settings in Aurena. Your skin appears in the **Skin** picker by its folder name
(`Midnight`). Select it and the window backdrop repaints immediately. Pick **Default** to go back to
the stock look. Switching away from a skin restores *everything* it changed, so you can hop between
skins freely without residue.

### Step 4 — turn on live-reload while you work

The Appearance editor has a **live-reload** toggle (session-only, off by default). With it on,
Aurena watches the skins folder and re-applies your skin ~250 ms after every save — so you edit
`skin.json` in your text editor, hit save, and watch the app change. This is the fast way to dial in
colours.

If the manifest has a JSON syntax error, Aurena applies **nothing** (no half-painted state) and the
Appearance editor shows you the line, column and JSON path where parsing broke. Fix it, save again,
and it re-applies.

### Step 5 — flesh it out

Now layer on the rest. A fuller skin:

```json
{
  "name": "Midnight",
  "schemaVersion": 1,
  "accent": "#5B8CFF",
  "colours": {
    "dark": {
      "MainWindowBackgroundBrush": "#0A0B14",
      "PanelBackgroundBrush": "#12141F",
      "SectionPanelBackgroundBrush": "#171A28",
      "SecondaryTextBrush": "#9CA3C4",
      "TertiaryTextBrush": "#6B7196",
      "DividerForegroundBrush": "#262A3D",
      "ListBoxSelectedBrush": "accent"
    }
  },
  "fonts": {
    "default": "Inter",
    "mono": "IBM Plex Mono"
  },
  "surfaces": {
    "card": { "opacity": 0.9 }
  },
  "layout": {
    "transportPosition": "bottom",
    "editorSide": "left"
  }
}
```

Note `"ListBoxSelectedBrush": "accent"` — the literal string `"accent"` resolves to the live accent
colour, so that brush tracks the accent (yours from the `accent` field, or the user's if they change
it) instead of being pinned to a fixed hex.

That's a complete skin. The rest of this document is the detail behind each field.

---

## 2. Directory layout & asset files

A skin is **one folder** containing a fixed manifest plus two optional asset subfolders:

```
skins/
└── Midnight/                     ← the skin; folder name = the skin's name in the picker
    ├── skin.json                 ← required manifest (this exact filename)
    ├── fonts/                    ← optional: font files this skin ships
    │   ├── Inter-Regular.ttf
    │   └── IBMPlexMono-Light.ttf
    └── textures/                 ← optional: background images (any folder name works, but
        ├── noise.png                textures/ is the convention)
        └── scanlines-dark.png
```

- **`skin.json`** must be named exactly that and sit at the folder root. A folder without one is not
  listed as a skin.
- **`fonts/`** — font files the skin bundles. See [Fonts](#fonts) below.
- **`textures/`** — background images referenced by the `surfaces` section. The folder name is a
  convention, not a requirement: image paths in `skin.json` are just skin-relative paths, so
  `"textures/noise.png"` and `"images/noise.png"` both work as long as they match where the file is.

### Texture image files

Surface `image` paths are **skin-relative** — resolved from the skin folder, so `textures/noise.png`
points at `Midnight/textures/noise.png`.

- **Accepted formats:** **PNG** and **JPG/JPEG** are the supported, tested formats. PNG is strongly
  preferred — it carries an alpha channel, which you almost always want, since a texture is usually
  laid over a coloured surface at low opacity.
- **Tiling vs stretching** is controlled by the `tile` flag on the surface (see the
  [`surfaces`](#surfaces) reference):
  - `tile: true` — the image repeats at its **native pixel size**, edge to edge, with no distortion.
    Use a **seamless / tileable** square texture (noise, scanlines, a subtle pattern). This is the
    common case for surface backgrounds.
  - `tile: false` (default) — the image is scaled to **cover** the whole surface (uniform-to-fill, so
    it fills without distorting the aspect ratio, cropping the overflow). Use this for a single large
    backdrop image.
- **Transparency & opacity.** A surface's `opacity` (0..1) is applied to the image brush, so a value
  like `0.1` lets the surface colour beneath read through strongly and the texture just grains it.
  This is how the bundled Clockwork skin gets its effect — a full-strength tile would be far
  too loud.
- **HiDPI.** Tiles are drawn cell-by-cell at the image's own pixel size, so a square texture tiles
  1:1 without gaps regardless of display scaling. Author tiles at a sensible pixel size (e.g. 128×128
  or 256×256) and they'll look consistent across displays.

### Fonts

A skin can use fonts two ways:

1. **Ship your own** (recommended) — drop `.ttf` or `.otf` files into the skin's `fonts/` folder.
   Aurena registers the whole folder as a private font collection when the skin is applied, then you
   reference a family **by its family name** (not the filename) in the `fonts` section:

   ```
   Midnight/fonts/Inter-Regular.ttf   →   "default": "Inter"
   ```

   The name to use is the font's internal **family name** (what a font viewer shows), e.g. *Inter*,
   *Chakra Petch*, *Share Tech Mono*. If a variable font registers under its default-instance name
   (e.g. *"Space Grotesk Light"* rather than *"Space Grotesk"*), a leading-prefix match still finds
   it — but the safest thing is to name the family exactly as it registers.

2. **Name a bundled family** — Aurena ships two families you can reference without shipping any font
   file:

   | Name in `skin.json`     | Face |
   | ----------------------- | ---- |
   | `Inter`                 | The default UI face |
   | `IBM Plex Mono`         | The default monospace face |

   The skin's own `fonts/` folder takes precedence: if you ship a family with the same name, yours
   wins.

If a named family is neither in the skin's `fonts/` folder nor one of the bundled families, that font
override is ignored (with a warning in the log) and the app keeps its default face — the rest of the
skin still applies.

> **Licensing.** If you distribute a skin with bundled fonts, ship the font licence too. The bundled
> example skins include the SIL Open Font License (`OFL.txt`) alongside their fonts for exactly this
> reason.

### Schema version & forward-compatibility

`schemaVersion` is currently **1**. If a skin declares a *higher* version than the app understands,
Aurena still applies it **best-effort** — known fields apply, unknown fields are ignored, and a
warning is logged — rather than rejecting the file outright. Always set `"schemaVersion": 1`.

---

## 3. `skin.json` reference

Every section and field below is **optional** unless noted. Omitting a field keeps the app default.

Colour values are **hex** strings in `#RRGGBB` or `#AARRGGBB`/`#RRGGBBAA` form (an alpha channel is
supported — e.g. `#CC2A2114` is a partly-translucent brown), **or** the literal string `"accent"`,
which resolves to the live accent colour.

### Top-level fields

| Field | Type | Default | Description |
| --- | --- | --- | --- |
| `name` | string | folder name | Display name shown in the Appearance picker. |
| `schemaVersion` | int | `1` | Manifest format version. Set to `1`. |
| `accent` | hex string | — | The skin's accent colour. Seeds the app accent and every `"accent"`-labelled colour when the skin is applied. |
| `colours` | object | — | Per-variant palette overrides. See [`colours`](#colours). |
| `fonts` | object | — | Font family overrides + UI scale. See [`fonts`](#fonts-1). |
| `surfaces` | object | — | Per-surface colour / texture / opacity treatments. See [`surfaces`](#surfaces). |
| `layout` | object | — | Transport position, editor side, rail width. See [`layout`](#layout). |
| `border` | object | — | Vector ornament drawn around shell panels. See [`border`](#border). |

```json
{
  "name": "Midnight",
  "schemaVersion": 1,
  "accent": "#5B8CFF"
}
```

### `colours`

Palette-key → colour overrides, split into `light` and `dark` objects so a single skin restyles both
variants. Provide either or both. Any [palette key](#4-palette-key-glossary) may be overridden; an
unknown key is skipped with a warning.

> **Which variants your skin supports is inferred from this section.** Defining only `dark` makes the
> skin dark-only; only `light` makes it light-only; both makes it available in both. A skin that
> defines no colours at all (texture- or font-only) constrains nothing — both modes stay available.
> (Per-variant surface `colour` fills count toward this too.)

```json
{
  "colours": {
    "dark": {
      "MainWindowBackgroundBrush": "#0A0B14",
      "PanelBackgroundBrush": "#12141F",
      "SectionPanelBackgroundBrush": "#171A28",
      "SecondaryTextBrush": "#9CA3C4",
      "DividerForegroundBrush": "#262A3D",
      "ListBoxSelectedBrush": "accent"
    },
    "light": {
      "MainWindowBackgroundBrush": "#DDEFDF",
      "SecondaryTextBrush": "#2E5A3A"
    }
  }
}
```

### `fonts`

| Field | Type | Default | Description |
| --- | --- | --- | --- |
| `default` | string | — | Family name for the app UI face (bundled family, or one from the skin's `fonts/`). |
| `mono` | string | — | Family name for the monospace face. |
| `uiScale` | number | `1.0` | Accessibility-zoom multiplier applied over the type + spacing scale (e.g. `1.25`). |

```json
{
  "fonts": {
    "default": "Chakra Petch",
    "mono": "Share Tech Mono",
    "uiScale": 1.0
  }
}
```

### `surfaces`

Per-surface treatments layered over the palette colours. Each surface can carry a solid `colour`
(per variant), a background `image` (optionally tiled), and an `opacity`. When a variant has an
`image`, that image *replaces* the fill for that variant and the `colour` is ignored there.

**Surfaces you can target:**

| Surface | What it paints |
| --- | --- |
| `window` | The outermost window backdrop. |
| `panel` | **Shorthand** for every panel surface at once — the general panel plus all three shell frames (editor, tabs, transport). |
| `editor` | The editor panel frame only. |
| `tabs` | The main media-tab frame only. |
| `transport` | The player transport frame only. |
| `card` | The section-panel cards. |
| `dialog` | Dialog windows. Always painted opaque, because a dialog is a transparent window and the desktop would otherwise show through: a plain colour ignores `opacity`, and an image is laid over a solid colour (the surface's own, else the skin's `PanelBackgroundBrush`, else `MainWindowBackgroundBrush`) with `opacity` setting how strongly it shows. The bundled skins reuse their window backdrop here at low strength and set `AurenaWindowDialogTitleBackgroundBrush` / `AurenaWindowDialogBorderBrush` in `colours` to match. |

`editor` / `tabs` / `transport` **override** `panel` for their individual frame (so you can set a
base with `panel` and special-case one frame).

**Each surface object's fields:**

| Field | Type | Default | Description |
| --- | --- | --- | --- |
| `colour` | object `{ "light": …, "dark": … }` | — | Solid fill per variant (hex or `"accent"`). Either variant may be omitted. Ignored for a variant that also sets an image. |
| `image` | path | — | Skin-relative background image, shared by both variants unless overridden below. |
| `imageLight` | path | — | Light-variant image; falls back to `image`. |
| `imageDark` | path | — | Dark-variant image; falls back to `image`. |
| `tile` | bool | `false` | Repeat the image at native size (`true`) instead of scaling to cover (`false`). |
| `opacity` | object `{ "light": …, "dark": … }` (0..1 each) | `1.0` | Fill/image opacity per variant. Below 1, whatever is painted *behind* the surface shows through. A variant left out is fully opaque. A plain number (`"opacity": 0.5`) still works and sets both variants. |

Textured panels (tile at low opacity over the theme colour):

```json
{
  "surfaces": {
    "editor":    { "image": "textures/noise.png", "tile": true, "opacity": 0.1 },
    "tabs":      { "image": "textures/noise.png", "tile": true, "opacity": 0.1 },
    "transport": { "image": "textures/noise.png", "tile": true, "opacity": 0.1 },
    "card":      { "opacity": 0.88 }
  }
}
```

Different textures per variant:

```json
{
  "surfaces": {
    "editor": {
      "imageLight": "textures/scanlines-light.png",
      "imageDark":  "textures/scanlines-dark.png",
      "tile": true,
      "opacity": { "light": 0.5, "dark": 0.5 }
    }
  }
}
```

Solid per-variant surface fills (no image), more see-through by day than by night:

```json
{
  "surfaces": {
    "editor":    { "colour": { "light": "#F8F3EB", "dark": "#150F09" }, "opacity": { "light": 0.4, "dark": 0.65 } },
    "tabs":      { "colour": { "light": "#F8F3EB", "dark": "#150F09" }, "opacity": { "light": 0.3, "dark": 0.5 } },
    "transport": { "colour": { "light": "#F8F3EB", "dark": "#150F09" } }
  }
}
```

### `layout`

| Field | Type | Default | Description |
| --- | --- | --- | --- |
| `transportPosition` | `"top"` / `"bottom"` | `"bottom"` | Where the player transport sits. Any other value falls back to `bottom`. |
| `editorSide` | `"left"` / `"right"` | `"left"` | Which side the editor panel docks to. |
| `collapsedEditorWidth` | number (px) | app default | Width of the collapsed editor icon rail. A skin's border padding eats into the rail, so the width that cleanly clears the icons differs per skin — bump this if your border padding crowds them. |

```json
{
  "layout": {
    "transportPosition": "top",
    "editorSide": "right",
    "collapsedEditorWidth": 76
  }
}
```

### `border`

An optional **vector ornament frame** drawn around the shell's three panels (editor, tabs, transport).
You author just the **top-left corner** (inside a square `cornerSize` box); the control mirrors it to all
four corners and flexes the straight edges to fit. On top of that you can add a centre **edge motif**, a
per-corner **accent**, a **double line**, **filled** shapes, **gradient** colours, a **glow**, a **tiled
pattern**, a **9-slice image**, and a **different border per panel**. Every field is optional; a missing
one keeps the plain rounded-rectangle default, and a skin that sets none of the newer fields renders
exactly as it always did. All paths are **SVG path data**.

**Geometry**

| Field | Type | Description |
| --- | --- | --- |
| `corner` | SVG path | Top-left corner outline, authored from `(cornerSize, 0)` on the top edge round to `(0, cornerSize)` on the left edge. Mirrored to all four corners. |
| `cornerSize` | number | Side of the square box the corner path is drawn in. |
| `edge` | SVG path | Centre motif for each straight edge, authored along the top edge from `(-edgeSize/2, 0)` to `(edgeSize/2, 0)`, bulging inward (+y). Stamped, rotated, onto all four edges. |
| `edgeSize` | number | How much room along an edge the motif occupies (the gap the straight run leaves for it). |
| `gap` | number (px) | Inset of a concentric **inner** border, for a "double line". `0` / absent = a single line. |
| `accent` | SVG path | A per-corner accent (e.g. a rivet), authored in the corner box, drawn once at each corner. |
| `padding` | number (px) | Content inset inside the border, so panel content clears the ornament. |
| `inset` | number (px) | Draws the whole frame (fill, image, lines, pattern) this far in from the panel's edge, leaving a margin that a corner or accent shape can overhang by being authored at negative coordinates. Count it in `padding`. Default `0`. Clockwork uses it so its corner cogs protrude beyond the brass plate. |
| `outline` | boolean | Whether to draw the frame's straight outline (the runs between the corners, and the inner `gap` line). `false` leaves only the shapes, for a border `image` that draws its own edges, so the lines don't cut across shapes laid over it. Default `true`. |
| `depth` | number (px) | How far the ornament visibly reaches in from the panel's edge. The editor's icon bar uses it to leave the same visible gap on its content side as the frame leaves on its outer side. Default: `inset` + `gap` + `thickness`, which suits line frames; set it for a border `image`, whose visible band the app can't measure. |
| `thickness` | number (px) | Stroke width. Default `1`. |
| `corners` | object | Per-corner overrides, see below. |
| `pattern` | object | A motif tiled along the straight edges, see below. |

**Colour**

| Field | Type | Description |
| --- | --- | --- |
| `stroke` | brush | Line colour or gradient. Absent = the theme's divider colour (today's look). |
| `fill` | brush | Colour or gradient of the filled shapes. Absent = the same as the stroke. |
| `cornerFill`, `edgeFill`, `accentFill` | SVG path | Filled companions to `corner`, `edge` and `accent`, authored in the same box and placed identically. Fills are drawn under the strokes. |
| `glow` | object | A soft glow around everything the frame draws, see below. |
| `shadow` | object | A shadow the frame casts onto the content and backdrop beneath it: `{ "colour": brush, "radius": 8, "opacity": 0.6, "x": 3, "y": 5 }`, every field optional (colour defaults to black; `x`/`y` are the offset, positive right and down). On when present, off when absent; `"shadow": null` in a `borders` panel turns it off for that panel. It combines with `glow`. Baroque uses it. |

A **brush** is `{ "light": V, "dark": V, "angle": 90 }`. Each `V` is a colour (`#RRGGBB`, `#RRGGBBAA` or
`"accent"`) or an **array** of colours, which makes a linear gradient with evenly spaced stops across the
frame. `angle` is in degrees: `0` runs left to right, `90` (the default) top to bottom. Leave a variant
out and the brush is absent for that variant. Add `"space": "shape"` and a gradient spans each placed shape on its own rather than the whole
frame, so every motif is shaded individually; the direction still follows the frame, so a mirrored corner or
rotated edge motif is lit from the same side as the rest. Xenolith shades its bone vertebrae and thorns this way.

**`corners`**: keys `topLeft`, `topRight`, `bottomRight`, `bottomLeft`, each `{ "line": path, "fill": path }`.
Author each one exactly like `corner` (top-left orientation, in the `cornerSize` box); it is mirrored into
place. A corner you do not list uses `corner` / `cornerFill`; a field you leave out of a listed corner does too.

**`pattern`**: `{ "line": path, "fill": path, "size": n, "spacing": n }`. Authored along the top edge from
`(0, 0)` to `(size, 0)`, bulging inward (+y), and rotated for each edge like `edge`. Tiles are whole (never
clipped), centred in each straight run, and skip the centre `edgeSize` gap when there is an `edge` motif.
`spacing` (default `0`) is extra room between tiles. The pattern is drawn on the outer line only.

**`glow`**: `{ "colour": brush, "radius": 8, "opacity": 1 }`. The glow wraps the frame's strokes, fills and
image, never the panel's content. `colour` absent = the stroke colour. A gradient glow uses its first stop.

**`image`**: a 9-slice border image.

| Field | Description |
| --- | --- |
| `source` | Skin-relative PNG path. |
| `sourceLight` | Light-variant image; falls back to `source`. |
| `slice` | Insets in image pixels, `[top, right, bottom, left]`. A single number slices all four sides equally; 2 numbers are `[vertical, horizontal]`. |
| `edges` | `"stretch"` (default) or `"repeat"` (whole tiles, the last one clipped to fit). |
| `scale` | Image pixels per DIP. Default `1`; use `2` for @2x art. |
| `fillCentre` | `true` also paints the image's centre under the panel content. Default `false`. |

Corners are drawn unscaled (at `slice / scale` DIPs). The border part of the image is drawn over the content
edges like the strokes (so give the panel `padding`); the centre goes under the content.

**Per-panel `borders`**: `borders` takes `editor`, `tabs` and `transport` entries, each a full `border` block.
A panel's border is its own entry **field by field over `border`**, so a panel can change only its glow or
only its corners. Nested objects (`corners`, `pattern`, `glow`, `image`) are replaced whole, never merged.
Write a field as `null` to switch it off for that panel (as opposed to leaving it out, which keeps the shared
value). With no `borders`, all three panels use `border`.

```json
{
  "border": {
    "corner": "M 16,0 L 9,0 L 9,4 L 4,4 L 4,9 L 0,9 L 0,16",
    "cornerSize": 16,
    "edge": "M -14,0 L -10,0 L -9,3 L -7,3 L -6,0 L -2,0 L -1,3 L 1,3 L 2,0 L 6,0 L 7,3 L 9,3 L 10,0 L 14,0",
    "edgeSize": 28,
    "gap": 6,
    "accent": "M 14.7,16.5 A 1.8,1.8 0 1 0 18.3,16.5 A 1.8,1.8 0 1 0 14.7,16.5",
    "padding": 6
  }
}
```

A filled accent-coloured frame (the fills use the stroke colour, here the accent):

```json
{
  "border": {
    "corner": "M 12,0 L 4,0 Q 0,0 0,4 L 0,12",
    "cornerFill": "M 12,0 L 4,0 Q 0,0 0,4 L 0,12 L 3,12 L 3,3 L 12,3 Z",
    "cornerSize": 12,
    "stroke": { "light": "accent", "dark": "accent" },
    "padding": 4
  }
}
```

A gradient stroke with a glow:

```json
{
  "border": {
    "thickness": 2,
    "stroke": { "dark": ["#00E5FF", "#FF2BD6"], "light": ["#0077AA", "#AA0088"], "angle": 0 },
    "glow": { "colour": { "dark": "#00E5FF", "light": "#0077AA" }, "radius": 10, "opacity": 0.7 },
    "padding": 6
  }
}
```

A pattern of studs along the straight edges:

```json
{
  "border": {
    "pattern": { "fill": "M 0,1 L 3,1 L 3,4 L 0,4 Z", "size": 6, "spacing": 6 },
    "stroke": { "dark": "#C8A85A", "light": "#7A5C1E" }
  }
}
```

One corner different (the top-right gets a notch; the others keep `corner`):

```json
{
  "border": {
    "corner": "M 16,0 L 0,16",
    "cornerSize": 16,
    "corners": { "topRight": { "line": "M 16,0 L 10,0 L 10,6 L 0,6 L 0,16" } }
  }
}
```

A 9-slice image (a 48-pixel-square frame image at @2x, 16-pixel corners, tiled edges):

```json
{
  "border": {
    "image": { "source": "frame@2x.png", "slice": 16, "edges": "repeat", "scale": 2, "fillCentre": false },
    "padding": 10
  }
}
```

Per-panel borders (a glowing transport bar, tabs with no pattern, the editor unchanged):

```json
{
  "border": { "pattern": { "line": "M 0,0 L 6,0 L 3,3 Z", "size": 6 } },
  "borders": {
    "transport": { "glow": { "radius": 12, "opacity": 0.8 } },
    "tabs": { "pattern": null }
  }
}
```

Tips for authoring a border:

- Keep the corner path's endpoints exactly on `(cornerSize, 0)` and `(0, cornerSize)` so the corners
  meet the straight edges seamlessly.
- If a bad path fails to parse, or an image is missing, that one piece is skipped (with a warning) and
  the frame falls back to its default for it; the rest of the skin still applies.
- Brushes that use `"accent"` follow the accent colour live.
- Start from a bundled skin's `border` block (Clockwork's cog teeth, Aurora's light ribbon and star, Phosphor's
  chunky pixel notch) and tweak the numbers.

---

## 4. Palette key glossary

Every key below is a `SolidColorBrush` you can override under `colours.light` / `colours.dark` (hex
or `"accent"`). Keys are shared across both variants — only the values differ. The keys most skins
touch are marked ★.

### Core surfaces

| Key | What it colours |
| --- | --- |
| ★ `MainWindowBackgroundBrush` | The outermost window backdrop. |
| ★ `PanelBackgroundBrush` | The general panel fill. |
| ★ `SectionPanelBackgroundBrush` | Section-panel cards. |
| `MainWindowEditorBackgroundBrush` | The editor panel frame. |
| `MainWindowTabAreaBackgroundBrush` | The main media-tab frame. |
| `MainWindowTransportBackgroundBrush` | The player transport frame. |
| `ArtworkBackgroundBrush` | Backdrop behind album/playlist artwork. |
| `AurenaArtworkBackgroundTranslucentBrush` | Translucent artwork fill (lets a selection highlight show through grid items). |
| `AurenaArtworkGlyphBrush` | The faint placeholder glyph drawn over empty artwork. |

> For per-frame **backgrounds** you'll usually reach for the [`surfaces`](#surfaces) section instead
> (it also gives you textures and opacity); the raw `MainWindow*BackgroundBrush` keys are here for
> when you want a plain recolour via `colours`.

### Header / footer / rail bars

| Key | What it colours |
| --- | --- |
| `MainWindowEditorsHeaderBackgroundBrush` | Editor title header. |
| `MainWindowEditorsIconBarBackgroundBrush` | Editor icon rail (defaults transparent). |
| `MainWindowTabsHeaderBackgroundBrush` | Media-tab header (defaults transparent). |
| `MainWindowTabsFooterBackgroundBrush` | Media-tab footer (defaults transparent). |

### Text

| Key | What it colours |
| --- | --- |
| ★ `SecondaryTextBrush` | Muted / secondary text (labels, metadata). Keep it legible — aim for AA contrast on your panel colour. |
| ★ `TertiaryTextBrush` | Fainter still — sub-labels, option descriptions. |

### Dividers & structure

| Key | What it colours |
| --- | --- |
| ★ `DividerForegroundBrush` | Divider / border lines throughout. |
| `ThemeBackgroundBrush` | Base theme surface. |
| `ThemeEditorBackgroundBrush` | Editor content surface. |
| `ThemeEditorBackgroundDecorationBrush` | Editor decorative accents. |

### Selection & rows

| Key | What it colours |
| --- | --- |
| ★ `ListBoxSelectedBrush` | Selected list row. Often set to `"accent"`. |
| `ListBoxSelectedPointerOverBrush` | Selected row, hovered. |
| `ListBoxHoverBrush` | Row hover (driven by the accent at ~50% alpha by default). |
| `AurenaTrackRowAlternateBrush` | Alternate track-row tint (very faint). |
| `AurenaFlyoutRowAlternateBrush` | Alternate row tint in dropdown/flyout lists. |

### Dialogs & tooltips

| Key | What it colours |
| --- | --- |
| `AurenaWindowDialogBackgroundBrush` / `…BorderBrush` / `…TitleBackgroundBrush` | Modal dialog surface, border, title bar. |
| `AurenaToolTipBackgroundBrush` / `…ForegroundBrush` / `…BorderBrush` | Tooltip fill, text, border. |
| `AurenaDefaultButtonBackgroundBrush` / `…ForegroundBrush` / `…PointerOverBrush` / `…PressedBrush` | Default dialog button states. |
| `AurenaDangerButtonBackgroundBrush` / `…ForegroundBrush` / `…PointerOverBrush` / `…PressedBrush` | Destructive-action button states. |

### Status colours

| Key | What it colours |
| --- | --- |
| `AurenaErrorForegroundBrush` | Error text. |
| `AurenaWarningForegroundBrush` | Warning text. |
| `AurenaInfoForegroundBrush` | Info text. |
| `AurenaSuccessForegroundBrush` | Success text. |
| `AurenaPlaybackWarningBrush` / `…BackgroundBrush` | The transport "no engine, silent playback" banner (a bold attention-orange by default). |

### Meters, EQ & timeline

| Key | What it colours |
| --- | --- |
| `AurenaVuMeterBackgroundBrush` | VU-meter track. |
| `AurenaEqThumbBackgroundBrush` / `…PointerOverBrush` / `…PressedBrush` / `…BorderBrush` | EQ slider thumb states. |
| `AurenaRipProgressFillBrush` | CD-rip progress fill. |
| `AurenaTimelineMarkerLineBrush` | Track-splitter timeline marker line. |

### Overlays / scrims

These are **theme-independent by design** (a scrim darkens whatever's behind it, its text is always
light) — override only if you know what you want.

| Key | What it colours |
| --- | --- |
| `AurenaScrimBrush` / `AurenaScrimStrongBrush` | Modal / kiosk backdrop darkening. |
| `AurenaOverlayBorderBrush` | Overlay border. |
| `AurenaOnScrimForegroundBrush` / `AurenaOnScrimMutedForegroundBrush` | Text drawn on a scrim. |

---

## Troubleshooting

| Symptom | Cause / fix |
| --- | --- |
| Skin doesn't appear in the picker | The folder has no `skin.json` at its root, or the file isn't named exactly `skin.json`. |
| Nothing applies, editor flags an error | JSON syntax error — the Appearance editor shows the line/column/path. A malformed manifest applies *nothing* (no half state). |
| A colour didn't change | The key isn't a known palette key (check the [glossary](#4-palette-key-glossary) spelling) — it's skipped with a log warning. |
| A font was ignored | The family name doesn't match a file in `fonts/` or a bundled family. Use the font's internal **family name**, not the filename. |
| A texture didn't show | The image path is wrong (paths are skin-relative), or the format isn't PNG/JPG. Check the log for a "not found" warning. |
| A skin's changes lingered after switching | They shouldn't — switching restores everything the previous skin touched. If you see residue, report it. |
| Skin looks right but a frame's texture is too loud | Drop the surface `opacity` — textures are meant to grain the colour beneath, not replace it. |

## Reference: the bundled skins

Among the seeded skins, these are complete, working examples worth copying from:

- **Arcade** — light **and** dark, neon-pink accent, an original pixel-art world drawn at 400×250 and scaled 8× unsmoothed (dithered dusk city with an arcade score line by night, sunrise by day), a 2px game-dialog border with filled pixel coins and a neon glow by night (the transport adds a row of coin chase lights via `borders`), Pixelify Sans with Press Start 2P for numbers.
- **Aurora** — dark-only, aurora-green accent, a full-window northern-lights backdrop behind translucent panels, a ribbon border with a green-to-violet gradient stroke, a soft glow and filled stars.
- **Baroque** — light **and** dark, crimson-lake accent, a per-variant engraved-manuscript backdrop (gilt ink on candlelit walnut / faded ink on parchment). Its frame is a carved gilt picture frame: a 9-slice moulding `image` (roll, bead-and-reel frieze, cove and sight lip, mitred at the corners) with vector carving laid over it — a scallop shell and acanthus scrolls in each corner, overhanging the moulding through `inset`, and a shell cartouche at each edge centre, each piece shaded on its own (`"space": "shape"`). IM Fell French Canon.
- **Clockwork** — dark-only, brass accent, a 9-slice brass-plate border `image` with corner rivets plus a gear-tooth `pattern`, faint gear texture.
- **Ember** — light **and** dark, warm amber, solid per-variant surface fills (no texture), transport on top.
- **Meridian** — dark-only, ice-cyan accent, a lit planetary horizon backdrop, a ruler-scale border built from a repeating tick `pattern` with filled pointers and a faint instrument glow, Michroma with Martian Mono.
- **Phosphor** — light **and** dark, phosphor-green: a CRT terminal (glowing dot-matrix boot screen behind scanlined glass panels) by night, green-bar printer paper by day; a pixel-staircase border with filled status lights and a phosphor `glow`, VT323 mono font.
- **Sovereign** — dark-only, gold accent: an original intelligence-briefing desk in gold line-art on black lacquer (a safe combination dial under a crosshair, a cipher wheel, a redacted dossier with an EYES ONLY stamp, a fingerprint, coordinates and Morse). Its frame is a 9-slice Art Deco `image` (bevelled gold rules around a guilloche band, stepped corner blocks), with viewfinder brackets in the corners, a keyhole escutcheon at each edge centre and EYES ONLY in Morse as a repeating `pattern`, shaded per shape, with a gold `glow` and a `shadow`. Cinzel with DM Mono.
- **Xenolith** — light **and** dark, acid-green accent: an original biomechanical wall of spinal columns, rib arches, glossy ribbed hoses and a receding ribbed tunnel, in gunmetal by night and carved ivory bone by day. Its frame is a 9-slice ribbed-hose `image` with a different vertebra cluster painted into each corner, a vector vertebra at each edge centre and a repeating thorn `pattern`, with a shadow `glow` and `outline` off. Tomorrow with Major Mono Display.

Find them in your `skins/` folder after first launch.
