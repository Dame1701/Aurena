# NAS Media-Pool Support — Implementation Plan (Phases 2–6)

> Self-contained plan. Phase 0–1 (the OS secret store) is **merged** (PR #97). This document
> covers the remaining work to let a media pool live on a network share (SMB/NFS) that Aurena
> mounts itself. Written to survive a context reset — everything needed to execute is here.

## Context & goal

Today a `MediaPool` is a local directory: a `RootPath` string resolved with `System.IO`
(`Directory`, `Path`). The library scan walks each pool's tree and dispatches files to consumers.
We want a pool to be able to point at a **NAS share over SMB or NFS**, with Aurena **mounting the
share itself** using credentials from the OS secret store. Damien has no NAS hardware, so the
design must be testable with a Samba-in-Docker container, disk images, and fakes.

The single assumption that NAS support breaks is **"a path either exists and is valid, or it's
broken."** A network pool can be *offline* (laptop off the LAN, NAS asleep) without being *wrong*.
That reachability-vs-validity distinction — not any protocol detail — is the core of the work.

### Decisions already taken (with Damien)

- **App-managed mounting** (not just consuming OS-mounted shares). User enters connection details +
  credentials; Aurena mounts/unmounts.
- **Protocols: SMB/CIFS + NFS.** (AFP dead; FTP/SFTP/WebDAV out of scope for now.)
- **Credentials via `ISecretStore`** (already merged) — never in the pool row or settings JSON.
- **UI:** a pool **type selector** using the same toggle-button pattern as the encoding-profiles
  editor (`ToggleRadioButton` group + `AnimatedHeightContentControl` swapping a per-type child VM),
  with shared controls (Name, Default) and a per-type body.
- **The existing local pool is named "Local Folder"** — the default type, behaviour unchanged.

## Current state (anchors — verify before editing)

- **`Aurena.Core/Models/MediaPool.cs`** — `MediaPoolId Id`, `string RootPath`, `bool ScanFiles`,
  `bool? AnalyseLoudness`, `string Name`, `bool IsDefault`. `ToAbsolute`/`ToRelative` delegate to
  `FileUtilities` (`Aurena.Core/FileUtilities.cs`).
- **`Aurena.Core/IMediaPoolService.cs`** — `GetAllAsync`, `GetById`, `ResolvePath(ITrack)`,
  `Resolve(id, rel)`, `ToRelative(id, abs)`, `AddAsync(name, rootPath, isDefault)`, `UpdateAsync`,
  `DeleteAsync`, `SetDefaultAsync`. Impl `Aurena.Infrastructure/Data/Services/MediaPoolService.cs`
  is a singleton `WriteGatedCache` over `IMediaPoolRepository`; publishes `MediaPoolsChangedEvent`.
- **Tracks store `MediaPoolId` + pool-relative `FilePath`** (`IFileTrack`); absolute paths are only
  ever produced at point of use by `Resolve`. **This is what lets a changing mount point not
  invalidate stored tracks** — we re-resolve against the current mount.
- **Scan:** `Aurena.UI/MediaScanCoordinator.cs` (`public sealed`, triggered — *not* a
  `FileSystemWatcher`). `RunScanAsync` filters pools with **`.Where(p => Directory.Exists(p.RootPath))`
  (line ~102)** — the offline-pool gap. `ScanTreeAsync` walks with `Directory.GetFiles/GetDirectories`
  wrapped in `SafeEnumerate` (records + skips inaccessible dirs — already fault-tolerant).
- **Editor:** `Aurena.UI/Editors/MediaPools/MediaPoolsEditorViewModel.cs` + `…View.axaml`. Validates
  a path with `Directory.Exists` (binary valid/invalid), overlap detection, folder browse. UI row
  model `Aurena.UI/MediaPoolItem.cs`.
- **Platform-selected service pattern to copy for the mounter:**
  `Plugins/Feature/AudioTransformation.Plugin/CdRipper/` — `IDiscService` with `LinuxDiscService`
  (real) / `NullDiscService` (throws `PlatformNotSupportedException`), chosen in
  `ServiceCollectionExtensions` by `OperatingSystem.IsLinux()`. Also `IWifiService` (Kiosk) picks a
  fake under `AppEnvironment.IsTestMode`.
- **Toggle-selector UI pattern to copy:**
  `Plugins/Feature/AudioTransformation.Plugin/Encoding/EncodingProfilesEditorView.axaml` — an
  `ItemsControl` of `common:ToggleRadioButton` (GroupName) bound to format items, plus
  `common:AnimatedHeightContentControl Content="{CompiledBinding CurrentSettings}"` swapping a
  format-specific child VM.
- **Secret store (merged):** `Aurena.Core/Security/ISecretStore.cs` — `Get/Set/Delete(key)`. Keychain
  entries are namespaced `aurena:<key>`. Plugin/host key constants in `*SecretKeys` classes.
- **EF/migrations:** per-context; `MediaPool` maps to `Aud_MediaPool`
  (`…/EntityConfiguration/MediaPoolEntityConfiguration.cs`); new columns backfill via
  `HasDefaultValue` (see `ScanFiles`). Migrations under `Aurena.Infrastructure/Data/Migrations/`.

## Architecture

### Stable identity vs mount point (the crux)

- A network pool's **identity is its descriptor** (protocol + host + share/export + optional
  username + a secret *reference*), never the mount point. macOS may mount `//nas/music` at
  `/Volumes/music` one day and `/Volumes/music-1` the next.
