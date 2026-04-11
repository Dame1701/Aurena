# Audora + AudioMuse-AI Setup Guide

This guide walks through connecting [AudioMuse-AI](https://github.com/NeptuneHub/AudioMuse-AI)
to Audora so it can analyse your music library and generate AI-powered playlists.

AudioMuse-AI is a self-hosted Docker application. It talks to Audora using the Subsonic/Navidrome
REST API, which is built into Audora and enabled via Settings.

---

## Prerequisites

- **Docker** and **Docker Compose** installed on your machine
- **Audora** running with at least one album scanned into the library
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

## Step 2 — Enable the Subsonic server in Audora

1. Open Audora and go to **Editors → Settings**.
2. Scroll to the **Subsonic Server** section.
3. Tick **Enable Subsonic server**.
4. Set a **Port** (default `4533` is fine — leave it unless something else uses that port).
5. Set a **Username** and **Password** (e.g. `audora` / `mypassword`).
   A blank password is allowed for local use but a password is recommended.
6. Click **Apply**.
7. The status label should change to **Running on port 4533**.

> If the status says **Failed**, another application may already be using that port.
> Try a different port number and click Apply again.

---

## Step 3 — Allow Docker to reach Audora (Linux only)

Docker containers cannot use `localhost` to reach your host machine — they need a special
hostname. On Linux you also need to open a firewall rule so the container's traffic can
reach Audora's port.

### 3a — Allow traffic from Docker to Audora

The `docker-compose-navidrome.yaml` file pins the Docker network to a fixed subnet
(`172.19.0.0/24`) so this rule never needs changing, even after container restarts:

```bash
sudo iptables -I INPUT -s 172.19.0.0/24 -p tcp --dport 4533 -j ACCEPT
```

If you changed the port in Step 2, replace `4533` with your port number.

### 3c — Make the rule survive reboots

```bash
sudo iptables-save | sudo tee /etc/iptables/rules.v4
```

> **Note:** If `/etc/iptables/` does not exist, install `iptables-persistent`:
> ```bash
> sudo apt install iptables-persistent   # Ubuntu / Debian / Mint
> sudo dnf install iptables-services     # Fedora / RHEL
> ```
> Then repeat the `iptables-save` command.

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

Edit `.env` and set the Navidrome section to point at Audora:

```
NAVIDROME_URL=http://host.docker.internal:4533
NAVIDROME_USER=audora
NAVIDROME_PASSWORD=mypassword
```

Use the same username, password, and port you set in Audora's Settings (Step 2).

---

## Step 5 — Start AudioMuse-AI

```bash
cd ~/AudiomuseAI
docker compose -f docker-compose-navidrome.yaml up -d
```

---

## Step 6 — Verify the connection

Test that the AudioMuse-AI container can reach Audora before trying the UI:

```bash
docker exec audiomuse-ai-flask-app \
  curl -s "http://host.docker.internal:4533/rest/ping.view?u=audora&p=mypassword&v=1.16.1&c=test&f=json"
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
3. Click **Analyze** to start indexing your library from Audora.
4. Once analysis is complete you can use natural-language prompts to generate playlists.
   AudioMuse-AI will create the playlists directly in Audora via the Subsonic API.

---

## Troubleshooting

| Symptom | Likely cause | Fix |
|---|---|---|
| Status stays "Applying…" in Audora Settings | The server failed to bind | Check the Audora log for errors; try a different port |
| `No new albums to analyze` immediately | Container cannot reach Audora | Step 3 — firewall rule |
| Curl from container times out | Wrong bridge interface in iptables rule | Repeat Step 3a and use the correct interface name |
| Curl returns `{"status":"failed","error":{"code":40}}` | Wrong username or password | Check NAVIDROME_USER / NAVIDROME_PASSWORD match Audora Settings |
| Playlists don't appear in Audora | Playlist plugin not loaded | Ensure the Playlists plugin tab is visible in Audora |

---

## Updating the port or credentials

1. Change the values in Audora **Settings → Subsonic Server** and click **Apply**.
2. Update `NAVIDROME_URL` / `NAVIDROME_USER` / `NAVIDROME_PASSWORD` in `.env`.
3. Restart the containers:
   ```bash
   docker compose -f docker-compose-navidrome.yaml down
   docker compose -f docker-compose-navidrome.yaml up -d
   ```
4. If you changed the port, update the iptables rule:
   ```bash
   # Remove old rule (replace OLD_PORT and INTERFACE with your values)
   sudo iptables -D INPUT -i INTERFACE -p tcp --dport OLD_PORT -j ACCEPT
   # Add new rule
   sudo iptables -I INPUT -i INTERFACE -p tcp --dport NEW_PORT -j ACCEPT
   # Save
   sudo iptables-save | sudo tee /etc/iptables/rules.v4
   ```
