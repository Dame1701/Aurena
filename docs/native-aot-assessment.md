# Native AOT readiness — measured assessment

> **Status: ASSESSMENT ONLY (2026-09-12). Nothing here is built.** This is a measurement of what stands
> between Aurena and a pure Native-AOT build, taken by temporarily re-enabling the readiness analyzers that
> `Directory.Build.props` silences. No code was changed to produce it and the analyzers are off again.

**Headline:** the work is **638 analyzer warnings**, but the count is misleading in both directions. About 90%
of it is mechanical grind on three causes. The ~10 warnings that actually decide whether pure AOT is
*reachable* sit under the plugin architecture, and an unannotated dependency can contribute **zero**
warnings while still being a hard blocker — Lucene.Net is one, and is unexamined by the analyzer entirely.

**Two findings worth reading before planning anything:** §8 rejects native ABI plugins as a way to keep
drop-in deployment, and §9 establishes that DI needs no redesign — only 2 of the 638 warnings touch it.

---

## 1. Reproducing the measurement

`Directory.Build.props` sets `EnableAotAnalyzer` / `EnableTrimAnalyzer` / `EnableSingleFileAnalyzer` to
`false` — every project already sets `IsAotCompatible=true`, which would otherwise turn these on, but we ship
ReadyToRun only, so the warnings are noise today. Flip the three to `true` and build:

```
dotnet build Aurena.sln -c Debug
```

The vendored trees under `Avalonia/` are shielded by `Avalonia/Directory.Build.props` (which halts MSBuild's
upward discovery), so they never see the flip — **0 of the 638 IL warnings come from vendored or sibling
code.** Every one is ours. Note that those trees *do* emit a few hundred ordinary `CS` warnings under their
own conventions; don't confuse the two when counting.

## 2. The tally

| Cause | Warnings | Share |
|---|---:|---:|
| ReactiveUI `WhenAnyValue` / `WhenActivated` (expression trees) | 324 | 51% |
| `System.Text.Json` reflection-based paths | 164 | 26% |
| EF Core | 110 | 17% |
| Smart-playlist dynamic query building | 18 | 3% |
| Runtime assembly loading & type discovery | 8 | 1% |
| `DynamicallyAccessedMembers` mismatches (IL2072/2090/2062) | 8 | 1% |
| `IQueryable` rebinding | 4 | <1% |
| `Assembly.Location` under single-file (IL3000) | 2 | <1% |

By code: 480 × IL2026, 144 × IL3050, 4 × IL2072, 4 × IL2060, 2 × IL3000, 2 × IL2090, 2 × IL2062.

By project:

| Project | Warnings |
|---|---:|
| `Aurena.Infrastructure` | 138 |
| `Aurena` | 100 |
| `Albums.Plugin` | 100 |
| `Playlists.Plugin` | 74 |
| `AudioTransformation.Plugin` | 66 |
| `Aurena.UI` | 42 |
| `Aurena.Workflow` | 28 |
| `RetroFormats.Plugin` | 24 |
| `Podcast.Plugin` | 24 |
| `Jukebox.Plugin` | 14 |
| `Scrobbling.Plugin` | 12 |
| `Kiosk.Plugin` | 10 |
| `Aurena.Workflow.Abstractions` | 4 |
| `RemoteWeb.Plugin` | 2 |

Worst single files: `MediaPoolEntityConfiguration.cs` (56), `CompiledModels/MediaPoolEntityType.cs` (56),
`PlaylistsEditorViewModel.cs` (32), `RipperPluginViewModel.cs` (26), `MediaPluginsHostViewModel.cs` (20),
`MediaPoolsEditorViewModel.cs` (20).

---

## 3. The blocker that actually decides this

**Runtime assembly loading — 8 warnings, and the only ones that are not a matter of effort.**

| Site | Call |
|---|---|
| `Aurena.App/Plugins/PluginManager.cs:54` | `Assembly.LoadFrom(string)` |
| `Aurena.Workflow/Execution/WorkflowNodeDiscovery.cs:70` | `Assembly.GetReferencedAssemblies()` |
| (same two files) | `Assembly.GetTypes()` ×4 |