- **`RootPath` becomes the *resolved runtime location*.** For a Local Folder pool it's the
  user-chosen directory (as today). For a network pool it's the **current mount point**, filled in
  at activation by the mounter and cleared when unmounted. Path resolution (`Resolve`/`ToRelative`)
  is unchanged — it just resolves against wherever the share is mounted now.
- Because tracks are stored pool-relative, a remount to a different point needs **no data changes**.

### Two seams

1. **`IPoolStorage`** (new, `Aurena.Core` abstraction; impl in Infrastructure) — wraps the
   filesystem operations the scanner/editor use: `Exists(path)`, `EnumerateFiles`,
   `EnumerateDirectories`, `OpenRead`, and a `Reachability` probe. Replaces the scattered direct
   `Directory`/`Path` calls **at the pool boundary** (scanner, editor validation). This is a
   *refactor that moves calls behind a seam*, which makes offline behaviour and network access
   **unit-testable with a fake** (per CLAUDE.md: prefer a change that reshapes over one that only
   adds). Playback path resolution already goes through `IMediaPoolService.Resolve`, so it's
   unaffected.
2. **`IShareMounter`** (new, platform-selected like `IDiscService`) —
   `Task<MountResult> MountAsync(PoolMountDescriptor, CancellationToken)` returning the mount point,
   and `Task UnmountAsync(...)`. Per-OS impls; a `NullShareMounter` (or unsupported-throwing) where
   not implemented yet. Credentials fetched from `ISecretStore` inside the mounter, never passed
   around in the descriptor.

### Reachability state

Add a pool status the UI and scanner understand:
`Online` (mounted/reachable) · `Offline` (network pool, not currently reachable — *preserved*, scan
*deferred*) · `Unconfigured/Invalid` (Local Folder pointing nowhere — the only true error).
Publish a `MediaPoolReachabilityChangedEvent` when a pool comes online so a deferred scan can fire.

### Data model

`MediaPool` gains:
- `PoolKind Kind` (`LocalFolder` | `Smb` | `Nfs`) — enum, backfills to `LocalFolder`.
- Network descriptor fields (nullable, only for network kinds): `Host`, `ShareOrExport`,
  `Username`, and a `SecretRef` (the `ISecretStore` key for the password; the password itself is
  never a column). Consider a small owned/JSON `PoolConnection` value rather than five loose
  columns — but flat nullable columns are simplest for EF + migration backfill; **recommend flat
  columns** to match the existing table style.
- `RootPath` semantics documented as "resolved mount point for network kinds; user folder for
  local."

