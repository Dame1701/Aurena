# Retro Codec Server — plan

**Superseded (2026-12-22).** Aurena itself is now GPL-3.0-or-later, which is compatible with ASAP's GPL v2+, so
ASAP can stay in-process and neither a relicence nor this out-of-process host is needed. Kept for the record.

**Status: ON HOLD (2026-08-17).** Preferred path first: **ask Piotr Fusik (ASAP author) to grant a different / more permissive licence** for `asap.cs`. This whole codec-server effort is a lot of work for little gain and would overcomplicate the current in-process design — so it is the *fallback*, only to be built if the author declines. If ASAP can be had under a permissive/LGPL licence, none of this is needed and Aurena keeps the cores in-process as they are today. Decision gate: the author's answer.

Also worth raising with the author, if relevant: the vendored `asap.cs` is fut-generated (see [[asap-pokey-agent]]); any relicence should cover the generated C# output we ship, not just the upstream `.fu` sources.

**If the author declines**, this is the plan to fall back to:

**Was: planned, not started (2026-08-17).**
**Goal (two, both served by one architecture):**

1. **Licence isolation.** `Plugins/Feature/RetroFormats.Plugin/Asap/asap.cs` (ASAP, Piotr Fusik) is **GPL v2-or-later**. It is currently compiled *in-process* into Aurena, which ships public downloadable binaries. In-process linking makes the whole app a GPL derivative work on distribution — i.e. we'd have to open Aurena's source. Moving every retro core into a **separate process** that Aurena talks to over a pipe makes Aurena a separate program under the GPL (unambiguous), so Aurena stays closed while only the codec host is GPL/open.
2. **Crash isolation.** Retro emulation cores fault (the 2026-08-07 `Ninja.sid` `IndexOutOfRange` crash-to-desktop; the in-proc `RenderLoop` try/catch catches managed throws but **cannot** catch a native segfault). Out-of-process, a hard fault kills only the host; Aurena detects the closed pipe and carries on. Strictly better than today.

> The whole `nostalgic-player-aurena` sibling repo (Kit + ~46 agents) is **MIT** — verified, zero GPL pockets inside. MIT permits closed-source binary distribution; it only needs its notice retained (`THIRD-PARTY-NOTICES`). **ASAP (`asap.cs`) is the sole copyleft dependency.** We still move *all* cores across the boundary (not just ASAP) so every core gets the crash isolation and there's one seam, not a special case.

Rejected alternatives (see the conversation of 2026-08-17): shipping ASAP as a separate-download DLL that the user links (still in-process dynamic linking → grey-area, FSF treats as one combined program); moving the *whole* playback engine/albums out of process (no licence driver — GStreamer is LGPL; huge coupling to the in-process message bus + DI + real-time VU/seek; albums are domain/DB, not a runtime hazard). The boundary is drawn exactly at the **vendored, GPL-or-native, crash-prone cores** and no wider.

---

## Key architectural finding

Every retro consumer funnels through just **two low-level primitives**, and they are the *only* things that touch GPL/native code:

- `RetroAgentRegistry.CreateAgent(path)` — constructs a NostalgicPlayer/ASAP agent for a file (`Registry/RetroAgentRegistry.cs`).
- `RetroPcmProvider` — drives an agent to interleaved 16-bit PCM on a background render thread (`Engine/RetroPcmProvider.cs`).

Everything else is Aurena's own code: DB (`Data/`), scan orchestration (`Scan/`), UI (`Library/`), search (`Search/`), settings (`Settings/`), workflow nodes (`Workflow/`), loudness orchestration (`LoudnessAnalysis/`), events (`Events/`).

The hinge already exists: **`Engine/IRetroPcmSource.cs`** — `RetroPcmStream` already pulls only through this interface. The client-side remote source implements the same interface; `RetroPcmProvider` moves to the server unchanged behind it.

### The five consumer surfaces (all reduce to probe + PCM-stream)

