# Subsonic streaming transcode — design & phased plan

Status: **ALL PHASES DONE (branch `feature/SubsonicStreamTranscode`, not pushed).** Phase 1 (transcode-on-
stream + progressive + AAC-ADTS), Phase 2 (retro over Subsonic — Chunk 1 aggregation, Chunk 2 music folders),
Phase 3 (retro plays via PCM render→encode) and **Phase 4 (`format` + `maxBitRate` + transcode cache with
seekable repeat plays)** are all committed, plus the deferred backlog (retro list-path SQL projection,
`getMusicDirectory` source-agnostic tidy). Only remaining deferral: `transcoded*` song-DTO metadata (see note
under Endpoint changes) — never required for playback, low priority.

## Goal

Let the embedded Subsonic server **transcode a track on the fly into a configured streaming format** when
it streams, so tracks a client can't natively decode (FLAC/Opus to a limited client) — and, ultimately,
**retro tunes** (`.sid`/`.sap`/`.ay`, which are programs, not audio) — play remotely. The user picks one of
their existing encoding profiles as the "streaming format"; when set, `stream` transcodes to it, otherwise
it behaves exactly as today.

## The problem, precisely

`SubsonicMediaEndpoints.StreamAsync` (`Plugins/Core/Subsonic.Plugin/Endpoints/SubsonicMediaEndpoints.cs`)
today does a raw `SendFileAsync(song.FilePath)` with a content-type guessed from the extension. Two failure
modes:

1. **Incompatible formats** — a client that can't decode the native format gets bytes it can't play.
2. **Retro tunes** — a `.sid` is a program; the file must be synthesised to PCM by NostalgicPlayer
   (`IRetroRenderer`) and then encoded. GStreamer's `decodebin` can't decode it — which is exactly why the
   workflow splits `retro-render → encode` (see `RetroRenderNode`).

## The hard constraint (boundaries)

- **Subsonic is a Core plugin; the encoder lives in the AudioTransformation Feature plugin; retro rendering
  in the RetroFormats Feature plugin. Plugins never reference each other.** Subsonic cannot reach
  `IEncodingProfileService`/`IAudioEncoder`, and transformation/retro cannot reference each other.
- Clean move: a **Core-owned neutral contract** (like the existing `ILibrarySource` in
  `Aurena.Core/MediaLibrary`) that AudioTransformation *implements* and Subsonic *consumes*.
  `EncodingProfileItem`/`EncodingFormat` stay `internal` to AudioTransformation — Subsonic sees only a
  neutral DTO.

## The seam (clean solution)

New in `Aurena.Core/Streaming/IStreamTranscoder.cs` (beside `ILibrarySource`):

```csharp
public sealed record StreamProfileInfo(Guid Id, string Name, string Suffix, string ContentType);

public interface IStreamTranscoder
{
    Task<IReadOnlyList<StreamProfileInfo>> GetProfilesAsync();          // Subsonic settings dropdown
    StreamProfileInfo? Describe(Guid profileId);                        // suffix/content-type for the getSong mapper
    Task TranscodeAsync(string inputPath, Guid profileId, string outputPath, CancellationToken ct);
}
```

- AudioTransformation adds `AudioStreamTranscoder : IStreamTranscoder`, a thin adapter over its existing
  `IEncodingProfileService` (enumerate profiles, resolve suffix) and `IAudioEncoder` (the
  `filesrc → decodebin → … → encoder → filesink` pipeline). No new encoding logic.
- `public` is justified: named out-of-assembly consumer = the Subsonic plugin (same rationale as
  `ILibrarySource`).
- **Plugin-absence rule holds:** if AudioTransformation isn't loaded there's no `IStreamTranscoder` —
  Subsonic resolves it as **optional** (`GetService`, nullable), the settings dropdown is hidden, and
  `stream` falls back to passthrough. Absence removes the feature, not correctness.

**Decision — contract location:** `Aurena.Core/Streaming/`, *not* `Aurena.Extensibility` (which is for
plugin-to-plugin *contribution* contracts). This is a host-consumed seam, matching the `ILibrarySource`
precedent.