Migration: add columns with `HasDefaultValue` (Kind → `LocalFolder`, others null). Existing local
pools are untouched and keep working.

## Phases

Each phase is independently shippable, red-first tested, and its own PR. Order matters: 2 → 3 → 4 →
5 → 6.

### Phase 2 — Storage seam + reachability (refactor, no user-visible feature) — ✅ DONE (uncommitted)

**As built (2026-08-15):** `Aurena.Core/MediaLibrary/PoolReachability.cs` (`Online`/`Offline`/`Invalid`) +
`IPoolStorage.cs` (`ProbeReachability`, `EnumerateFiles`, `EnumerateDirectories`); impl
`Aurena.Infrastructure/Data/Services/FileSystemPoolStorage.cs` (thin `Directory.*` wrapper; exists→Online
else→Invalid — network kinds don't exist yet so it never returns Offline in production), registered singleton
in `AurenaDataServiceCollectionExtensions`. `MediaScanCoordinator` gained an `IPoolStorage` ctor param;
the `Directory.Exists` filter is replaced by a reachability partition (Online walks / Offline preserved+deferred,
logged, no error / Invalid surfaces an error naming the pool); walk + count enumeration now go through the seam.
Red-first tests added to `MediaScanCoordinatorTests` (offline preserved+deferred, invalid errored) via a
`FakePoolStorage` — confirmed red then green. Full suite 735 pass.
**Scope trims (deliberate):** (1) `MediaPoolReachabilityChangedEvent` **deferred to Phase 4** — nothing changes
reachability at runtime until the mounter exists, so an event with no publisher/subscriber would be dead
surface. (2) Editor validation **not** routed through the seam here — the editor is rebuilt in Phase 3, so
routing it now then again is churn; fold it in there. `OpenRead` left off the seam (no caller yet).

- Extract **`IPoolStorage`** and route `MediaScanCoordinator` (the `Directory.Exists` filter at
  line ~102 and the `SafeEnumerate` walk) through it. A local-filesystem impl preserves today's
  behaviour exactly.
- Add the **reachability state** + `MediaPoolReachabilityChangedEvent`. Change the scan filter from
  "drop pools where `Directory.Exists` is false" to "skip *offline network* pools (defer), still
  error on an *invalid local* pool." A Local Folder pointing nowhere behaves as today.
- **Tests (red-first):** a fake `IPoolStorage` that reports "offline now" — assert an offline pool
  is preserved and its scan deferred (not dropped as an error); assert a reachable pool scans as
  before. Local Folder invalid path still surfaces the existing warning.
- **Files:** new `Aurena.Core/…/IPoolStorage.cs` (+ Infra impl); edit `MediaScanCoordinator.cs`;
  new event in `Aurena.Core/Events/`. No schema change.

### Phase 3 — `PoolKind` + "Local Folder" naming + type-selector UI shell (Local wired only) — ✅ DONE (uncommitted → committed on `feature/nas-media-pools`)

**As built (2026-08-15).** *3a (commit "PoolKind on MediaPool + migration"):* `PoolKind` enum
(`LocalFolder`/`Smb`/`Nfs`) in `Aurena.Core/Models`; `MediaPool.Kind` persisted **by name** via
`HasConversion<string>().HasDefaultValue(LocalFolder).ValueGeneratedNever()` — the `ValueGeneratedNever` is
load-bearing (without it `HasDefaultValue` makes Kind store-generated and a non-default kind is dropped back to
the default on insert; a red round-trip test caught this). Migration `AddMediaPoolKind` backfills existing rows.
**Compiled model regenerated** (`EfTooling=true dotnet ef dbcontext optimize … --startup-project
Aurena.Infrastructure … --output-dir Data/CompiledModels`) — the runtime/tests bind the compiled model, so the
column is invisible until regen. Tests: Kind round-trips; a raw pre-column row backfills to LocalFolder.
*3b (commit "type-selector UI shell"):* editor gains a `ToggleRadioButton` strip (Local Folder / SMB / NFS)
driving an `AnimatedHeightContentControl` bound to `CurrentSettings`, mirroring `EncodingProfilesEditorView`.
New `PoolTypeSettingsViewModel` base + `LocalPoolSettingsViewModel` (owns RootPath + Browse, moved out of the
editor; single reused instance so kind round-trips keep the typed path) + `UnavailablePoolTypeViewModel`
placeholder for the not-yet-wired network kinds + `PoolKindSelectorItemViewModel`. Child views registered in
`EditorsHostView.RegisterEditorDataTemplates`. `MediaPoolItem` carries `Kind`; Save gated to `LocalFolder`.
Tests: selector swaps `CurrentSettings`, toggling a kind item drives `SelectedKind` + syncs strip.
**⚠ Not visually verified** — build + VM tests only; run the app to eyeball the selector before Phase 4.

- Add `PoolKind` to the model + migration (backfill `LocalFolder`). Extend `IMediaPoolService.AddAsync`
  / `UpdateAsync` and `MediaPoolItem` to carry kind (+ placeholder descriptor fields).
- Build the editor **type selector** (toggle buttons) and an `AnimatedHeightContentControl` swapping
  a per-type child VM — **only `LocalPoolSettingsViewModel` wired** (today's folder + Browse controls
  moved into it). Shared: Name, Default. This lands the UX with just the existing behaviour behind it,
  provable immediately.
- **Tests:** migration backfills existing rows to `LocalFolder`; a Local pool round-trips through the
  new Add/Update path unchanged; selecting a type swaps the child VM.
- **Files:** `MediaPool.cs`, entity config + new migration, `IMediaPoolService`/`MediaPoolService`,
  `MediaPoolItem.cs`, `MediaPoolsEditorViewModel.cs` + `View.axaml`, new `LocalPoolSettingsViewModel`
  (+ view). Mirror `EncodingProfilesEditorView.axaml`.

### Phase 4 — Network descriptor + `IShareMounter` (macOS SMB → NFS) — ✅ DONE (committed on `feature/nas-media-pools`)

**As built (2026-08-15), three commits.** *4a:* `MediaPool` gains `Host`/`ShareOrExport`/`Username` nullable
columns (migration + compiled-model regen). **No `SecretRef` column** — the password key is *derived* from the
pool id via `PoolSecretKeys.Password(id)` (`pool.<id>.password`), so the row carries no secret reference.
`FileSystemPoolStorage.ProbeReachability` is now Kind-aware: missing RootPath ⇒ Offline for a network pool,
Invalid for local. *4b/4d:* `IShareMounter` + `PoolMountDescriptor` + `MountResult` (Core, platform-selected
like `IDiscService`); `NullShareMounter` (reports unsupported, never throws); `MediaPoolReachabilityChangedEvent`
(integration notification). `IMediaPoolService.SetRuntimeRootPathAsync` overlays a network pool's **current
mount point** onto `RootPath` at read time via a `ConcurrentDictionary` in `MediaPoolService` — **not persisted**
(mount points are transient; the descriptor is identity), reload-safe, so scan+playback resolve against wherever
it's mounted now and a remount needs no data change. `MediaPoolMountCoordinator` (hosted service) mounts network
pools at startup → sets RootPath → publishes reachability (Online/Offline) → unmounts at shutdown.
`DeferredPoolScanTrigger` (host) subscribes to reachability and, on Online, runs a scan scoped to that pool —
**awaited on the bus's serial queue** (not fire-and-forget, so it doesn't trip the serialization guard; the
coordinator self-guards re-entrancy). *4c:* `MacShareMounter` — SMB via `mount_smbfs -N //user:pass@host/share`,
NFS via `mount -t nfs -o resvport,nolocks host:/export`, mounted under `AurenaPaths.MountsDirectory/<poolId>`;
password from `ISecretStore`, only ever inside the mount URL. Command/URL building factored into **pure static
methods** (`BuildSmbUrl`/`BuildSmbMount`/`BuildNfsMount`) so escaping + arg order are unit-tested without hardware.
757 tests pass (all mock/pure; **no real mount was executed**). **Reacting to a network pool being added/edited
at runtime is deferred to Phase 5** (nothing creates one until the SMB/NFS editor VMs exist), as is opt-in
Samba-in-Docker integration testing of the real mounter.

