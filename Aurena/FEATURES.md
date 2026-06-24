# Aurena — Feature List

Designed for serious listeners and music collectors.

---

# Core Playback

* GStreamer audio engine with automatic format detection
* 60 FPS seek bar with time-anchored interpolation — no visual lag during playback
* Smart seek:

    * Large jumps snap immediately
    * Fine adjustments interpolate smoothly
* Pipeline-level volume control independent of system mixer
* Play modes:

    * Sequential
    * Shuffle
    * Repeat
* Crossfade between tracks

    * Configurable from 0.1–60+ seconds
    * Adjustable without restart
* 10-band graphic equalizer

    * ISO-octave bands: 31 Hz – 16 kHz
    * ±12 dB per band
    * Real-time processing
* VU meter / spectrum display

    * Optional pink-noise frequency correction
* Session persistence

    * Restores last playback position
    * Restores selected album and playlist

---

# Supported Audio Formats

## Mainstream Formats

* MP3
* FLAC
* OGG Vorbis
* AAC
* WAV
* Additional formats via GStreamer / TagLibSharp

## Retro / Tracker / Chiptune (`RetroFormats.Plugin`)

### Commodore 64 SID

Supported formats:

* `.sid`
* `.c64`
* `.mus`
* `.str`
* `.prg`

Features:

* Full SID emulation

### Tracker Formats

Supported via XMP library:

* `.mod`
* `.xm`
* `.it`
* `.s3m`
* 100+ additional module variants

### Additional Retro Formats

* Hively Tracker (`.ahx`, `.thx`, `.hvl`)
* TFMX (Amiga)

---

# Library Management (`Album.Plugin`)

* Media Pool system

    * Multiple named root directories
    * Supports local drives and NAS mounts
* Background incremental library scanning

    * Progress reporting
    * Cancellation support
* Album grid and list views with artwork
* Sorting options:

    * Title
    * Artist
    * Release year
    * Date added
* Ascending / descending sort persistence
* Multi-disc album support

    * Disc-group headers in track lists
* Inline per-track metadata editing
* Track renumbering utility
* Full-text search via Lucene.NET

    * Searches albums, artists, and tracks
    * Fuzzy matching
    * 300 ms debounce
    * Ranked top-20 results

---

# Metadata & Fingerprinting (`Album.Plugin`)

* Tag reading and writing via TagLibSharp
* Acoustic fingerprinting via Chromaprint / fpcalc
* AcoustID → MusicBrainz lookup

    * Confidence scoring included
* Sidecar metadata system

    * Per-track JSON metadata
    * Stores:

        * MusicBrainz Recording IDs
        * Genres
        * Confidence values
        * Fingerprint timestamps
    * Survives tag rewrites
* Album artwork sources:

    * Embedded tags
    * Local directory artwork
    * iTunes fallback cache
* Artwork normalized to 200×200 PNG for web serving

---

# Album Tools (`Album.Plugin`)

## Merge Album

* Combine duplicate or split album entries
* Manual track mapping
* Progress reporting

## Fix Track Durations

* Batch recalculation from file analysis
* Corrects inaccurate metadata durations

---

# Track Ratings

* 0–5 star ratings per track
* Custom-drawn interactive star control
* Cross-cutting rating service shared across plugins

    * Wired into both album tracks and retro/chiptune tracks
* Ratings exposed over the OpenSubsonic API (`getStarred`, `star`, `setRating`)

---

# Playlists (`Playlists.Plugin`)

* Create playlists
* Rename playlists
* Delete playlists
* Drag tracks from album browser into playlists
* Reorder playlist tracks
* Remove playlist tracks
* Play playlists as active collections
* Persistent SQLite storage

---

# AI-Assisted Playlist Generation

(AudioMuse Integration)

* Natural language playlist prompts

    * Mood
    * Genre
    * Era
    * Style descriptions
* CLAP semantic audio embeddings

    * Similarity-based matching
* AI backends:

    * Ollama (local/private)
    * Google Gemini (cloud)
    * OpenAI (cloud)
    * Mistral (cloud)
* Provider and model selectable per request
* Leave provider/model blank to use AudioMuse's server-side default

---

# CD Ripper (`AudioTransformation.Plugin`)

* Automatic Linux disc detection:

    * `/dev/sr0`
    * `/dev/sr1`
    * `/dev/cdrom`
* MusicBrainz disc ID lookup from TOC

    * SHA-1
    * URL-safe Base64
* GStreamer ripping pipeline:

    * CD Paranoia source
    * AudioConvert
    * Encoder
    * File output
* Tag writing via TagLibSharp
* Structured output format:

```text
<OutputDir>/AurenaRip/<Album>/<NN - Title>.<ext>
```

---

# Track Splitter (`AudioTransformation.Plugin`)

* Split large audio files into individual tracks

    * Album rips
    * DJ sets
    * Tape transfers
* Silence detection via GStreamer level element

    * Default threshold: −60 dB
    * Default silence duration: 1 second
* Optional WAV pre-conversion

    * Improves seek accuracy on lossy formats
* Visual timeline editor

    * Drag split markers
    * Add/remove markers after analysis
* State machine workflow:

    1. Idle
    2. Analysing
    3. Review
    4. Extracting
    5. Done
* Accessible via:

    * Track context menu
    * Standalone plugin tab

---

# Encoding Profiles (`AudioTransformation.Plugin`)