## Settings & flow

- `SubsonicSettings` gains `Guid StreamingProfileId` (`Guid.Empty` = off).
- `SubsonicServerSettingsChangedEvent` carries the new value (stays an immutable primitive-only record).
- `SubsonicSettingsViewModel` takes the **optional** `IStreamTranscoder`, calls `GetProfilesAsync()` to
  populate a "Streaming format: None / <profile names>" dropdown. Null transcoder ⇒ row hidden.
- `SubsonicHostedService.BuildWebApp` bridges the optional `IStreamTranscoder` singleton and the settings
  snapshot (`_settings`) into the web-app container, as it already does for `ILibrarySource` et al.

## Endpoint changes

- **Split `stream` from `download`.** They currently share `StreamAsync` (both mapped to it). `download`
  must always send original bytes; only `stream` transcodes. This split is a prerequisite.
- `stream` logic: if a streaming profile is set **and** the track needs it (native suffix ≠ target suffix,
  or source not directly streamable) **and** the client didn't pass `format=raw` → transcode; else
  passthrough.
- **Decision — delivery: progressive (implemented).** Originally temp-file for v1; pulled the progressive
  path forward because the whole-file-then-send latency was already painful at Phase 1 (and is a hard
  blocker for retro, which renders at ~realtime). The encoder gained `EncodeToStreamAsync` (pipeline ends in
  `appsink`; we pull each encoded buffer and `await Response.Body.WriteAsync` it), the seam method is
  `TranscodeToStreamAsync(…, Stream output, …)`, and the endpoint writes straight to `ctx.Response.Body`.
  Trade-off: **no `Content-Length`** (chunked) and no HTTP range/seek on a transcoded stream — standard for
  on-the-fly Subsonic transcoding, and clients handle it. Temp-file path removed.
- `SubsonicMappers` should emit OpenSubsonic `transcodedSuffix`/`transcodedContentType` on the song DTO
  when a profile is active, so clients know what they'll receive. **Deferred out of Phase 1** — it's
  invasive (threads profile state through all 6 `MapSong` callers + adds two `SubsonicSongDto` fields) and
  not required for playback (the client hits `/stream` and receives the transcoded bytes with the correct
  `Content-Type`). Revisit when retro lands (Phase 3), where clients lean on it more, or in Phase 4.

## Retro (harder — later phases)

Two things stand between retro tunes and remote playback, both bigger than the transcode itself:

1. **Retro isn't served over Subsonic at all yet.** `BuildWebApp` binds a *single* `ILibrarySource` and the
   only implementer is `AlbumLibrarySource`. Retro must surface — RetroFormats contributes its own
   `ILibrarySource` and Subsonic serves an **aggregate** (`IEnumerable<ILibrarySource>`), routing by id
   prefix / `SourceId`. Self-contained prerequisite chunk.
2. **The transcoder can't decode a `.sid`.** Mirror `retro-render → encode`: add a Core seam RetroFormats
   contributes — e.g. `IDecodableSourceProvider` keyed by `SourceId` that renders a source to a decodable
   WAV temp — and have `AudioStreamTranscoder` consult it before encoding. RetroFormats already has
   `IRetroRenderer`; this exposes it behind a neutral, `SourceId`-keyed Core contract (identity, not a
   plugin domain type). Neither plugin references the other; the Core seam is the join.

## Phasing across sessions

