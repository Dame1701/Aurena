---
name: uk-english-spelling
description: Apply when writing, renaming, or reviewing any Aurena identifier (type, member, field, parameter, local, namespace, file name) or XAML/comment text — Aurena code uses British English spelling. Catches American spellings (Color, Equalizer, Normalize, Behavior, Catalog, Center, …) in code we own, while leaving framework/vendored/persisted names alone.
user-invocable: false
---

# British English spelling in code

Aurena is a UK codebase: **every identifier and comment we author uses British English.** When you
name a type, member, field, parameter, local, namespace, file, or XAML symbol — or write a comment or
doc — reach for the British spelling. Matching the surrounding house style is not optional here; a mixed
`AccentColorChangedEvent` next to `AccentColourService` is exactly the drift this rule exists to stop.

House style for the `-ize`/`-ise` axis is **`-ise`** (`Equaliser`, `Normaliser`, `Initialise`,
`Synchronise`), even though `-ize` is valid Oxford British — pick `-ise` to stay consistent.

## Common mappings (American → British)

`Color → Colour`, `Equalizer → Equaliser`, `Normalize/Normalizer → Normalise/Normaliser`,
`Analyze/Analyzer → Analyse/Analyser`, `Behavior → Behaviour`, `Favorite → Favourite`,
`Catalog → Catalogue`, `Center → Centre`, `Gray → Grey`, `Canceled → Cancelled`, `Initialize → Initialise`,
`Organize → Organise`, `Optimize → Optimise`, `Synchronize → Synchronise`, `License` (verb) `→ Licence`
(noun), `Dialog → Dialogue` (except a UI *dialog* window, which stays `Dialog` by widespread convention).

Words that are the **same** in both and must not be "corrected": `Meter` (a measuring device — `VuMeter`
is correct; only the unit of length is `metre`), `Program`, `Sync` (abbreviation), `Disc`.

## The hard part — what to leave in American spelling

Do **not** Britishise a name we don't own or that is a contract with data/state at rest. Renaming these
either breaks the build or silently orphans persisted data:

1. **Framework / BCL / Avalonia types.** `Color`, `Colors`, `SolidColorBrush`, `Color.FromRgb`,
   `SolidColorBrush.ColorProperty` are Avalonia. Only *our* prefixed identifier changes:
   `AccentColor → AccentColour`, never the bare `Color` type.

2. **Vendored library symbols.** e.g. `PackIconPhosphorIconsKind.Equalizer` — the icon-pack enum under
   `Avalonia/IconPacks…` keeps its spelling; a reference to it must too. (The vendored `Avalonia/` tree,
   the bundled `GStreamer.framework`, and `dist/` are never edited.)

3. **External protocol / element names in string literals.** GStreamer factory names
   (`"equalizer-10bands"`, `"eq"`), KDE kdeglobals keys (`"AccentColor="`) — these are other systems'
   names. Rename the C# identifier around them (`GStreamerEqualiserController`, `TryReadKdeAccentColour`)
   but leave the literal.

4. **Persisted keys and on-disk file names.** The DB settings key `Register<…>("Equalizer", …)`, the
   config section `EqualiserSettings.SectionName = "Equalizer"` + the matching `appsettings.json` key, and
   the user-data file `equalizer-presets.json` all stay as-is — existing installs have that string on disk;
   changing it loses their data. The class/property *around* the key goes British; the key value does not.

Litmus test: **would renaming it break a reference to code we don't control, or fail to match a byte
already written to disk / config / another process?** If yes, leave the spelling; rename only the
identifiers we own on our side of that boundary.

## When renaming an existing American name

It's a real refactor, not a find-replace — do all of:

1. Rename the type/member **and its file** (`git mv`), and the folder if it carries the namespace.
2. Update every reference, including `<see cref="…"/>` doc comments and XAML bindings/`x:Name`s.
3. Apply the exceptions above — a blanket regex will wrongly hit a vendored enum, a framework type, a
   quoted config/DB key, or a folder-in-a-quoted-csproj-path. Grep the *remaining* occurrences afterwards
   and classify each: ours (rename) vs. contract/vendored (revert).
4. **Build and run the affected tests** — the compiler catches vendored/framework misses; the
   settings-persistence and event-classification tests catch a broken persisted-key or event contract.
