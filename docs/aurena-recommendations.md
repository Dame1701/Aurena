# Aurena — Product Recommendations

_Derived from a code-verified competitive review (2026-08-05). Every gap below was
confirmed against the actual source, not just the docs. Ordered by priority._

## Priority order

1. **Ship visual proof.** The README says screenshots and downloads are both
   "coming soon." For a product this feature-rich, having *no screenshots and no
   build* is the single biggest adoption blocker right now. Ship both first.

2. **ReplayGain / loudness normalisation.** Verified absent (zero hits in code).
   This is the one audiophile feature skipped in favour of the flashier genre
   Auto-EQ — and it's arguably more requested than EQ. Add per-track/album volume
   levelling. Table stakes for the collector audience.

3. **Finish the Subsonic surface.** `star`/`unstar`, `savePlayQueue`/`getPlayQueue`,
   and `scrobble` are currently no-op stubs (`WriteOkAsync`) — they return OK
   without persisting anything, while `setRating`/`getStarred` are real. Result:
   from a phone you can rate but not favourite, there's no play-queue resume, and
   mobile play history is silently discarded. Low effort, and it directly fixes
   the "stream on the go" story already advertised.

4. **Outbound scrobbling (ListenBrainz / Last.fm).** Verified absent. Cheap to add
   and exactly what the collector/audiophile audience wants — that crowd tracks
   listening obsessively.

5. **Playlist import/export + internet radio.** Both verified absent (no
   M3U/XSPF/PLS, no radio). Both small, both expected. Collectors expect to move
   playlists in and out; internet radio streams are cheap.

6. **Build the community around the closed core — don't open it.** Free +
   closed-source is a proven, thriving model: MusicBee, foobar2000, AIMP, and
   (crucially) **Plex** — closed *and* a LAN network server — all succeed at
   exactly what Aurena is. MusicBee is the model to emulate, not a counterexample
   to fear. Its community isn't code contributors; it's a forum, a skin ecosystem,
   and a documented plugin API around a closed core. Aurena already has both
   pieces: an open skin system (`.skin` packs) and a plugin architecture. The two
   things actually worth doing:
   - **Document the plugin API and ship an example "shell" plugin project.** Skins
     are already open *and* documented (`docs/creating-skins.md`); the plugin
     architecture is open but **undocumented**. Write the plugin author guide and
     provide a bare-framework starter project so third parties can build against
     the host without reverse-engineering it. This is what turns "extensible in
     principle" into an actual ecosystem.
   - **Signal sustainability.** The real user-facing risk of free closed software
     isn't the licence — it's "what happens when the solo author stops?", which
     bites harder for a *network server people build a workflow around* than for a
     swappable player. A visible maintenance story (donations/Patreon, or a paid
     "pro" tier) neutralises this without opening the source. Note the FOSS-leaning
     self-hosted-server niche (Navidrome/Jellyfin) is the *only* axis where closed
     counts against you; on the desktop-player axis (MusicBee/foobar) it's the
     norm.

7. **Lead marketing with the differentiators.** The local-LLM/MCP control of the
   whole player and retro-as-first-class (SID, trackers *and* AY) are the
   years-ahead features — currently buried as items #5 and #8 in the feature list.
   Lead with them.

## Network security — hard prerequisite before any public exposure

Aurena is currently designed as a **local-network-only** server, and it should not
be exposed to the public internet until the perimeter is hardened. This is a gate
on the entire "play it anywhere / expose the Subsonic server publicly" ambition —
not a blocker for the current LAN-only design. Verified current state:

- **No TLS/SSL** on the Subsonic or RemoteWeb Kestrel listeners — credentials and
  streams cross the wire in the clear.
- **No rate limiting and no failed-login lockout** anywhere in the request
  pipeline — nothing throttles credential-guessing.
- **Single-user, plaintext-stored credential.** Subsonic auth
  (`SubsonicAuth.Authenticate`) checks one configured `Username`/`Password`, with a
  blank password meaning **open access**. There is no multi-user model.

### Important constraint: the Subsonic password *cannot* be hashed at rest

The Subsonic/OpenSubsonic protocol requires the server to hold a **recoverable**
password, because token auth is `t = md5(password + salt)` and the server must
recompute that hash itself. MD5 is mandated by the spec. So "properly hashed
username/password" is fundamentally incompatible with the Subsonic endpoint — you
can't bcrypt a credential the protocol needs in plaintext-equivalent form.

That splits the work into two tracks:

1. **Subsonic endpoint — harden at the perimeter, not the credential store.**
   - Require TLS (terminate at Kestrel, or document a reverse-proxy/HTTPS setup).
   - Prefer the OpenSubsonic **`apiKey`** path over `u/p`/token, and consider
     disabling legacy plaintext (`p=`) auth for non-local requests.
   - Add rate limiting + failed-attempt lockout at the middleware layer.
   - Never allow the blank-password "open access" mode on a non-loopback bind.
2. **Web UI / Jukebox auth — this is Aurena's own scheme and *can* be done right.**
   Hash + salt stored passwords (bcrypt/argon2), rate-limit and lock out failed
   logins, and add real session/token management. This is where "proper hashed
   un/pw" belongs.

Until both tracks are done, keep the default bind local-only and make public
exposure an explicit, documented opt-in.

## Secondary / nice-to-have

- **Lyrics** (synced/LRC + fetch) — verified absent.
- **Casting / network output** (Chromecast/AirPlay/DLNA/UPnP/Sonos) and multi-room
  — verified absent; the Pi appliance does local output only.
- **Full mobile browse + offline** — the web client is a genuine mobile-first
  installable app, but scoped to control/search/jukebox; album/artist walls and
  offline downloads are missing.
- **Duplicate detection / dedupe** — the app already fingerprints; expose it as a
  dedupe tool.
- **Artist/album enrichment** — bios, related artists, discography-gap
  ("you're missing these") — the Roon/Picard-style collector catnip.
- **macOS CD ripping** — ripping is Linux-only (ioctl); drutil/DiscRecording or
  libcdio would close the gap on the most common desktop.

## Known technical debt to keep an eye on

From the internal `codebase-analysis-docs/CODE_REVIEW.md` backlog (F2–F9): async DB
I/O on the workflow scheduler's admission loop (F2), file-skip trusting length over
content (F3), torn reads in the SSE snapshot (F8), out-of-order fire-and-forget
listen-state saves (F7), and a crossfade cancel-window race (F9). None block
shipping, but F3/F7/F8 are the silent-failure kind.