- Add the descriptor fields + `SecretRef` (password stored via `ISecretStore` under a per-pool key,
  e.g. `pool.<id>.password`). Persist the descriptor; never the password.
- **`IShareMounter`** platform-selected like `IDiscService`. **macOS impl first** (Damien's box):
  SMB via `mount_smbfs`/`open smb://…` semantics, NFS via `mount -t nfs`. Mount on pool activation
  (startup + when a network pool is added/edited); unmount on shutdown. Fill the pool's runtime
  `RootPath` with the mount point; set reachability `Online`. On mount failure → `Offline`, scan
  deferred, error surfaced in the editor.
- Credentials read from `ISecretStore` inside the mounter.
- **Tests:** mock `IShareMounter` for orchestration (activation → RootPath set → reachability event →
  deferred scan fires). macOS mounter itself is integration-tested opt-in (see Testing).
- **Files:** model + migration (descriptor cols), `Aurena.Core` mounter abstraction + descriptor,
  macOS impl + `NullShareMounter`, DI selection in the appropriate `ServiceCollectionExtensions`,
  activation hook (a hosted service, like `MediaPoolServiceInitializer`), reachability wiring.

### Phase 5 — SMB/NFS child VMs + Test-connection (editor) — ✅ DONE (committed on `feature/nas-media-pools`)

**As built (2026-08-15), one commit.** `NetworkPoolSettingsViewModel` base (Host + ShareOrExport + `IsComplete`
gate + Test-connection, carries a `PoolId` the editor sets) with `SmbPoolSettingsViewModel` (adds Username +
Password + reveal-toggle) and `NfsPoolSettingsViewModel` (host + export only). Views mirror the SMTP
reveal-toggle pattern. The `UnavailablePoolTypeViewModel` placeholder is **deleted** — the selector now swaps to
the real bodies. Editor Save is un-gated for a complete network descriptor via a **switched observable**
(`WhenAnyValue(CurrentSettings).Select(body → net.WhenAnyValue(IsComplete)).Switch()`) folded into a 5-way
`CombineLatest`. Saving a network pool persists the descriptor through a new
**`IMediaPoolService.AddAsync(MediaPool)`** overload (respects the editor-generated Id so the secret can be keyed
before the row exists) and writes the password to `ISecretStore` under `PoolSecretKeys.Password(id)` — **blank
password keeps the stored one**; delete clears the secret. Test-connection mounts→unmounts (a check, not an
activation), stashing the typed password first so the mounter can read it. `MediaPoolMountCoordinator` now
**reconciles on `MediaPoolsChangedEvent`** (subscribes at startup): mounts a newly-added pool, unmounts a removed
one, remounts one whose descriptor changed (tracks each mount's `PoolMountDescriptor` via record equality to
detect edits; a password-only edit doesn't remount — re-test covers it). 763 tests pass (mock/pure — **still no
real mount executed**). Editor commands awaited in tests via `((ReactiveCommand<Unit,Unit>)cmd).Execute()`.
**Known gap:** the editor's `AddCommand` always creates a *local* draft then the user toggles type; there's no
"add SMB directly" affordance — fine, toggling works. **⚠ Not visually verified — run the app.**

- `SmbPoolSettingsViewModel` (host, share, username, password, optional domain) and
  `NfsPoolSettingsViewModel` (host, export) child VMs + views, slotted into the type selector.
  Password field uses the **reveal-toggle pattern** already established (Phase 1 work).
- **Test-connection** button: mount + list to prove it works, report success/failure inline.
- **Tests:** VM validation (required fields), Test-connection success/failure paths against a mock
  mounter.
- **Files:** two child VMs + views, editor wiring, reuse reveal-toggle pattern.

### Phase 6 — Windows + Linux mounters — ✅ DONE (committed on `feature/nas-media-pools`)

**As built (2026-08-15), one commit.** Shared `ProcessExecution.RunAsync` extracted (deadlock-safe dual-pipe
read); all three mounters route through it (macOS no longer carries its own copy). `WindowsShareMounter`: SMB
authenticates the UNC via `net use` and returns `\\host\share` as RootPath (no mount point); NFS maps the export
to the first free drive letter (Z→F) via Client for NFS; unmount splits on UNC-vs-drive. `LinuxShareMounter`:
SMB `mount -t cifs`, NFS `mount -t nfs`, mounted under `AurenaPaths.MountsDirectory` (chose explicit mount over
`gio mount` because gio can't drop the share at a fixed path the scanner walks — noted the root/CAP_SYS_ADMIN
caveat). DI now selects Mac/Windows/Linux/Null. Pure arg-builders unit-tested (17 mounter-builder tests total).
775 tests pass. **On-OS verification of the real mounts is a follow-up** (same "untestable-on-this-Mac"
situation as `WindowsDiscService`).

> **Feature status:** all six phases (2–6) complete and committed on `feature/nas-media-pools` (unpushed, no PR).
> **Remaining before "done":** (1) **run the app** to visually verify the Media-Pools editor (3b shell + Phase 5
> SMB/NFS forms) — never eyeballed; (2) **real-hardware verification** — no actual mount has ever executed;
> exercise the macOS mounter against Samba-in-Docker behind an opt-in `AURENA_NAS_TESTS` trait; (3) Windows/Linux
> mounts verified on those OSes.

- `WindowsShareMounter` (`WNetAddConnection2`/UNC — often no drive letter needed) and
  `LinuxShareMounter` (`gio mount` userspace preferred, or `mount.cifs`/`mount -t nfs`). Same
  seam; selected per-OS. Mock/fake-tested here; verified on those OSes later (same
  "untestable-on-this-Mac" situation as `WindowsDiscService`).

## Testing without NAS hardware

- **Real SMB:** Samba in Docker (`ghcr.io/servercontainers/samba` or `dperson/samba`) → a genuine
  share on `localhost`; mount with `mount_smbfs //user@localhost/share /Volumes/test`. Exercises real
  protocol/auth/latency. Gate behind an opt-in trait (like `RealDiscRipTests` /
  `AURENA_SECRET_TESTS`), e.g. `AURENA_NAS_TESTS=1`, so CI isn't gated on Docker.
- **Mount/unmount lifecycle:** `hdiutil create`/`attach`/`detach` disk images → a reproducible
  "pool went offline mid-scan" test.
- **Bulk logic:** fake `IPoolStorage` ("you're offline now") + mock `IShareMounter`. Covers the vast
  majority of behaviour as fast unit tests.

## Risks / watch-items

- **Blocking calls on network paths:** `Directory.Exists`/enumeration can hang on a dead share. Keep
  them off the UI thread (scan already offloads via `Task.Run`; editor validation already throttles
  off-thread) and time-box reachability probes.
- **macOS Keychain prompts for unsigned dev builds** when the mounter reads a credential — a signed
  release stores the ACL once. Note for manual testing so a prompt isn't mistaken for a bug.
- **Mount point stability:** never persist the mount point as identity; always re-resolve. Guard
  against a stale `RootPath` from a previous run pointing at a now-unmounted location.
- **Overlap detection** (`MediaPoolsEditorViewModel.FindOverlappingPoolName`) is currently pure
  local-path string logic — decide whether two network pools on the same share count as overlapping
  (probably by descriptor equality, not resolved path).
- **Linux libsecret / headless:** the mounter's credential read depends on the same Secret Service
  caveat noted in Phase 0–1; fine for a desktop session.

## Definition of done (whole feature)

A user can add an SMB or NFS pool by entering host/share + credentials, Aurena mounts it, scans it,
plays from it, survives a remount to a different mount point, preserves the pool (not errors) when the
share is offline and auto-scans it when it returns — with the password only ever in the OS credential
store. Local Folder pools are unchanged throughout.
