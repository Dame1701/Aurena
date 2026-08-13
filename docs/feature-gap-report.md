0sApplication name	Aurena
API key	567dcd558d35af9fb19f72a545992a68
Shared secret	abed1f4b0672a01d32422b2051c48586
Registered to	damiencgreen# Aurena — Feature Gap Report

**Date:** 2026-08-12
**Author:** Claude (Opus 4.8), at Damien's request

**Method:** Cross-referenced `docs/FEATURES.md` and `docs/FEATURE-SUMMARY.md` (the maintained
competitive comparison) against the 79 merged PRs and the actual source. Several gaps flagged in the
older `docs/aurena-recommendations.md` (2026-08-05) have since shipped — each was re-verified against
current code, separating the genuinely-still-missing from the already-closed.

---

## Already closed since the last recommendations pass (credit where due)

- **Loudness / ReplayGain** — shipped (PR #49, provenance-aware track/album levelling). The #2 item on
  the old list is done.
- **Playlist export** — M3U8 sidecar + `.zip` bundling (PRs #32, #81, #79).
- **Playlist import** — linked "imported" playlists from an `.m3u8`, by reference (no copy). Closes gap 1d.
- **Subsonic transcoding** — on-the-fly (PR #43).
- **HTTPS for RemoteWeb** — now configurable (`RemoteWebSettings.HttpsEnabled` + certificate
  path/password). Partially closes the TLS gate.
- **Outbound scrobbling (ListenBrainz + Last.fm)** — shipped (branch `feature/listenbrainz-scrobbling`).
  Both services scrobble at once, independently, over a durable per-target outbox that survives outages and
  restarts (eligibility = the standard half-or-4-minutes rule, retro/looping tunes included). Last.fm
  connects via an in-app browser handshake (loopback listener, no password); the old Subsonic `scrobble`
  no-op is now real, so desktop and phone plays flow through one stream. Closes the #1 competitive gap in §2
  and the `scrobble` half of gap 1c. *(Also fixed two latent auto-advance blind spots found on the way:
  scrobbles and local play-counts now count album tracks that start on their own, not just manually-started
  ones.)*
- **Screenshots + downloadable builds** — the showcase page
  (<https://dame1701.github.io/aurena-showcase/>) now carries the full visual proof (album wall,
  now-playing, EQ, library grid, metadata editor, retro browser, smart playlists, phone player,
  podcasts), a 2-minute quickstart video, and v1.0.0.0-beta binaries for Linux (AppImage), macOS
  (Apple silicon) and Windows (x64) on GitHub Releases. Closes the #1 adoption blocker (gap 1f).

---

## 1. Critical gaps — features a user will expect and notice missing

**a) No manual play queue / "Up Next" on the desktop.** ✅ **Addressed (PR #82, `feature/play-queue`).**
"Play Next" / "Add to Queue" row actions feed an editable "Up Next" queue that drains before the active
collection resumes where it would have been (transport panel with remove/clear; survives relaunch). Built as
a permanent `QueueNavigator` decorator + `PlayQueueService` over the mode navigators. (`Repeat` gained
repeat-one earlier via the loop-mode reframe, PR #81.) — *original gap below.*
Playback was driven entirely by the active *collection* + play mode (`TrackPlayMode` = Normal/Shuffle/Repeat,
`AudioPlayService` navigators). There was no "Play Next" / "Add to Queue" / editable up-next list outside the
Jukebox — table-stakes in MusicBee, foobar2000, Plexamp, and every mainstream player.

**b) Favourites / "love".** ✅ **Done (server + desktop).** Favourites are now a real cross-cutting concept —
`IFavouriteService` / `FavouriteService`, keyed by `(SourceId, TrackId)` in `Aud_TrackFavourite`, modelled
exactly on Ratings (in-memory cache + write-through, `TrackFavouriteChangedEvent`). The Subsonic
`star`/`unstar` endpoints persist favourites against the track's owning source, `getStarred`/`getStarred2`
return the favourited songs, and `SubsonicSongDto` now carries `starred`/`userRating`. On the desktop a
`FavouriteToggleControl` (heart) sits next to the rating stars on album, retro and playlist rows, syncing
live with the phone via the bus. From a phone or the desktop you can now favourite as well as rate.
*Deferred:* album/artist-level favourites (Subsonic `star` `albumId`/`artistId` are accepted but ignored),
and a dedicated Favourites view/filter (would join `IsFavourite` into the smart-playlist index). — *original
gap below.*
Favourites / "love" didn't exist as a concept — only 1–5 ratings. Consequently the Subsonic
`star`/`unstar` endpoints were no-op stubs. From a phone you could rate but not favourite.

**c) Subsonic surface still has silent-discard stubs.** ✅ **Closed.** `savePlayQueue`/`getPlayQueue` made
real (PR #82); `scrobble` made real (branch `feature/listenbrainz-scrobbling`) — it now publishes a
`RemotePlaybackScrobbledEvent` that updates local play history *and* feeds outbound scrobbling, so a phone
play counts and scrobbles the same as a desktop one. No silent-discard stubs remain on this surface.

**d) Playlist import.** ✅ **Done.** Imports an exported `.m3u8` as a *linked* "imported" playlist
("link, don't ingest"): rows reference the audio files in place — no copy, no media
pool — via a new `ImportedTrackSource : ITrackSource` that resolves each row's absolute `LinkedFilePath`,
so imports play and export through the same seam as albums/retro. Toolbar button + drag-drop `.m3u8` onto
the Playlists tab; `M3uPlaylistParser` (read counterpart to `M3uPlaylistFormatter`); a "linked" corner
badge with a "Linked to: <path>" tooltip and a "Locate in file system" context action; Delete now on all
user playlists (removes DB rows only, leaves linked files). Persisted via `Playlist.ImportedFromPath` +
`PlaylistTrack.LinkedFilePath`. Deferred: Subsonic streaming of imported tracks (resolves via
`ILibrarySource`, which imported rows don't join — desktop-only for now). — *original gap below.*
Export existed (`M3uPlaylistFormatter` was write-only) but there was no importer. Collectors expect
playlists to move *in* as well as out.

**e) No lyrics** (synced/LRC or fetched) — verified absent (only icon-pack noise). A commonly-expected
now-playing feature.

**f) Adoption blockers: screenshots + downloads.** ✅ **Addressed.** The showcase page
(<https://dame1701.github.io/aurena-showcase/>) now provides the visual proof (album wall, now-playing,
EQ, library grid, metadata editor, retro browser, smart playlists, phone player, podcasts), a 2-minute
quickstart video, and v1.0.0.0-beta downloads for Linux (AppImage), macOS (Apple silicon) and Windows
(x64) via GitHub Releases. *Remaining:* the in-repo `README.md:43`/`:58` still say "_Screenshots coming
soon._" / "**Downloads coming soon.**" — point them at the showcase page and releases. — *original gap
below.*
For a product this feature-rich, *no visual proof and no build* was the biggest real-world adoption
blocker — bigger than any single feature.

## 2. Competitive gaps — what rivals have that Aurena doesn't

- ~~**Outbound scrobbling (Last.fm / ListenBrainz)**~~ ✅ **Shipped** (branch
  `feature/listenbrainz-scrobbling`) — both services at once, durable per-target delivery, retro included,
  Last.fm browser-connect. The single highest-want item for this audience is done. *(deferred: the live
  "now playing" ping — cosmetic; the recorded scrobble is the feature.)*
- **Internet radio** — absent. Small, widely expected (foobar, MusicBee, Kodi all have it).
- **Casting / network output** (Chromecast, AirPlay, DLNA/UPnP, Sonos) and **multi-room** — absent. The
  Pi appliance does local output only. This is Plexamp/Roon/BubbleUPnP territory and a notable
  "let-down" for a network-first player.
- **Artist/album enrichment** — bios, related artists, discography-gap ("you're missing these").
  Roon/Picard collector catnip; Aurena already has MusicBrainz plumbing to build on.
- **Duplicate detection / dedupe** — the app already fingerprints (Chromaprint→AcoustID); exposing it as
  a dedupe tool is low-hanging fruit competitors charge for.
- **Full mobile browse + offline in the web client** — it's a genuine installable PWA but scoped to
  control/search/jukebox; album/artist walls and offline downloads are missing, so it can't yet replace
  a Subsonic mobile app for browsing.
- **macOS CD ripping** — Linux-only by design (ioctl). Deliberate and documented, but
  drutil/DiscRecording or libcdio would close it on the most common desktop.

## 3. Security gates — hard prerequisites before *any* public exposure

The app is LAN-only by design; these aren't bugs, but they gate the "expose the Subsonic server
anywhere" ambition:

- **No inbound auth throttling / failed-login lockout.** The `IRateLimiter`/`IRateLimiterRegistry`
  infrastructure exists but is **outbound-only** — every consumer is MusicBrainz, AcoustID, artwork, or
  podcast-directory calls. Nothing throttles credential-guessing on the request pipeline.
- **Subsonic single-user, plaintext credential, blank-password = open access** (`SubsonicAuth.cs:86`).
  No multi-user model. Note the protocol *requires* a recoverable password (token = `md5(password+salt)`),
  so the fix is perimeter-hardening (TLS, prefer `apiKey`, disable legacy `p=` off-loopback, never allow
  blank-password on a non-loopback bind), not hashing the store.
- **Web UI / Jukebox auth is Aurena's own scheme and *can* be done right** — hash+salt (argon2/bcrypt),
  rate-limit, session/token management. That's where proper credential storage belongs.

## 4. Known technical debt (from the reviews, not shipping-blockers)

The 2026-08-12 review rates the code "unusually high-quality." Open items: finish the fire-and-forget
cleanup (~4 real-I/O `_ = XAsync()` sites bypass `FireAndForget.Run` — `WorkflowsHubViewModel:330`, the
three album actions); make `PlayingTrackCollection` `volatile` (arm64 visibility); split `SkinService`.
From the older `CODE_REVIEW.md` backlog: F3 (file-skip trusting length over content) and F7/F8
(out-of-order listen-state saves, SSE torn read) are the silent-failure kind worth clearing.

---

## Recommended priority order

| # | Item | Why now | Effort |
|---|------|---------|--------|
| 1 | ~~**Screenshots + a downloadable build**~~ | ✅ Done — [showcase page](https://dame1701.github.io/aurena-showcase/) + v1.0.0.0-beta GitHub Releases (only in-repo README links still to update) | Low (packaging exists) |
| 2 | ~~**Manual play queue / "Up Next" + "Play Next"**~~ | ✅ Done — PR #82 | Medium |
| 3 | ~~**Favourites + Subsonic `star` + `scrobble`**~~ | ✅ Done — favourites (server + desktop); Subsonic `scrobble` now real (`feature/listenbrainz-scrobbling`) | Low–Medium |
| 4 | ~~**Outbound scrobbling (ListenBrainz/Last.fm)**~~ | ✅ Done — `feature/listenbrainz-scrobbling` (both services, durable, retro) | Low |
| 5 | ~~**Playlist import**~~ ✅ done + **lyrics** + **internet radio** | Cheap expected-features cluster | Low each |
| 6 | **Inbound auth hardening** (rate-limit/lockout, kill blank-password off-loopback) | Gate before any public exposure | Medium |
| 7 | **Casting / network output** | Biggest *differentiator* gap vs Plexamp/Roon | High |

**Bottom line:** the core engine, retro support, EQ, loudness, skinning, and architecture are genuinely
ahead of the field. The **editable play queue**, **screenshots + downloads**, and now **outbound
scrobbling to ListenBrainz + Last.fm** (with the Subsonic `scrobble` stub finally real) are all in — so the
collector/audiophile "stream and scrobble anywhere" story is essentially complete. What remains is the
cheap expected-features cluster (**lyrics**, **internet radio**), and the two big-ticket items: **casting /
network output** (the differentiator gap vs Plexamp/Roon) and the **inbound-auth security gate** before any
public exposure.