| Surface | File | Uses today | Becomes |
|---|---|---|---|
| Playback | `Engine/RetroMediaPlayerEngine.cs` (`PcmProviderEngineBase`) | news up `RetroPcmProvider`, **casts to it** for `IsFastForwarding`/`RestartSound`/seek | `IRetroCodec.OpenSource` → `IRetroPcmSource` (remote) |
| Streaming/transcode (Subsonic) | `Integrations/Library/RetroDecodableSourceProvider.cs` | `RetroPcmProvider` + `RetroPcmStream` | remote source wrapped by unchanged `RetroPcmStream` |
| Offline render (workflow export) | `Engine/RetroRenderer.cs` (`IRetroRenderer`), driven by `Workflow/RetroRenderNode.cs` | `RetroPcmProvider` → WAV | server `open`+stream → WAV client-side (or server render-to-WAV) |
| Loudness deep-analysis | `LoudnessAnalysis/RetroLibraryLoudnessAnalyser.cs` | renders PCM via provider, runs rganalysis | remote PCM stream → analyser (unchanged) |
| Scan / metadata probe | `Scan/RetroScanService.cs` `ScanFileIntoCollectionAsync` | `CreateAgent` + `Load`/`InitPlayer`/`CalculateDuration`/`SubSongs`/`Title` | `IRetroCodec.Probe(path)` |

---

## Target shape — three assemblies

| Assembly | Licence | References | Role |
|---|---|---|---|
| `Aurena.RetroCodec.Protocol` | neutral (ours / MIT) | none domain | Length-prefixed wire framing + message contracts. Referenced by **both** sides. Names **no** domain concept — pure `path + subsong → PCM/metadata` (mechanism, per CLAUDE.md workflow rules). |
| `Aurena.RetroCodecHost` (exe) | **GPL v2+** (open, published) | NP (~48 projects) + `Asap`/`Ay` + protocol | Hosts registry + provider + agents; serves the protocol over stdin/stdout. |
| `RetroFormats.Plugin` | **closed** | protocol only (drops all NP/ASAP refs) | Orchestration, DB, UI; spawns + talks to the host. |

**Invariant that makes the licence argument hold:** no closed Aurena assembly compiles against NP or ASAP. It knows only the protocol contracts and how to spawn a process. That is what makes Aurena a *separate program*, not a linked combined work.

### What physically moves to the host
`Engine/RetroPcmProvider.cs`, `Engine/RetroRenderer.cs`, `Engine/Mixer/*`, `Engine/DirectPcmChannel.cs`, `Engine/SimpleLoader.cs`, `Engine/NostalgicPlayerBootstrap.cs`, `Engine/AurenaAgentWorkerFactory.cs`, `Settings/AurenaSidSettings*.cs`, `Registry/RetroAgentRegistry.cs`, the `Asap/` and `Ay/` sub-projects, and every `..\..\..\..\nostalgic-player-aurena\...` `ProjectReference` from `RetroFormats.Plugin.csproj`.

### What stays in Aurena (closed)
`RetroMediaPlayerEngine`, `RetroDecodableSourceProvider`, `RetroRenderNode`, `RetroScanService`, all `Data/`, `Library/`, `Search/`, `Settings/*` (except the SID-settings *factory* that the worker needs — its **values** cross the wire; the editor/VM stays), `LoudnessAnalysis/` orchestration, `Events/`. New: `IRetroCodec`, client process manager, `RemoteRetroPcmSource`.

---

## Protocol — four operations

Length-prefixed frames on stdin (requests) / stdout (responses, PCM, events); stderr for host logs. Each frame header carries a **session id** + type so one persistent host multiplexes concurrent work.

1. **`probe`** — `path` → `{ title, subsongCount, perSubsongDurations[], platformHint }`. Replaces the metadata block in `RetroScanService`. Request/response, **pipelined** — the 58k-file HVSC scan fans these across the host's threadpool.
2. **`open`** — `{ sessionId, path, subsong, sampleRate, channelCount, stereoSeparation, renderPriority }` → begins a PCM session; host builds a `RetroPcmProvider`, streams framed PCM tagged with `sessionId`. Backpressure: host renders into its bounded pre-buffer (existing `MaxBufferedChunks`) and only pushes frames the client is ready for.
3. **`seek` / `stop` / `restart`** — session control mapping 1:1 to the engine's operations. Position/`IsFastForwarding` reported back as session events.
4. **`configure`** — pushes `RetroFormatsSettings` (StereoSeparation, HvscPath, SID settings) at session-open and whenever `RetroSettingsChangedEvent` fires. **HvscPath liveness matters**: the SID worker reads it live per file, so `configure` must land before the scan's first `.sid`.

---