- **Phase 1 — transcode-on-stream for normal (decodable) tracks. DONE + verified in-app (FLAC → AAC via
  DSub, and via curl).**
  `Aurena.Core/Streaming/IStreamTranscoder.cs` (+ `StreamProfileInfo`); `AudioStreamTranscoder` adapter +
  DI reg; `SubsonicSettings.StreamingProfileId` + event field + persistence + hosted-service snapshot;
  optional transcoder bridged into the web app; settings dropdown (`StreamingProfileOption`, hidden when
  no transcoder); split `stream`/`download`; `SubsonicStreamDecision.ResolveTargetProfile` (pure, tested);
  **progressive delivery** (see Endpoint changes) + content-type + `format=raw` bypass. Decision logging
  under `Subsonic.Stream`. Tests: `SubsonicStreamDecisionTests`, `AudioStreamTranscoderTests`. Mapper
  `transcoded*` fields deferred (above).
  - **AAC-ADTS fix (during Phase 1):** AAC's file form is M4A (MP4), whose `moov` index is written last, so
    it can't stream — the whole track buffered before the first byte (proven: TTFB≈total). The descriptor
    gained a *streamable* variant (`StreamingFileExtension` / `BuildStreamingGStreamerEncoder`, default =
    the file behaviour; only AAC overrides) that emits raw **ADTS** (`aac` / `audio/aac`). File encoding
    (rip/export) still uses M4A. The transcoder reports the *streaming* suffix to Subsonic.
  - **Side fix (unrelated, same branch):** mapped `getArtistInfo`/`getArtistInfo2` to a valid empty
    payload — they were unmapped, so DSub 404'd and popped "Resource not found" on browsing an album. See
    [[subsonic-artistinfo-stub]] for the deferred "populate it one day" note.
- **Phase 2 — retro over Subsonic.**
  - **Chunk 1 — multi-source aggregation. DONE (2026-08-05).** `AggregateLibrarySource` (in `Subsonic.Plugin`)
    presents every loaded `ILibrarySource` as one library: a single source is a pass-through (native paging
    unchanged); several are laid end to end as ordered segments and sliced to the window (stable paging,
    early-out once the page is filled); single-item lookups take the first source that owns the id (GUIDs are
    globally unique). `SubsonicHostedService.BuildWebApp` now bridges `GetServices<ILibrarySource>()`;
    `setRating` routes via `AggregateLibrarySource.FindOwningSourceAsync` (so a retro rating lands on the
    retro source). `RetroLibrarySource` (in `RetroFormats.Plugin/Integrations/Library/`) maps collection→album,
    track→song, `Platform`→genre (`ComputerPlatformAliases.DisplayName`/`TryResolve`), synthesises artists
    from `CustomArtist` (deterministic id round-trips), no cover art. Tests: `AggregateLibrarySourceTests`,
    `RetroLibrarySourceTests`. Known limit: `getMusicDirectory` folder-mode branches on `AlbumId`/`ArtistId`
    prefixes (retro albums are `rc-`), so pure folder-mode browsing of retro is limited — ID3 clients
    (getArtists→getArtist→getAlbum) work fully.
  - **Chunk 2 — music folders. DONE (2026-08-05).** `getMusicFolders` returns one folder per loaded source
    (Albums / Retro), each with a stable int id derived from its `SourceId` guid (survives which other
    plugins are loaded). `ILibrarySource` gained `DisplayName` (the folder label). `AggregateLibrarySource`
    exposes `Folders` + `ForFolder(musicFolderId)` (matching source, else the merged aggregate);
    `SubsonicRequest.ScopedLibrary` threads `musicFolderId` into the browse/list endpoints (`getArtists`,
    `getIndexes`, `getAlbumList`/`2`, `search2`/`3`, `getSongsByGenre`) so a folder-scoped client pages one
    source natively. "All folders" (no id) keeps the Chunk 1 merge; single-item lookups stay on the
    aggregate (ids are global). Guard: `ForFolder` loops rather than `FirstOrDefault` — `FolderEntry` is a
    struct, so a miss is `default` (non-null, null Source), which `is { }` would wrongly accept. Tests in
    `AggregateLibrarySourceTests`. Folder-mode `getMusicDirectory` scoping is still the separate tidy below.
