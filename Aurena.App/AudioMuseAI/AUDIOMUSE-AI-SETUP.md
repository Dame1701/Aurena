# Aurena + AudioMuse-AI Setup Guide

This guide walks through connecting [AudioMuse-AI](https://github.com/NeptuneHub/AudioMuse-AI)
to Aurena so it can analyse your music library and generate AI-powered playlists.

AudioMuse-AI is a self-hosted Docker application. It talks to Aurena using the Subsonic/Navidrome
REST API, which is built into Aurena and enabled via Settings.

---

## Prerequisites

- **Docker** and **Docker Compose** installed on your machine
- **Aurena** running with at least one album scanned into the library
- The AudioMuse-AI files (see step 1 below)

---

## Step 1 — Get the AudioMuse-AI files

Download the Navidrome variant of the AudioMuse-AI Docker Compose setup.
You can grab the files directly from the AudioMuse-AI GitHub repository,
or copy them from wherever you have stored them.

The files you need are:

- `docker-compose-navidrome.yaml`
- `env.development` (you will rename/copy this to `.env`)

Place them in a folder of your choice, e.g. `~/AudiomuseAI/`.

---

## Step 2 — Enable the Subsonic server in Aurena

1. Open Aurena and go to **Editors → Settings**.
2. Scroll to the **Subsonic Server** section.
3. Tick **Enable Subsonic server**.
4. Set a **Port** (default `4533` is fine — leave it unless something else uses that port).
5. Set a **Username** and **Password** (e.g. `aurena` / `mypassword`).
   A blank password is allowed for local use but a password is recommended.
6. Click **Apply**.
7. The status label should change to **Running on port 4533**.

> If the status says **Failed**, another application may already be using that port.
> Try a different port number and click Apply again.

---

## Step 3 — Allow Docker to reach Aurena (Linux only)

Docker containers cannot use `localhost` to reach your host machine — they need a special
hostname. On Linux you also need to open a firewall rule so the container's traffic can
reach Aurena's port.

The `docker-compose-navidrome.yaml` file pins the Docker network to a fixed subnet
(`172.19.0.0/24`) so this rule never needs changing, even after container restarts.

First, check which firewall tool you are using — then follow the matching section below:

```bash
sudo ufw status        # if this works and shows active/inactive, you have UFW
sudo iptables -L       # fallback — raw iptables
```

---

### If you have UFW (Uncomplicated Firewall)

UFW is the default firewall tool on Ubuntu and many Debian-based distros. Rules added
through UFW persist across reboots automatically — no extra steps needed.

```bash
sudo ufw allow from 172.19.0.0/24 to any port 4533 proto tcp
```

If you changed the port in Step 2, replace `4533` with your port number.

> **Do not install `iptables-persistent` if you are using UFW.** The two tools manage
> iptables rules independently and will conflict with each other. The `iptables-persistent`
> installer will offer to remove UFW — if you accept, you will lose all your existing
> UFW rules. Stick with whichever tool you already have.

---

### If you are using raw iptables (no UFW)

Add the rule directly:

```bash
sudo iptables -I INPUT -s 172.19.0.0/24 -p tcp --dport 4533 -j ACCEPT
```

**Make the rule survive reboots** by installing `iptables-persistent`:

```bash
sudo apt install iptables-persistent   # Ubuntu / Debian / Mint
sudo dnf install iptables-services     # Fedora / RHEL
```

Then save the current rules:

```bash
sudo iptables-save | sudo tee /etc/iptables/rules.v4
```

> If `iptables-persistent` is already installed, just run the `iptables-save` line —
> the service will restore the rules automatically on every boot.

---

## Step 4 — Configure the Docker Compose files

### 4a — Edit `docker-compose-navidrome.yaml`

Add `extra_hosts` to **both** the `audiomuse-ai-flask` and `audiomuse-ai-worker` services
so they can resolve your host machine:

```yaml
services:
  audiomuse-ai-flask:
    image: ghcr.io/neptunehub/audiomuse-ai:latest
    extra_hosts:
      - "host.docker.internal:host-gateway"
    ...

  audiomuse-ai-worker:
    image: ghcr.io/neptunehub/audiomuse-ai:latest
    extra_hosts:
      - "host.docker.internal:host-gateway"
    ...
```

### 4b — Create the `.env` file

Copy `env.development` to `.env` in the same folder:

```bash
cp env.development .env
```

Edit `.env` and set the Navidrome section to point at Aurena:

```
NAVIDROME_URL=http://host.docker.internal:4533
NAVIDROME_USER=aurena
NAVIDROME_PASSWORD=mypassword
```

Use the same username, password, and port you set in Aurena's Settings (Step 2).

---

## Step 5 — Start AudioMuse-AI

```bash
cd ~/AudiomuseAI
docker compose --env-file env.development -f docker-compose-navidrome.yaml up -d
```

> **Important:** The env file is only read when containers start. Any time you edit
> `env.development` — to change the model name, credentials, or any other setting — you
> must re-run the command above to apply the changes. `up -d` detects what has changed
> and recreates only the affected containers automatically.

---

## Step 6 — Verify the connection

Test that the AudioMuse-AI container can reach Aurena before trying the UI:

```bash
docker exec audiomuse-ai-flask-app \
  curl -s "http://host.docker.internal:4533/rest/ping.view?u=aurena&p=mypassword&v=1.16.1&c=test&f=json"
```

You should see:

```json
{"subsonic_response":{"status":"ok","version":"1.16.1"}}
```

If you see a timeout or connection error, go back to Step 3 and check the firewall rule
and the bridge interface name.

---

## Step 7 — Use AudioMuse-AI

1. Open `http://localhost:8000` in your browser (or whatever `FRONTEND_PORT` is set to).
2. Log in with the `AUDIOMUSE_USER` / `AUDIOMUSE_PASSWORD` from your `.env`.
3. Click **Analyze** to start indexing your library from Aurena.
4. Once analysis is complete you can use natural-language prompts to generate playlists.
   AudioMuse-AI will create the playlists directly in Aurena via the Subsonic API.

---

## Speeding up analysis — running multiple workers

The analysis worker can be scaled to run in parallel and process multiple albums at once.
The initial library analysis is CPU-bound (CLAP audio embeddings) rather than LLM-bound,
so additional workers make a real difference.

### How many workers?

Check how many CPU cores you have and how loaded they currently are:

```bash
nproc                  # total logical cores
htop                   # live per-core usage (press q to quit)
```

As a starting point:

- Each worker uses roughly 1–2 cores during CLAP analysis
- Leave 2–4 cores free for the rest of the system
- On a 16-core machine, **6–8 workers** is a reasonable ceiling

Watch CPU usage in `htop` for a minute or two after scaling up — if all cores are pegged
at 100% back off by one or two workers.

### Scaling workers up

```bash
cd ~/AudiomuseAI
docker compose --env-file env.development -f docker-compose-navidrome.yaml \
  up --scale audiomuse-ai-worker=6 -d
```

Replace `6` with however many workers you want. The compose file is already set up to
support this — no config changes needed.

Check they are all running:

```bash
docker compose --env-file env.development -f docker-compose-navidrome.yaml ps
```

### Scaling back down

```bash
docker compose --env-file env.development -f docker-compose-navidrome.yaml \
  up --scale audiomuse-ai-worker=1 -d
```

---

## Diagnostics — reading the logs

AudioMuse-AI tends to swallow errors silently in the UI. When something is wrong, the
container logs are the only reliable source of truth.

### Stream live logs

```bash
cd ~/AudiomuseAI

# Worker (analysis jobs, Subsonic API calls)
docker compose --env-file env.development -f docker-compose-navidrome.yaml \
  logs -f audiomuse-ai-worker

# Flask app (API requests, Ollama calls, playlist generation)
docker compose --env-file env.development -f docker-compose-navidrome.yaml \
  logs -f audiomuse-ai-flask
```

Press `Ctrl+C` to stop following.

### Filter for errors only

```bash
docker compose --env-file env.development -f docker-compose-navidrome.yaml \
  logs --tail=200 audiomuse-ai-worker \
  | grep -iE "error|exception|fail|timeout|refused"

docker compose --env-file env.development -f docker-compose-navidrome.yaml \
  logs --tail=200 audiomuse-ai-flask \
  | grep -iE "error|exception|fail|timeout|refused"
```

### Verify Ollama is working

Check the model is present:

```bash
docker exec audiomuse-ollama ollama list
```

You should see `llama3.1:8b` in the list. If it is missing, pull it:

```bash
docker exec audiomuse-ollama ollama pull llama3.1:8b
```

Test inference from the host:

```bash
curl -s http://localhost:11434/api/generate -d '{"model":"llama3.1:8b","prompt":"Reply with only the word OK","stream":false}'
```

More importantly, test from inside the flask container — this is what AudioMuse actually uses:

```bash
docker exec audiomuse-ai-flask-app curl -s http://ollama:11434/api/generate -d '{"model":"llama3.1:8b","prompt":"Reply with only the word OK","stream":false}'
```

A working response looks like:

```
{"model":"llama3.1:8b","response":"OK","done":true,"done_reason":"stop",...}
```

| Result                               | Meaning                                                                       |
|--------------------------------------|-------------------------------------------------------------------------------|
| JSON response with `"response":"OK"` | Working correctly                                                             |
| `404 Not Found`                      | Model is not loaded — run `ollama pull llama3.2`                              |
| `Could not resolve host: ollama`     | Containers are not on the same network — bring the stack down and up together |
| Connection refused / timeout         | Ollama container is not running — check `docker compose ps`                   |

> **Note:** On CPU-only machines (no GPU), inference takes 10–30 seconds even for short
> prompts. With a GPU it drops to 1–3 seconds. The first request after startup is always
> slower as the model loads into VRAM — this is normal.

---

### Common things to look for

| Log message                                            | What it means                                                                          |
|--------------------------------------------------------|----------------------------------------------------------------------------------------|
| `Connection to host.docker.internal timed out`         | Firewall rule is missing — see Step 3                                                  |
| `could not translate host name "postgres"`             | Transient startup race — usually self-resolves                                         |
| `404 Not Found for url '.../api/generate'`             | Ollama model not loaded — run `docker exec audiomuse-ollama ollama pull llama3.2`      |
| `job stopped by user, moving job to FailedJobRegistry` | A worker job was killed mid-run (usually a restart) — normal after a container restart |
| `Max retries exceeded`                                 | Container cannot reach Aurena — check firewall and that Aurena is running              |

---

## Understanding AudioMuse — limitations and prompt expectations

Before troubleshooting unexpected results, it helps to understand what AudioMuse actually
does under the hood and what it is — and is not — designed to handle.

### How AudioMuse works

AudioMuse uses two separate systems in combination:

1. **CLAP (audio embeddings)** — During library analysis, AudioMuse downloads each track,
   runs it through a CLAP machine learning model, and stores a numerical fingerprint of
   how the audio *sounds*. This is what the long analysis phase produces.

2. **LLM (language model)** — When you submit a prompt, the LLM interprets what you want
   in terms of audio characteristics (mood, energy, tempo, texture) and translates that
   into a CLAP search query. AudioMuse then finds tracks whose audio fingerprint best
   matches those characteristics.

The key thing to understand is that **AudioMuse works entirely on how music sounds, not
on metadata like artist name, album, genre tag, or release year.** It has no concept of
who recorded a track — only what it sounds like.

### What AudioMuse is good at

Prompts that describe a sound, mood, or feeling work well:

- "Upbeat energetic guitar rock for working out"
- "Melancholy acoustic music for a rainy afternoon"
- "90s Britpop with jangly guitars and deadpan vocals"
- "Dark ambient electronica with heavy bass"
- "Driving motorway music, mid-tempo, not too heavy"
- "Something that sounds like a Sunday morning"

These give the LLM enough to translate into useful audio characteristics, and CLAP can
find tracks that genuinely match the sound you are describing.

### What AudioMuse cannot do reliably

**Artist or band requests** — Asking for "songs by Blur" or "give me 10 tracks from
Radiohead" will not work as expected. The LLM may interpret the request as a sound
profile (e.g. "Britpop, indie guitar, mid-tempo") and CLAP will then return any tracks
in your library that sound like that — not necessarily anything by that artist. You may
get zero tracks from the artist you asked for.

For artist-specific playlists, use Aurena's built-in filtering directly.

**Exact song counts** — The LLM cannot reliably control how many songs AudioMuse returns.
Even if you write "give me exactly 10 songs", AudioMuse may return 50 or 100. Aurena
addresses this with a **Max songs** control in the AI panel that hard-caps the result
after it is returned, regardless of what AudioMuse sends back.

**Recently added tracks** — Tracks that have not yet been through the CLAP analysis will
not appear in results. If your library analysis is still running, results will only draw
from the portion that has been analysed so far.

**Very specific sonic descriptions** — The CLAP model works on broad audio characteristics.
Highly specific requests like "songs in the key of D minor at 120bpm" are beyond what
CLAP can match against.

### Choosing a better model for prompts

The quality of the LLM affects how well your prompt is interpreted. The models ranked
from best to worst for this task on typical hardware:

| Model             | Size      | VRAM needed | Quality                                                     |
|-------------------|-----------|-------------|-------------------------------------------------------------|
| Gemini (via API)  | Cloud     | None        | Best — large model, excellent instruction following         |
| `llama3.1:8b`     | 8B params | ~5 GB       | Good — recommended for local use                            |
| `llama3.2:latest` | 3B params | ~2 GB       | Basic — designed for edge/mobile devices, limited reasoning |

With a GTX 1080 (8 GB VRAM), `llama3.1:8b` is the largest Llama model that fits and
gives significantly better results than `llama3.2`. Despite the lower version number,
3.1:8b beats 3.2 because it has nearly three times the parameters.

> **Note:** The model name in the AudioMuse UI must exactly match what `ollama list`
> shows — including the tag (e.g. `llama3.1:8b` not `llama3.1`). A mismatch silently
> falls through to a 404 and AudioMuse returns the same result every time.

### What to do when you get the same playlist every time

If every prompt returns identical results, work through these checks in order:

1. **Check the model name matches exactly** — open the AudioMuse UI settings and compare
   the model name against `docker exec audiomuse-ollama ollama list`
2. **Check Ollama is reachable from the flask container:**
   ```bash
   docker exec audiomuse-ai-flask-app curl -s http://ollama:11434/api/generate -d '{"model":"llama3.1:8b","prompt":"Reply with only the word OK","stream":false}'
   ```
   If this returns nothing or an error, Ollama is not reachable — bring the stack down
   and up together to re-join the Docker network.
3. **Check the analysis is complete** — if the library scan is still running, the CLAP
   search pool is small and results will repeat. Check worker logs for progress.
4. **Check flask logs for errors** while generating a playlist:
   ```bash
   docker compose --env-file env.development -f docker-compose-navidrome.yaml logs -f audiomuse-ai-flask
   ```

---

## Troubleshooting

| Symptom                                                | Likely cause                                                                           | Fix                                                             |
|--------------------------------------------------------|----------------------------------------------------------------------------------------|-----------------------------------------------------------------|
| Status stays "Applying…" in Aurena Settings            | The server failed to bind                                                              | Check the Aurena log for errors; try a different port           |
| `No new albums to analyze` immediately                 | Container cannot reach Aurena                                                          | Step 3 — firewall rule                                          |
| Curl from container times out                          | Firewall rule missing or wrong subnet                                                  | Repeat Step 3 and verify the rule is in place                   |
| Curl returns `{"status":"failed","error":{"code":40}}` | Wrong username or password                                                             | Check NAVIDROME_USER / NAVIDROME_PASSWORD match Aurena Settings |
| Analysis restarts from scratch after a reboot          | Firewall rule was not persisted                                                        | Step 3 — make the rule survive reboots                          |
| Analysis says completed but playlist results are poor  | Ollama model was missing during analysis — CLAP embeddings stored but LLM calls failed | Re-run analysis; check logs for Ollama 404 errors               |
| Playlists don't appear in Aurena                       | Playlist plugin not loaded                                                             | Ensure the Playlists plugin tab is visible in Aurena            |

---

## GPU acceleration (NVIDIA only)

Enabling GPU access for the Ollama container reduces inference time from 10–30 seconds
down to 1–3 seconds for playlist generation. The `llama3.2` model is 2 GB and fits
comfortably in 8 GB of VRAM.

### Why this is a host-level step, not a compose step

The `docker-compose-navidrome.yaml` file already has the GPU `deploy` block enabled for
the Ollama service. However, Docker itself needs to know how to talk to the GPU — that
requires the **NVIDIA Container Toolkit** to be installed on the host machine first.
This is a one-time host setup step that cannot be done from inside a compose file.

### Install the NVIDIA Container Toolkit

Run each command separately so you can spot any failures:

```bash
curl -fsSL https://nvidia.github.io/libnvidia-container/gpgkey \
  | sudo gpg --dearmor -o /usr/share/keyrings/nvidia-container-toolkit-keyring.gpg
```

```bash
echo "deb [signed-by=/usr/share/keyrings/nvidia-container-toolkit-keyring.gpg] https://nvidia.github.io/libnvidia-container/stable/deb/$(dpkg --print-architecture) /" \
  | sudo tee /etc/apt/sources.list.d/nvidia-container-toolkit.list
```

```bash
sudo apt update && sudo apt install -y nvidia-container-toolkit
```

```bash
sudo nvidia-ctk runtime configure --runtime=docker
```

```bash
sudo systemctl restart docker
```

> **If `apt` cannot find `nvidia-container-toolkit`:** The toolkit repo may not yet have a
> package for your distro version (common on very new Ubuntu releases). The `echo` command
> above uses the direct architecture URL rather than a distro-specific list, which works
> around this. If it still fails, check what is available:
> ```bash
> curl -s https://nvidia.github.io/libnvidia-container/stable/deb/amd64/ | grep nvidia-container-toolkit
> ```

> **If the `gpg` command prompts to overwrite:** The keyring file already exists from a
> previous attempt — skip the first command and continue from the `echo` step.

Then bring the whole stack back up so all containers join the same network:

```bash
cd ~/AudiomuseAI
docker compose --env-file env.development -f docker-compose-navidrome.yaml up -d
```

### Verify Ollama is using the GPU

Check the Ollama logs for GPU detection — you should see a line like:

```
inference compute ... NVIDIA GeForce GTX 1080 ... type=discrete total="8.0 GiB"
```

```bash
docker compose --env-file env.development -f docker-compose-navidrome.yaml logs ollama | grep "inference compute"
```

Then run a test inference. The first request will be slightly slower as the model loads
into VRAM — subsequent requests will be much faster:

```bash
docker exec audiomuse-ai-flask-app curl -s http://ollama:11434/api/generate -d '{"model":"llama3.2","prompt":"Reply with only the word OK","stream":false}'
```

A working GPU response completes in 1–3 seconds. In the JSON response, `load_duration`
reflects the one-time VRAM load cost — `eval_duration` is the actual inference time and
will be very short on GPU.

> **Important:** Test Ollama from inside the `audiomuse-ai-flask-app` container, not just
> from the host. The flask container uses the hostname `ollama` to reach it — if they are
> not on the same Docker network the host test passes but AudioMuse still cannot reach it.

### If you get "could not select device driver nvidia"

The toolkit is not installed or Docker was not restarted after installation. Work through
the install steps above from the beginning. If Ollama fails to start entirely (not shown
in `docker compose ps`), run it in the foreground to see the error directly:

```bash
docker compose --env-file env.development -f docker-compose-navidrome.yaml up ollama
```

### If Ollama cannot resolve hostname from the flask container

If the flask container gets `Could not resolve host: ollama`, the containers are not on
the same Docker network. This happens when containers were started at different times or
the network got out of sync. Bring everything down and back up together:

```bash
docker compose --env-file env.development -f docker-compose-navidrome.yaml down
docker compose --env-file env.development -f docker-compose-navidrome.yaml up -d
```

---

## Notes for automated install scripts and alternative hardware

If you are building a script to automate this setup on a fresh machine, the host-level
prerequisites need to be handled before the compose stack is started.

### What you need to deploy from scratch

The only files you need to carry across to a new machine are:

- `docker-compose-navidrome.yaml` — defines the full container stack
- `env.development` — all configuration: credentials, model name, ports, API keys

Everything else (container images, volumes, the Ollama model) is downloaded or created
on first run.

### Fresh install order

The env file is only read when containers start, so the sequence matters:

1. **Install Docker and Docker Compose**
2. **Install NVIDIA Container Toolkit** (if the machine has an NVIDIA GPU — skip otherwise)
   ```bash
   curl -fsSL https://nvidia.github.io/libnvidia-container/gpgkey \
     | sudo gpg --dearmor -o /usr/share/keyrings/nvidia-container-toolkit-keyring.gpg
   echo "deb [signed-by=/usr/share/keyrings/nvidia-container-toolkit-keyring.gpg] https://nvidia.github.io/libnvidia-container/stable/deb/$(dpkg --print-architecture) /" \
     | sudo tee /etc/apt/sources.list.d/nvidia-container-toolkit.list
   sudo apt update && sudo apt install -y nvidia-container-toolkit
   sudo nvidia-ctk runtime configure --runtime=docker
   sudo systemctl restart docker
   ```
3. **Add the firewall rule** to allow Docker containers to reach Aurena (see Step 3)
4. **Edit `env.development`** — set credentials, Navidrome URL, model name, and API token
5. **Start the stack** — the env file is read at this point:
   ```bash
   docker compose --env-file env.development -f docker-compose-navidrome.yaml up -d
   ```
6. **Pull the Ollama model** — wait ~30 seconds for Ollama to be ready, then:
   ```bash
   docker exec audiomuse-ollama ollama pull llama3.1:8b
   ```
7. **Verify the Subsonic connection** from inside the container (see Step 6)

### Updating configuration after first run

Any time you change `env.development`, re-run step 5 to apply it:

```bash
docker compose --env-file env.development -f docker-compose-navidrome.yaml up -d
```

Docker detects what has changed and recreates only the affected containers. You do not
need to run `down` first — `up -d` is safe to re-run at any time.

### Raspberry Pi 5 considerations

A Raspberry Pi 5 is **ARM64** and has no NVIDIA GPU, so the GPU section above does not
apply. Before investing time in an RPi install path, verify the following:

- **ARM64 image support:** Check that `ghcr.io/neptunehub/audiomuse-ai:latest` is
  published for `linux/arm64`. Many self-hosted Docker projects only publish `amd64` and
  will silently run under emulation or fail to start on ARM hardware.
- **Analysis performance:** CLAP audio embedding is CPU-intensive. The RPi 5 will analyse
  your library significantly slower than a desktop machine — expect analysis to take much
  longer than on a 16-core x86 machine.
- **GPU acceleration:** The RPi 5's VideoCore GPU is not supported by the NVIDIA Container
  Toolkit. Ollama inference will run on CPU only.

---

## Updating the port or credentials

1. Change the values in Aurena **Settings → Subsonic Server** and click **Apply**.
2. Update `NAVIDROME_URL` / `NAVIDROME_USER` / `NAVIDROME_PASSWORD` in `.env`.
3. Restart the containers:
   ```bash
   docker compose -f docker-compose-navidrome.yaml down
   docker compose -f docker-compose-navidrome.yaml up -d
   ```
4. If you changed the port, update the firewall rule.

   **UFW:**
   ```bash
   sudo ufw delete allow from 172.19.0.0/24 to any port OLD_PORT proto tcp
   sudo ufw allow from 172.19.0.0/24 to any port NEW_PORT proto tcp
   ```

   **Raw iptables:**
   ```bash
   sudo iptables -D INPUT -s 172.19.0.0/24 -p tcp --dport OLD_PORT -j ACCEPT
   sudo iptables -I INPUT -s 172.19.0.0/24 -p tcp --dport NEW_PORT -j ACCEPT
   sudo iptables-save | sudo tee /etc/iptables/rules.v4
   ```