Native AOT has no JIT. An assembly that is not linked at build time cannot be loaded at run time — there is no
mitigation, no annotation, and no source generator that changes this. `PluginManager` enumerates
`plugins/<name>/<name>.dll`, calls `Assembly.LoadFrom`, finds the single `IPluginRegistration` via
`GetTypes()`, and instantiates it with `Activator.CreateInstance`. That is precisely the pattern AOT forbids,
and it is the mechanism the whole plugin model rests on.

Going AOT means:

- every plugin becomes a static `ProjectReference` from the host;
- registration moves from runtime discovery to compile time (a source generator over the existing markers,
  in the same spirit as the reflection-based `NodeIdentity` node discovery it would replace);
- **"a plugin's absence removes functionality, never correctness"** (CLAUDE.md) becomes a *build-time*
  property rather than a deploy-time one. Dropping a DLL into a folder stops being a thing you can do.

That last point is a change to the architecture's spine, not a build setting. It is the decision to take
first, because everything in §4 is wasted effort if the answer is "we keep drop-in plugins".

## 4. The tractable 90%

Ordered by effort-to-value, not by size.

**`Assembly.Location` (2) — already handled; needs a suppression, not a fix.**
`Plugins/Core/RemoteWeb.Plugin/RemoteWebService.cs:201` reads `Assembly.Location`, which IL3000 flags because
it returns `""` under single-file publish. The code **already** guards for exactly that and falls back to
`AppContext.BaseDirectory`, with a comment saying so. The analyzer cannot see the guard. The correct action is
a localised `#pragma warning disable IL3000` (or `[UnconditionalSuppressMessage]`) citing the existing
fallback — **do not "fix" this call site**, it is correct as written.

**`System.Text.Json` (164).** The pattern is already established — there are 10+ `JsonSerializerContext`s in
the tree (`SkinJsonContext`, `SecretVaultJsonContext`, `SubsonicResponse`, `SmartPlaylistJsonContext`,
`RemoteWebJsonContext`, …). What remains is the calls that still go through reflection:
`JsonSerializer.Serialize<T>(value, options)`, `Deserialize<T>(string, options)`,
`JsonSerializerOptions.Default`, and `JsonArray.Add<T>`. Mechanical, low-risk, testable, and it can be done
incrementally today with no architectural commitment. **This is the work to start with regardless of the §3
decision** — it is a correctness improvement for trimming either way.

**EF Core (110).** EF has never been fully AOT-compatible, but the tooling now offers a path — `dotnet ef
dbcontext optimize` accepts both `--precompile-queries` and `--nativeaot` (the latter still marked
experimental). Aurena is already halfway: a compiled model exists under
`Aurena.Infrastructure/Data/CompiledModels/`, and the memory notes it must be regenerated after any
`MediaPool` column change. Adding the two flags to that existing step is the natural next move. Treat
"experimental" seriously — this needs runtime verification per context, and there are 9 of them
(`AurenaContext` plus `Album`, `Playlist`, `Podcast`, `Jukebox`, `Retro`, `Scrobble`, `EncodingProfile` and
`WorkflowEngine`).

**Smart-playlist dynamic queries (18).** `Playlists.Plugin/SmartPlaylists/QueryTranslator.cs:31` and
`SmartPlaylistEngine.cs:216` build queries with `MethodInfo.MakeGenericMethod`, plus
`Expression.Property`/`Expression.Lambda`. This is genuinely dynamic code generation — the one cluster that
needs a redesign rather than an annotation: either a closed set of pre-generated instantiations, or a
non-generic translator. Smallest count, highest per-warning difficulty.

**ReactiveUI (324) — read §5 before planning this.**

## 5. Correction: ReactiveUI 24 does not fix the ReactiveUI warnings

This is worth stating plainly because it inverts the obvious assumption.

ReactiveUI 24 drops `System.Reactive` (49 `Requires*`/DAM annotations) for its own
`ReactiveUI.Primitives` stack, which has **0**. That is a real improvement and it removes Rx itself as a
blocker.

But **`ReactiveUI.Core` 24.2.0 still carries 44 `Requires*` annotations**, and all 324 warnings here come from
`ReactiveUI.WhenAnyMixin.WhenAnyValue<…>(TSender, Expression<Func<…>>)` and `ViewForMixins.WhenActivated` —
which remain expression-tree-and-reflection based in v24. Upgrading ReactiveUI changes this number by
approximately nothing.

