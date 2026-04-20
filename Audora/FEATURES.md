# Audora — Feature Reference

A cross-platform desktop music player built on .NET and Avalonia UI with a plugin-based architecture.
This document describes current features to help compare Audora against other music management applications.

---

## Playback

- **Play / Pause / Skip** — standard transport controls with previous/next track navigation
- **Play modes** — Normal (sequential, wraps), Shuffle (randomised queue), Repeat (loop current track)
- **Seekable progress bar** — smooth 60fps position interpolation using time-anchored extrapolation (no visual lag)
- **Crossfade** — configurable duration (seconds); dual GStreamer pipeline with volume ramping; hot-reload without
  restart
- **Volume control** — pipeline-level volume independent of system volume; mute toggle
- **Smart seeking** — jumps greater than 5% snap immediately; smaller adjustments interpolate smoothly

---

## Audio Engine

- **GStreamer engine** (default) — `playbin` pipeline with automatic format detection; position tracking at 100ms, UI
  throttled to 250ms; seek post-settle suppression
- **Equalizer** — 10-band ISO-octave EQ (31Hz–16kHz), ±12 dB per band; real-time adjustment while playing; integrated
  with GStreamer `equalizer-10bands` element

---

## Library & Album Management

- **Album browser** — grid/list view of albums with artwork; sortable
- **Media scan** — background scan of configured media pools; incremental rescan of individual albums
- **Tag reading** — via TagLibSharp; supports common formats (FLAC, MP3, AAC, WAV, OGG, etc.)
- **Tag editing** — inline edit of track metadata from the track list; track renumbering
- **Album artwork** — local artwork discovery + iTunes artwork download cache; served to web UI as normalised PNG
- **Multi-disc support** — disc group headers in track list for multi-disc albums
- **Lucene search** — full-text search across albums and tracks with 300ms debounce
- **Media Pools** — named root directories (e.g. "Main Library", "NAS"); albums store paths relative to pool root so
  moving a pool only requires updating `RootPath`; multiple pools supported; default pool designation

---

## Playlists

- **Create / rename / delete playlists**
- **Drag tracks from album view** into a playlist
- **Reorder and remove tracks** within a playlist
- **Play a playlist** — loads it as the active track collection

---

## AI-Assisted Playlist Generation (AudioMuse)

- **Natural language playlist creation** — type a prompt (e.g. "upbeat 90s rock") and AudioMuse generates a playlist
  from your library
- **CLAP semantic search** — AudioMuse analyses your music library with audio embeddings for accurate similarity
  matching
- **Multiple AI backends** — Ollama (local, e.g. llama3.2) or Google Gemini; switchable per-request
- **Configurable** — endpoint URL, API token, AI provider and Ollama model all editable in settings; token visibility
  toggle
- **Subsonic integration** — AudioMuse connects to Audora via the built-in Subsonic-compatible API

---

## CD Ripper

- **Disc detection** — reads disc table of contents via Linux `ioctl`; probes `/dev/sr0`, `/dev/sr1`, `/dev/cdrom`
- **MusicBrainz metadata lookup** — computes MusicBrainz disc ID from TOC (SHA1 / URL-safe base64); HTTP lookup with 8s
  timeout
- **GStreamer ripping pipeline** — `cdparanoiasrc → audioconvert → wavenc → filesink` per track
- **Tag writing** — post-rip metadata written via TagLibSharp
- **Output** — WAV files to `<TempPath>/AudoraRip/<DiscTitle>/NN - Title.wav`
- **Encoding profiles** — configurable output formats (WAV, FLAC, AAC, etc.); AAC VBR mode where `fdkaacenc` is
  available

---

## Track Splitter

- **Split a single audio file into individual tracks** — useful for whole-album rips or recordings with no chapter marks
- **Silence detection** — GStreamer `level` element scans the file; configurable threshold (default −60 dB) and minimum
  silence duration (default 1000ms)
