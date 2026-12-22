# Setting up message-bus tracing — step by step

This is the hands-on guide to get a live trace waterfall of the message bus running locally. For the
design (what the spans mean, correlation/causation, the exclusion knobs) see the **Tracing** section
of `message-bus.md`.

What you'll end up with: play or skip a track in Aurena, then watch that operation — the `Publish` and
every subscriber it reached — as a waterfall in a local dashboard, with timings and any errors.

## Prerequisites

- **Docker** running locally (Docker Desktop on macOS/Windows). The viewer runs as one container.
- The **.NET SDK** if you want to launch Aurena from the command line with an env-var override.

Nothing is sent off your machine — the dashboard is a local, in-memory receiver.

## Step 1 — Start the Aspire Dashboard (the viewer)

```bash
docker run --rm -d --name aurena-aspire \
  -p 18888:18888 \
  -p 18889:18889 \
  mcr.microsoft.com/dotnet/aspire-dashboard
```

- `18888` — the web UI.
- `18889` — the OTLP/gRPC ingestion port Aurena pushes to (this is the `OtlpEndpoint` below).
- `--rm` removes the container when it stops; `-d` runs it detached.

First run pulls the image (~once). The dashboard keeps traces **in memory only** — they're wiped on
container restart, which is fine for a debugging session.

## Step 2 — Get the login link (URL + token)

The dashboard requires a one-time token, printed in its logs:

```bash
docker logs aurena-aspire 2>&1 | grep login
```

You'll get a line like:

```
Login to the dashboard at http://localhost:18888/login?t=e9a66c34a5edbfc51d23ffd092ad6cd5
```

Open that URL in a browser. (The token changes every time the container restarts — re-run the `grep`
if you recreate it.)

## Step 3 — Turn tracing on in Aurena

Tracing is **off by default**. Turn it on either by editing the shared settings file (persists across
runs) or with an environment variable (one run only).

### The settings live in the shared data directory

Aurena reads `appsettings.json` from its per-user data folder (not the copy in the repo — that's just
the seed shipped in the bundle):

| OS | Path |
|----|------|
| macOS | `~/Library/Application Support/Aurena.App/appsettings.json` |
| Windows | `%LOCALAPPDATA%\Aurena\appsettings.json` |
| Linux | `~/.local/share/Aurena.App/appsettings.json` |

### Option A — edit the shared settings file (persistent)

Set the `Tracing` block:

```json
"Tracing": {
  "Enabled": true,
  "OtlpEndpoint": "http://localhost:18889",
  "ExcludedEvents": [ "MediaEngineTrackPositionChangedEvent" ]
}
```

- `Enabled` — master switch. Off ⇒ no listener ⇒ zero overhead.
- `OtlpEndpoint` — must match the dashboard's OTLP/gRPC port from Step 1 (`18889`).
- `ExcludedEvents` — high-frequency `Publish` events to leave untraced so they don't flood the viewer
  and evict the interesting traces. Keep `MediaEngineTrackPositionChangedEvent` (the playback position
  tick); add others by `typeof(T).Name` if you find them noisy.

> `Enabled` is read once when the container's DI is built, so **changing it takes effect on the next
> Aurena launch** — a running instance won't pick it up live.

### Option B — environment variable (one run, no file edit)

Environment variables override the file (double-underscore = nested key), so you can leave the shared
file off and flip tracing on for a single launch:

```bash
Tracing__Enabled=true \
Tracing__OtlpEndpoint=http://localhost:18889 \
dotnet run --project Aurena.Mac/Aurena.Mac.csproj
```

This is the recommended way for a quick session — the committed default stays `Enabled: false`.

## Step 4 — Launch Aurena

- If you used **Option A**, just start Aurena normally.
- If you used **Option B**, the `dotnet run` above launches it with tracing on.

On startup the OTLP exporter connects to the dashboard; there's nothing else to wire.

## Step 5 — Watch a trace

1. In the dashboard (the URL from Step 2), open the **Traces** tab.
2. In Aurena, do something that publishes — **play** a track or hit **skip/next**.
3. A trace appears within a few seconds (the exporter batches, ~5s worst case). Click it for the
   waterfall — e.g. `SkipRequestedEvent → AudioPlayService → MediaEngineTrackChangedEvent →
   {NowPlayingViewModel, ScrobbleService, …}`, with per-subscriber timing and any error span in red.

The list streams live — no page refresh needed.

## Housekeeping & tips

- **Turn it off**: set `Tracing:Enabled` back to `false` (or drop the env var) and relaunch.
- **Stop the viewer**: `docker stop aurena-aspire`.
- **Traces vanished mid-session?** The dashboard's in-memory buffer is capped (~10k traces) and evicts
  the oldest in bulk. Raise it: add `-e DASHBOARD__TELEMETRYLIMITS__MAXTRACECOUNT=50000` to the
  `docker run`.
- **Empty Traces tab?** Give it a few seconds (batching); confirm `OtlpEndpoint` is `18889`; confirm
  the container is up (`docker ps`).
- **Something still too chatty?** Add its event type name to `ExcludedEvents`. (`PublishSync` events —
  audio spectrum/VU, scan ticks — are never traced regardless.)
- **Prefer a different viewer?** Anything that speaks OTLP works as a drop-in (otel-desktop-viewer,
  Jaeger all-in-one); only `OtlpEndpoint` changes.