- **Phase 3 — retro transcode. DONE (2026-08-05).** A `.sap`/`.sid` is a program GStreamer's `decodebin`
  can't parse (`Missing decoder: audio/x-sap`), so streaming a retro tune needs render→encode, not
  decode→encode. Because synthesis is only ~realtime, a whole-tune render before streaming would make a
  client wait minutes — so this is **progressive** render→encode:
  - Core seam `IDecodableSourceProvider` (in `Aurena.Core/Streaming/`, beside `IStreamTranscoder`), keyed by
    `SourceId`: `OpenPcmStreamAsync(trackId) → PcmStream(SampleRate, Channels, Stream)` — a pull stream of
    raw S16LE PCM synthesised on demand. `IStreamTranscoder` gains `TranscodePcmToStreamAsync(pcm, rate,
    channels, profileId, output, ct)`.
  - `IAudioEncoder.EncodePcmToStreamAsync`: `appsrc(S16LE caps) → audioconvert → resample → encoder →
    appsink` (shares the drain loop with the file path); a background pump feeds `appsrc` from the PCM
    stream, and `appsrc` Block=true backpressure throttles synthesis to the client's drain rate.
  - RetroFormats: `RetroPcmStream : Stream` wraps `RetroPcmProvider` (pull-synthesise, duration-capped, same
    has-ended/stall logic as the offline renderer); `RetroDecodableSourceProvider : IDecodableSourceProvider`
    resolves the `RetroTrack` (subsong/duration/path) and opens it. Registered with `AddLibrarySource`.
  - Subsonic: `BuildWebApp` bridges `GetServices<IDecodableSourceProvider>()`; `TryTranscodeAsync`, when the
    owning source (via `FindOwningSourceAsync`) has a provider, encodes from its PCM stream instead of the
    file — otherwise unchanged. Retro still needs a streaming profile configured (as any incompatible format
    does). Tests: `GStreamerAudioEncoderTests.EncodePcmToStreamAsync_*` (real GStreamer appsrc path).
- **Phase 4 — streaming quality. DONE (2026-08-05).** Progressive/low-latency output was pulled forward
  earlier; the remaining three items all landed:
  - **`format` honouring** (`79e79cbf`): the configured `StreamingProfileId` is now the *default*.
    `SubsonicStreamDecision.ResolveTargetProfile` matches a client's explicit `?format=<suffix>` against the
    user's profiles and picks the one that produces it, falling back to the default when none does (or none
    named), best-effort as Subsonic servers do. The endpoint encodes with the *resolved* profile's id, not
    the configured one. Still via the existing `profileId` seam — no boundary change.
  - **`maxBitRate`** (`a1220733`): an optional kbps cap threaded through `IStreamTranscoder` →
    `IAudioEncoder.Encode*` → new `IEncodingFormatDescriptor.ClampStreamingBitrate` (default no-op). Each
    descriptor clamps only its *bitrate-oriented* modes (MP3 CBR/ABR, Ogg managed target+max+floor, AAC CBR
    target / VBR peak); quality/VBR modes and lossless FLAC are left alone (maxBitRate is advisory). Cap 0 =
    no-op; the clamp never raises a rate. Streaming path only — a rip/export still encodes at full quality.
    The clamp is a pure settings transform, unit-tested per format without GStreamer
    (`StreamingBitrateClampTests`).
  - **Transcode cache** (`11204272`): keyed by (trackId, resolved profileId, bitrate cap, source file state).
    First play transcodes progressively to the client *and* tees the encoded bytes to a temp file; on a clean
    finish it commits to an on-disk cache (`SubsonicTranscodeCache`, under `AurenaPaths.DataDirectory`,
    size-capped LRU). A repeat play is served with `TypedResults.PhysicalFile` — **Content-Length + HTTP
    range, so the client can seek** (this reverses the earlier "no seek on a transcoded stream" limitation for
    *repeat* plays; the first, live play is still chunked). `TeeStream` keeps the client authoritative (its
    failure aborts) and the cache best-effort (a disk error / disconnect / encode error discards the partial
    temp instead of committing). Cache registered only alongside the transcoder. Tests:
    `SubsonicTranscodeCacheTests`, `TeeStreamTests`.