## Concurrency, lifecycle, runtime

- **One persistent, multiplexed host.** Session-ids in the frame header let it serve pipelined probes + one playback session + N background render sessions at once. Spawned lazily on first retro use; kept warm.
- **Runtime: JIT self-contained, NOT NativeAOT.** `RetroPcmProvider` reflects on `workingPositionSubSong`, and agent internals use reflection — AOT would fight both. Cold start ~150ms kept-warm is a non-issue.
- **Crash recovery.** Native segfault → host dies → client sees closed pipe → active session ends cleanly, scan/analysis marks that file failed, client respawns host for the next request. Aurena UI never flinches.
- **Optional future isolation (documented, not v1):** split a user-facing *playback* host from a *batch* (probe/render) host so a background-analysis fault can't blip live playback. One host ships first.

---

## Phasing (small commits, red-first per CLAUDE.md)

**Phase 0 — Consolidate the seam, still 100% in-process (pure refactor, de-risking).**
- Widen `IRetroPcmSource` to everything consumers need: `Seek`, `TryGetPosition`, `IsFastForwarding`, `RestartSound`, `Duration`, `EndReached`. Stop `RetroMediaPlayerEngine` down-casting to concrete `RetroPcmProvider`.
- Introduce `IRetroCodec` — `Probe(path)` + `OpenSource(path, subsong, params) : IRetroPcmSource` — implemented in-process over registry + provider.
- Point `RetroScanService` at `IRetroCodec.Probe`.
- Existing tests stay green; add tests for `Probe` and the widened source. The later process split becomes "swap one `IRetroCodec` implementation."

**Phase 1 — Protocol + host, behind a flag (in-proc still default).**
- `Aurena.RetroCodec.Protocol`: framing + message contracts.
- `Aurena.RetroCodecHost` exe: hosts the codec, serves the protocol over stdin/stdout.
- Client: `RemoteRetroCodec : IRetroCodec`, `RemoteRetroPcmSource : IRetroPcmSource`, process manager (spawn/keep-warm/detect-death).
- DI flag selects in-proc vs remote; in-proc default. Integration test: real tune, `probe` + short render over the real pipe.

**Phase 2 — Cut the cord (the licence commit).**
- Physically relocate the cores; delete the ~48 NP `ProjectReference`s + `Asap`/`Ay` refs from `RetroFormats.Plugin.csproj`; add them to the host.
- Flip DI default to remote. **Aurena no longer compiles against any GPL/NP code** — the commit that achieves the legal goal.

**Phase 3 — Robustness & real verification.**
- Host death detection + respawn, per-session cancellation, backpressure tuning.
- Verify seek / VU / gapless latency on real audio (SID + MOD + ASAP file) by running the app.
- Confirm the `Ninja.sid` fault now closes a session rather than crashing anything.

**Phase 4 — Packaging & licence hygiene.**
- Bundle the host exe (`build-scripts/macos` is where this lands for the mac bundle; Win/Linux equivalents too).
- Publish the host's GPL source; add `THIRD-PARTY-NOTICES` carrying NostalgicPlayer's MIT text.

---

## Risks / decisions
- **Playback latency** — synthesis pre-buffer stays host-side; pipe adds one more buffer at ~176 KB/s (44.1k/16-bit/stereo). VU + position read *downstream* of the engine, unaffected by where synthesis happens. Verified in Phase 3.
- **Settings liveness** — `configure` (esp. HvscPath) must reach the host before the scan's first `.sid` load. Push on session-open and on `RetroSettingsChangedEvent`.
- **`RetroMediaPlayerEngine` casts** — currently casts to concrete `RetroPcmProvider` for seek/position/`IsFastForwarding`/`RestartSound`; Phase 0 moves that behind `IRetroPcmSource`. Contained and a good cleanup regardless.
- **Legal caveat** — process separation with an arm's-length pipe is the defensible answer, but Damien should get a short IP-solicitor confirmation before the next public binary drop, and add the MIT notice (currently unmet in binary drops).

---

## Provenance
Design conversation 2026-08-17 (opus). Licence facts: `asap.cs` header lines 9–11 (GPL v2+); `nostalgic-player-aurena/LICENSE` = MIT (Thomas Neumann, 2023). Related backlog: SID seek-snapshot deferral (may find a cleaner home host-side, since the host owns emulation state).
