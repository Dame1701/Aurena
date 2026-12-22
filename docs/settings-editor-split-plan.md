# Settings editor split — implementation plan

**Status:** planned, not started (written 2026-08-14)
**Goal:** "General Settings" has become a dump-all. Split it into several focused editors, mapped along the `SettingsSectionCategory` seam that already exists.

## Background: what's in "General Settings" today

One long scroll (`Aurena.UI/Editors/Settings/SettingsEditorView.axaml`), built from two things:

**A pinned "Library" panel** (host-owned, always first):
- **Media Scan** — analysis concurrency preset + core count
- **Indexing** — rebuild search index button
- **Backup** — auto-backup toggle, frequency, retention, manual backup/restore, saved-backups list

**Then every contributed `ISettingsSection`**, sorted by `SettingsSectionCategory` (`ISettingsSection.cs`):

| Section | Category | Holds |
|---|---|---|
| AcoustID (Albums plugin) | `Library` | AcoustID API key (track identification) |
| Remote Web | `Connectivity` | Port, HTTPS cert, CA email |
| Subsonic Server | `Connectivity` | Port, credentials, API key, streaming format |
| Scrobbling | `Connectivity` | ListenBrainz + Last.fm |
| Workflows | `Automation` | Finished-workflow history retention |
| AudioMuse AI | `Ai` | URL, provider, model, token, test |
| Assistant (MCP) | `Assistant` | Ollama URL, model, mix size, memory |
| SMTP Email | `Notifications` | Host, credentials, from address |

## Key finding that makes this cheap

The view-model→view mapping is already decentralised: every plugin registers its own section template (`RegisterDataTemplates`), host sections register via `HostSettingsSectionTemplates`, and sections carry their own `SettingsSectionCategory`. The host just collects `IEnumerable<ISettingsSection>` and sorts by category into **one** editor.

So the split is purely a **host-side re-bucketing**: instead of one editor rendering all categories, N editors each render the categories they own. **No plugin file changes at all** — every plugin section flows to the right editor automatically by its existing `Category`. Even `WorkflowsSettingsViewModel` (in the host) needs no move — its `Automation` category routes it.

## Target: 1 editor → 4, category-mapped

| New editor | `EditorName` | Owns categories | Contents |
|---|---|---|---|
| **Library** (repurposed Settings) | `Settings`* | `Library` | Pinned: Media Scan, Search Index, Backups + AcoustID section |
| **Servers & Sharing** | `Connectivity` | `Connectivity` | Remote Web, Subsonic, Scrobbling |
| **AI** | `Ai` | `Ai`, `Assistant` | AudioMuse, Assistant (MCP) |
| **General** (keeps gear icon) | `General` | `Automation`, `Notifications` | Workflows history, SMTP Email |

Every one of the 6 categories maps to exactly one editor, so the "host never names a plugin" rule holds — an editor says "I render `Connectivity` sections," never "I render Subsonic."

*Keep `EditorName="Settings"` for the Library editor so the persisted `Shell:LastSelectedEditorTab` still resolves (graceful — unknown names already fall back to the first editor anyway).

## Files