- **Optional pre-convert to WAV** — improves seek accuracy for lossy sources (MP3, AAC)
- **Visual timeline** — custom Avalonia control displays the file duration and draggable split markers
- **Manual marker adjustment** — drag, add, or remove split points after analysis
- **Segment extraction** — one GStreamer pipeline per segment using `filesrc → decodebin → [encoder] → filesink`; uses
  the same encoding profiles as the CD Ripper
- **Two entry points** — right-click context menu on any track in the album view, or standalone tab in the plugin bar
- **State machine UI** — Idle → Analysing → Review → Extracting → Done

---

## Remote Web UI

- **Embedded web server** — Kestrel HTTP server runs inside the Audora process; no separate service needed
- **Playback control** — play, pause, next, previous, seek
- **Volume & mute** — volume slider and mute button mirrored from the main app in real time
- **Track list** — currently playing album or playlist with active track highlighted
- **Album art** — server-side normalised to 200×200 PNG via ImageSharp
- **Search** — search albums, tracks, and playlists; results link through to playback
- **Browse & play** — browse to an album or playlist and start playback from the web UI
- **Real-time sync** — SignalR pushes state, track, position, and volume events to all connected clients
- **Bi-directional sync** — changes in the main app reflect instantly in the web UI and vice versa
- **Connection resilience** — reconnecting/disconnected banner with retry button
- **Configurable port** — default 8989; changeable at runtime via settings editor (no restart needed)
- **mDNS / Avahi compatible** — access by hostname (e.g. `mymachine.local`) without static IP configuration
- **Angular 19 frontend** — built automatically as part of the Audora build; no separate web server or Node install
  needed at runtime

---

## Podcasts

- Podcast plugin registered and tab available (details in development)

---

## Settings & Configuration

- **Equalizer** — per-band gain, reset to flat
- **Crossfade** — enable/disable, duration in seconds; persisted to `appsettings.json`
- **AudioMuse** — server URL, API token (with show/hide), AI provider, Ollama server URL
- **Remote API** — enable/disable, port; hot-reload (no restart)
- **Media Pools** — add, edit, delete, set default; folder picker
- **Media engine** — GStreamer or VLC (requires restart)
- **Plugin and editor tab order** — configured in `appsettings.json`

---

## Plugin System

- **Fully plugin-based architecture** — Albums, Playlists, Podcasts, CD Ripper, and Track Splitter are all plugins
- **Runtime discovery** — plugins loaded from a `Plugins/` directory at startup; errors per-plugin are isolated
- **Plugin tab bar** — each plugin (or multiple tabs from one plugin) appears as an icon in the left navigation bar
- **Configurable tab order** — `PluginTabOrder` and `EditorTabOrder` in `appsettings.json`
- **Plugin-contributed context menu actions** — plugins register `ITrackContextAction` implementations; items appear in
  the track right-click menu
- **Plugin-contributed search** — plugins implement `IRemoteSearchProvider`; the remote API aggregates results across
  all plugins
- **No compile-time coupling** — main app references plugin projects with `ReferenceOutputAssembly="false"`; plugins
  communicate entirely through shared interfaces and the message bus

---

## Architecture & Platform

- **Cross-platform** — .NET 9 / Avalonia UI; targets Linux, Windows, macOS
- **Reactive UI** — ReactiveUI + CommunityToolkit.Mvvm; 60fps UI updates
- **Message bus** — `WeakMemoryMessageBus` for decoupled event publishing; async (`Task.Run` per publish) to avoid
  UI-thread blocking
- **SQLite storage** — EF Core + SQLite per plugin (album library, playlists, encoding profiles)
- **Splash screen** — shown immediately on launch while the DI container and plugins load in the background
- **Source-generated typed IDs** — compile-time `TypedId` generation (track, album, playlist, pool prefixes)

---

## Subsonic-Compatible API

- Audora exposes a Subsonic-compatible server endpoint, allowing third-party clients (and AudioMuse) to browse and
  stream the library using the Subsonic protocol