Clearing the 324 needs `ReactiveUI.SourceGenerators` (3.2.0), which is a **second** migration across the same
files. So the sequence is two passes over the same ~115 files, not one:

1. ReactiveUI 23 → 24: rewrite `Unit`→`RxVoid`, `CompositeDisposable`→`MultipleDisposable`,
   `IScheduler`→`ISequencer`, `Subject<T>`→`Signal<T>`, and the renamed operators (`Catch`→`Recover`,
   `Amb`→`Race`, `Zip`→`Pair`, `Publish`/`RefCount`→`AutoShare`/`AutoConnect`). No compatibility shim exists —
   the whole `ReactiveUI.*` package family was checked.
2. Then source generators, to remove the expression-tree `WhenAnyValue` that survives step 1.

Details of the v24 rename surface are in the `Directory.Packages.props` comment at the `ReactiveUI` pin.

## 6. What the 638 does not show

**Unannotated dependencies produce no warnings no matter how AOT-hostile they are.** The analyzer only sees
what a library has declared. Two to check before committing to any of this:

- **Lucene.Net 4.8.0-beta00018 — confirmed risk.** Decompiled: **0 annotations, 11 reflection sites**
  (`Activator.CreateInstance` / `GetTypes` / `MakeGenericType` / `Assembly.Load`). Its codec and SPI
  discovery resolves types at run time. It contributes **0** of the 638 and backs the search index, so a
  failure mode here is silent and late. Verify this before anything else — it could be decisive on its own.
- **gstreamer-sharp-netcore 0.0.8 — unverified.** The decompile produced no output, so there is *no* result
  here, positive or negative. Not checked, not cleared.

Two that came back clean and can be set aside:

- **Avalonia 12.1.2** — 0 IL warnings. Avalonia has done this work.
- **SimpleInjector** — 0 warnings because **it is not referenced anywhere in Aurena**. The
  `PackageVersion` entry in `Directory.Packages.props` is dead (the real consumer is the
  `nostalgic-player-aurena` sibling repo, which resolves from its own props). Worth deleting on its own
  merits.

## 7. Suggested order

1. **Decide §3 first** — are drop-in plugins negotiable? Everything below is wasted if not.
2. Verify Lucene.Net (§6). Possibly decisive.
3. Suppress the two IL3000s (already-correct code, §4).
4. `System.Text.Json` contexts. Safe, incremental, valuable regardless of the AOT outcome.
5. EF Core `--precompile-queries` / `--nativeaot` on the existing compiled-model step.
6. ReactiveUI 23 → 24 (see the pin comment for the rename surface).
7. `ReactiveUI.SourceGenerators`.
8. Smart-playlist query translator redesign.
9. Plugin statics + generated registration.

Steps 3–5 are worth doing on their own merits — they improve trimming and startup and commit to nothing.
Steps 6–9 only pay off if step 1 says yes.

---

## 8. Considered and rejected: native ABI plugins

**The idea.** Keep drop-in plugins under AOT by making each plugin a *native* shared library behind a stable
C ABI, rather than a managed assembly. The host `dlopen`s it instead of `Assembly.LoadFrom`-ing it, which
sidesteps §3 entirely.

**The mechanism is real and would work.** Each plugin builds with `<PublishAot>true</PublishAot>` +
`<NativeLib>Shared</NativeLib>` into a `.dylib`/`.so`/`.dll`, exporting entry points via
`[UnmanagedCallersOnly(EntryPoint = "aurena_plugin_init")]`. The host resolves them with
`NativeLibrary.Load` → `NativeLibrary.GetExport` → `delegate* unmanaged<…>`. That is *native* loading, not
managed assembly loading, so it is legal under Native AOT. It is how CLAP, VST and LV2 plugins work.

**Why it is rejected for the plugin model.** A C ABI carries blittable data only — primitives, pointers,
UTF-8 spans, blittable structs, function pointers. No managed object crosses it. Every current contribution
point passes managed objects:

| Contract point | What crosses today | Survives a C ABI? |
|---|---|---|
| `RegisterServices(IServiceCollection)` | live DI container | No |
| `persistence.Register<AlbumSortChangedEvent>(…)` | generic type args + lambdas | No |
| `RegisterDataTemplates(DataTemplates)` | live Avalonia objects — **all 11 plugins** | No |
| Message bus | `AppEvent` graphs, `ImmutableArray<T>`, `TrackCollectionSnapshot` | No |
| EF Core | 7 `DbContext`s sharing **one SQLite file** + `IUnitOfWork<TContext>` | No |

This would not be *adding an ABI* to the existing contract; it would be replacing the contract with a
serialization boundary. Plugin ViewModels become remote proxies, bus events become serialized messages, and
each `DbContext` needs its own connection plus cross-runtime transaction coordination.

**It also does not give back the same drop-in capability.** Drop-in *deployment* survives — you can still copy
a file into a folder. Drop-in *extensibility* does not. Over an ABI a plugin can only contribute capabilities
the ABI explicitly enumerates, so every new kind of contribution needs an ABI revision, and once third parties
ship against it the ABI cannot change. That rigidity is the point of an ABI and also its permanent cost. The
current model lets a plugin contribute anything expressible in C#; an ABI reduces it to a fixed vocabulary.

**Unverified risk if it is ever revisited:** each AOT shared library statically links its own runtime and GC,
so eleven plugins means eleven independent .NET runtimes in one process. They are expected to coexist, but
thread registration, GC interaction and signal handlers are the likely failure points and this is not a
well-trodden path. Prototype that before designing anything on top of it.

**Where an ABI genuinely does fit.** The retro codecs. That boundary is naturally blittable —
`open(path) → handle`, `render(handle, buffer, frames) → int`, `seek`, `close`, with PCM as raw float/short
arrays. Small, stable, no managed graphs, and it isolates the GPL cores at the same time. That design already
exists as [`retro-codec-server-plan.md`](retro-codec-server-plan.md) (on hold pending the ASAP relicensing
question). If an ABI gets built, build it there — not across the plugin contract.

**Preferred alternative (§3, restated).** Static `ProjectReference`s plus a source-generated registry keeps
the contract byte-for-byte as it is, because everything stays in one runtime. The only thing lost is
drop-a-DLL-in-a-folder — and even that can be kept by running two build configurations over the same plugin
projects: *dynamic* (today's `PluginManager`, for development and third-party extensibility) and *static*
(generated registry, AOT, for shipping). Same plugin code, same contract, only discovery differs.

## 9. Does AOT kill dependency injection? No — and Aurena is already clean

AOT breaks *reflection-based* DI, not DI. `Microsoft.Extensions.DependencyInjection` is supported under
Native AOT (AOT-published minimal APIs use it) provided registrations are statically analyzable. What breaks
is `ActivatorUtilities.CreateInstance(sp, runtimeType)`, open generics whose closed forms are not statically
reachable, and assembly scanning.

Measured against this codebase:

| Pattern | Count | Verdict |
|---|---:|---|
| `ActivatorUtilities.CreateInstance<T>(sp, …)` (generic) | 12 | Safe — statically resolvable, 0 warnings |
| `ActivatorUtilities.CreateInstance(sp, Type)` (runtime type) | 1 | The only offender — `WorkflowNodeDiscovery.cs:42` |
| `services.Add*(typeof(X<>), typeof(Y<>))` | 2 | Both in **test** projects, both `ILogger<>`/`NullLogger<>` |
| Assembly scanning (Scrutor / `FromAssembly` / `AddClasses`) | 0 | None |
| SimpleInjector (expression-tree container) | 0 | Not referenced — see §6 |

**Only 2 of the 638 warnings touch DI**, both IL2072 at `Aurena.Workflow/Execution/WorkflowNodeDiscovery.cs:42`,
where `ActivatorUtilities.CreateInstance(sp, nodeType)` takes a `Type` produced by reflection discovery. That
is the §3 blocker wearing a different hat, not an independent DI problem: fix node discovery and this goes
with it.

The conclusion is the useful part — **`RegisterServices(IServiceCollection)` needs no redesign for AOT.**
Explicit generic registrations (`services.AddSingleton<IBadgeCatalogContributor, AlbumBadgeContributor>()`)
are exactly what ILC can resolve statically. Had the codebase used SimpleInjector's expression-tree graph
compilation, or Scrutor-style scanning, this section would read very differently.