**New (`Aurena.UI/Editors/Settings/`):**
- `SettingsSectionEditorViewModel.cs` — abstract base: `EditorViewModel`, ctor takes `IEnumerable<ISettingsSection>` + owned categories; exposes filtered/sorted `Sections`; `InitialiseAsync` calls `Initialise()` on each. (The sort/filter logic lifted out of today's `SettingsEditorViewModel`.)
- `ConnectivityEditorViewModel.cs`, `AiEditorViewModel.cs`, `GeneralEditorViewModel.cs` — trivial subclasses: `Icon`/`FriendlyName`/`EditorName` + the category set.
- `SettingsSectionListView.axaml(.cs)` — `ReactiveUserControl<SettingsSectionEditorViewModel>`; the ScrollViewer + `ItemsControl ItemsSource="{Binding Sections}"` block (copied from today's `SettingsEditorView` lower half). One shared view; register it for all three concrete VM types (DataTemplate instantiates a fresh instance per VM — fine, binds via the base type).

**Repurposed:**
- `SettingsEditorViewModel.cs` → **Library editor**: derive from the new base owning `Library`, keep the three pinned VMs (Indexing/MediaScan/Backup). Rename to `LibraryEditorViewModel` (display "Library", `EditorName="Settings"`). Its `Sections` now filters to `Library` only.
- `SettingsEditorView.axaml` → `LibraryEditorView.axaml`: unchanged structure; the `ItemsControl` now naturally shows only the AcoustID section.

**Changed:**
- `Aurena.UI/Editors/ServiceCollectionExtensions.cs` — register the 3 new editors as `EditorViewModel` singletons, each passing `sp.GetServices<ISettingsSection>()`; repurpose the Settings registration to the Library editor.
- `Aurena.App/Hosts/EditorsHostView.axaml.cs` `RegisterEditorDataTemplates()` — add:
  ```
  RegisterTemplate(typeof(LibraryEditorViewModel),      typeof(LibraryEditorView));
  RegisterTemplate(typeof(ConnectivityEditorViewModel), typeof(SettingsSectionListView));
  RegisterTemplate(typeof(AiEditorViewModel),           typeof(SettingsSectionListView));
  RegisterTemplate(typeof(GeneralEditorViewModel),      typeof(SettingsSectionListView));
  ```

**Tests:**
- `Aurena.Tests/UI/SettingsEditorSectionOrderTests.cs` — retarget the sort assertions to the new base; add a test per editor asserting it exposes **only** its owned categories (e.g. `AiEditorViewModel` yields `Ai`+`Assistant`, excludes `Connectivity`). Red-first: assert filtering before implementing it.

## Suggested within-editor order & icons
- **Library**: Media Scan → AcoustID → Search Index → Backups. Icon: `Books` / `VinylRecord`.
- **Servers & Sharing**: Remote Web → Subsonic → Scrobbling. Icon: `ShareNetwork` / `Broadcast`.
- **AI**: AudioMuse → Assistant. Icon: `Sparkle` / `Robot`.
- **General**: Workflows → SMTP. Icon: `GearSix` (keeps the familiar gear).

(Order within an editor is still `Category` then type-name; to hand-tune, sort by a small explicit order — but the category order already gives the above.)

## Sequence
1. Extract `SettingsSectionEditorViewModel` base from current `SettingsEditorViewModel`; make Library derive from it (owns `Library`). Build + confirm Settings still works unchanged.
2. Add shared `SettingsSectionListView`.
3. Add the 3 concrete editor VMs + DI + template registrations.
4. Rename Settings→Library (VM + view + `FriendlyName`), pick icons.
5. Update/extend tests (red-first on the per-editor filtering).
6. Manual check: 4 icons in the bar, each editor shows only its sections, empty editors (if a plugin absent) render nothing gracefully.

## Notes
- **Net icons:** +3 (one existing gear slot repurposed). Bar goes ~10→13.
- **Zero plugin changes**, zero event/persistence changes.
- **Risk:** low — mechanically it's lifting one editor's filter into a base and fanning out categories. The only behavioural change users see is which tab a section lives under.
- Editors are shown as an icon-only vertical bar (`EditorsHostView.axaml`), one icon per `EditorViewModel`, tooltip = `FriendlyName`.

## Alternatives if you want fewer icons
- Fold `General` into `Servers & Sharing` (SMTP is coupled to Remote Web's CA-email anyway) and move Workflows history into the Workflows hub — but that hub is a canvas view with no settings panel, so it's more work than it sounds. The 4-editor split is the recommended default.
- Keep one Settings editor but add internal category tabs/headers — no new icons, but a new sub-navigation UI to build.