- **List-path perf (deferred backlog) DONE (2026-08-05, `d423ff33`).** `RetroLibrarySource` list/browse
  endpoints projected a light `AlbumSummary` (album scalars + per-track duration/date/platform facets)
  instead of `Include`-ing every subsong just to count/total them — an HVSC collection can hold thousands of
  subsongs a browse page never shows. (Duration is SQLite `TEXT`, so it can't be SUM-ed in SQL; the win is
  dropping full-entity hydration + change-tracking. `getAlbum` still hydrates — it maps songs.)
- **`getMusicDirectory` tidy (deferred backlog) DONE (2026-08-05, `3054eb0b`).** Resolve by asking the
  library (try `GetAlbumAsync` then `GetArtistAsync`) instead of branching on the id prefix, so a folder-mode
  client opens retro `rc-` albums (which `AlbumId.TryParse` rejected). The root listing scopes to the
  folder's source via `ForFolder(id)` (labelled with its folder name); unknown/absent id keeps the merged
  aggregate under the generic label.

## Backlog — future / optional (not scheduled)

- **`transcoded*` song-DTO metadata.** Emit OpenSubsonic `transcodedSuffix` / `transcodedContentType` on the
  song/child DTO when a stream would be transcoded, so a client learns *up front* (from `getSong` / `getAlbum`
  / `search`) what it will actually receive, rather than only the native suffix.
  - **What it buys:** conformance + client-hinting — a strict client can pre-select the right decoder, label
    the streamed format in its UI, or decide to request `format=raw` for the original. **Not** playback: our
    clients (DSub, …) already play off the response's `Content-Type`, which `stream` sets correctly, which is
    why every phase shipped without it.
  - **Why deferred / the cost:** the transcode decision is *per-request* (depends on the client's
    `format`/`maxBitRate` and whether a streaming profile is set), but `MapSong` runs in ~6 browse/search
    callers with no request context. Emitting accurate `transcoded*` means threading the profile/decision
    state through all of them + adding two `SubsonicSongDto` fields. High surface area for a cosmetic gain.
  - **Trigger to actually do it:** a real client mis-selecting its decoder from metadata (choking when the
    received container disagrees with the advertised native one), or wanting the streamed-format label. Until
    a client actually needs it, it stays here.

## Open decisions — recorded

- Contract location: **Core/Streaming** (matches `ILibrarySource`). ✔ shipped.
- Delivery: **progressive** (piped via `appsink` → response body). Originally temp-file for v1; pulled the
  pipe forward because whole-file latency was painful at Phase 1 and is a hard blocker for retro. ✔ shipped.
- When to transcode: **conditional** — only when target suffix ≠ source suffix (or non-streamable); never
  for `download` or `format=raw`. ✔ shipped.

## Key file map

- Stream endpoint: `Plugins/Core/Subsonic.Plugin/Endpoints/SubsonicMediaEndpoints.cs`
- Web-app wiring: `Plugins/Core/Subsonic.Plugin/SubsonicHostedService.cs` (`BuildWebApp`, ~line 129)
- Settings: `Plugins/Core/Subsonic.Plugin/Settings/SubsonicSettings.cs`,
  `Settings/SubsonicSettingsViewModel.cs`, `Events/SubsonicServerSettingsChangedEvent.cs`
- Content-type map: `Plugins/Core/Subsonic.Plugin/SubsonicFormat.cs`
- DTO mapper: `Plugins/Core/Subsonic.Plugin/SubsonicMappers.cs`
- Encoder / profiles (to wrap): `Plugins/Feature/AudioTransformation.Plugin/Encoding/` — `IAudioEncoder`
  (`AudioEncoder.cs`), `IEncodingProfileService`/`EncodingProfileService.cs`, `EncodingProfileItem.cs`,
  `IEncodingFormatDescriptor.cs` (`FileExtension`)
- Retro render seam (Phase 3): `Plugins/Feature/RetroFormats.Plugin/Engine/RetroRenderer.cs`
  (`IRetroRenderer`), `Workflow/RetroRenderNode.cs`
- Neutral library seam: `Aurena.Core/MediaLibrary/ILibrarySource.cs`