| Format     | Notes                                                                                   |
|------------|-----------------------------------------------------------------------------------------|
| FLAC       | Lossless; compression levels 0–8; mid-side stereo; adaptive mid-side; streamable subset |
| MP3        | CBR and VBR modes; multiple quality presets                                             |
| AAC        | VBR via `fdkaacenc` when available, otherwise CBR via `avenc_aac` (see INSTALL.md)      |
| OGG Vorbis | Quality-based encoding                                                                  |
| WAV        | Uncompressed; default rip output                                                        |

---

# Jukebox (`Jukebox.Plugin`)

* Public request queue
* Guests can request tracks without full library access
* Configurable per-user request cooldown

    * Default: 30 seconds
    * Can be disabled
* Live queue display in desktop UI
* Requests accepted via:

    * Web UI
    * API
* No desktop access required

---

# Podcasts (`Podcast.Plugin`)

* Podcast discovery and search

    * Podcast Index directory (API key/secret in settings)
    * iTunes search directory
* Subscribe / unsubscribe to shows
* Episode list per subscription via RSS feeds
* Episode downloads

    * Progress reporting and cancellation
    * Per-feed download media pool
    * Optional auto-download of new episodes
* Streaming playback of episodes
* Configurable feed refresh interval (default 60 minutes)
* Channel artwork with caching

---

# Retro Format Details (`RetroFormats.Plugin`)

## SID Emulation Options

* SID model:

    * MOS6581
    * MOS8580
    * AUTO
* CIA model:

    * MOS6526
    * MOS6526R5
* Filter enable/disable
* Digi Boost toggle
* Clock modes:

    * PAL
    * NTSC
* HVSC integration
* STIL database support
* Bug List support
* Song Length database support
* Resampling:

    * `ResampleInterpolate`

## Tracker Playback

* XMP supports 100+ tracker formats
* Compatibility fallback chain:

    * XMP
    * ModTracker

---

# Remote Web UI & API

* Embedded Kestrel web server
* No separate installation required
* Angular 19 frontend served directly from Aurena
* Configurable port

    * Default: `8989`
* HTTPS support with certificate management
* Hot reload:

    * Port changes without restart
    * HTTPS changes without restart

## Web UI Features

* Full transport controls

    * Play
    * Pause
    * Next
    * Previous
    * Seek
    * Volume
* Real-time track list
* Active-track highlighting
* Album browsing
* Playlist browsing
* Playback initiation
* Search:

    * Albums
    * Tracks
    * Playlists
* Album artwork display
* Jukebox request submission

## Real-Time Sync (Server-Sent Events)

* Bidirectional desktop/web synchronization
* Automatic reconnection handling
* Retry banner
* No manual refresh required

## OpenSubsonic-Compatible API

* OpenSubsonic REST endpoint

    * Default port: `4533`
    * Configurable
    * Advertises supported extensions via `getOpenSubsonicExtensions`
* Authentication:

    * Username + token/salt (classic Subsonic)
    * `apiKey` (OpenSubsonic `apiKeyAuthentication` extension)
* Compatible clients include:

    * Symfonium
    * DSub
    * Ultrasonic
* Endpoints include browsing (`getArtists`, `getAlbumList`, `getAlbum`, `getGenres`),
  search (`search3`), artwork (`getCoverArt`), playlists (`getPlaylists`), streaming
  (`stream`), and ratings (`getStarred`, `star`, `setRating`)
* Powers AudioMuse integration

## Network Discovery

* mDNS / Avahi support
* Hostname-based access:

    * Example: `mymachine.local`

---

# Settings & Customisation

* Dark mode
* Light mode
* System auto theme
* Accent colour support:

    * Native KDE/GNOME/Windows detection
    * Custom picker
* Material Design icon set
* Configurable plugin tab order
* Per-plugin settings panels:

    * EQ
    * Crossfade
    * Audio engine
    * Media pools
    * Encoding profiles
    * SID emulation
    * AudioMuse credentials
    * Jukebox cooldown
    * Remote API

---

# Architecture Highlights

For technically minded evaluators.

* .NET 10 + Avalonia UI

    * Linux primary target
    * Windows/macOS capable
* Plugin-based architecture

    * Independently loadable plugins
    * No compile-time coupling
* SQLite database per plugin
* EF Core migrations
* Reactive event-driven UI

    * ReactiveUI
    * In-memory message bus for domain events
    * No polling
* Typed IDs throughout:

    * `AlbumId`
    * `TrackId`
    * `PlaylistId`

---

# Quick Comparison Reference

| Category                 | Aurena                                                   |
|--------------------------|----------------------------------------------------------|
| Audio engine             | GStreamer                                                |
| Equalizer                | 10-band graphic, real-time                               |
| Crossfade                | Yes, configurable                                        |
| Formats                  | MP3, FLAC, OGG, AAC, WAV + 100+ tracker/chiptune formats |
| Fingerprinting           | Chromaprint + AcoustID/MusicBrainz                       |
| CD ripping               | Yes (Linux)                                              |
| Track splitting          | Yes; silence detection + manual editing                  |
| Encoding output          | FLAC, MP3, AAC, OGG, WAV                                 |
| AI playlists             | Yes (Ollama, Gemini, OpenAI, Mistral)                    |
| Remote / streaming       | OpenSubsonic API + Angular web UI                        |
| Real-time sync           | Yes (Server-Sent Events)                                 |
| Jukebox / request queue  | Yes                                                      |
| Podcasts                 | Yes; discovery, subscriptions, downloads, streaming      |
| Track ratings            | Yes (0–5 stars, synced over OpenSubsonic)                |
| Retro formats            | SID/MOD with full emulation options                      |
| Platform                 | Linux primary; cross-platform capable                    |
| Open plugin architecture | Yes                                                      |
