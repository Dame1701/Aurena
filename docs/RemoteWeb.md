# Remote Web / Remote API

Aurena can expose a small web UI + REST/SSE API so you can control playback from a
phone, tablet, or another computer on the **same local network**. This guide covers
enabling it, generating an HTTPS certificate, and opening the firewall on **macOS** and
**Linux (UFW)**.

> The Remote API is **LAN-only by design**. It binds to IPv4 (`0.0.0.0`) on all
> interfaces and is intended for trusted home/office networks — do not port-forward it to
> the public internet.

---

## 1. Enable the Remote API

In Aurena: **Settings → Remote API**.

| Setting | Notes |
| --- | --- |
| **Enable Remote API** | Master on/off switch. |
| **Port** | Default **8989**. Pick anything 1024–65535. |
| **Enable HTTPS** | Off = plain HTTP (simplest). On = TLS, needs a certificate (below). |
| **Certificate (.pfx)** / **password** | Only when HTTPS is on. |

Click the **save** (floppy-disk) button to apply. The status line should read
**“Running on port 8989”**. If it says *Stopped* or *Error*, fix that before going further.

Once running, browse to it from the host machine itself to confirm:

```
http://localhost:8989/      (HTTP)
https://localhost:8989/     (HTTPS)
```

Loopback bypasses the firewall, so if `localhost` works but other devices can’t connect,
the firewall is the cause — see section 4/5.

---

## 2. HTTP vs HTTPS — which do I need?

- **HTTP** — zero setup. Fine for quick use on a trusted network. Traffic is unencrypted.
- **HTTPS** — encrypts traffic and is required for some browser features (e.g. installing
  the page as a home-screen app). Needs a certificate that the client device trusts.

If you only ever use HTTP, **skip section 3** entirely and go to the firewall steps.

---

## 3. Generating the HTTPS certificate

Aurena generates its **own local certificate authority (CA)** plus a server certificate —
you don’t need OpenSSL or an external CA.

1. In **Settings → Remote API**, tick **Enable HTTPS**.
2. With no certificate selected, a **Generate certificate** button (shield icon) appears
   next to *Save*. Click it and choose an output folder.
3. Aurena writes two files into that folder:
   - **`aurena-ca.crt`** — the local CA. **Install this on every client device.**
   - **`aurena-server.pfx`** — the server certificate (auto-filled into the path field).
4. Optionally set a **certificate password** *before* generating to protect the `.pfx`.
5. Click **Save**.

The server certificate is valid for this machine’s **hostname**, `hostname.local`,
`localhost`, `127.0.0.1`, and the **LAN IP detected at generation time**.

> ⚠️ The LAN IP is baked into the certificate when generated. If your router later hands
> the machine a different IP, the IP URL will show a certificate mismatch — the
> `…​.local` hostname URL keeps working regardless, so prefer that.

### Trusting the CA on a phone/tablet

Use the **Email CA certificate** button (paper-plane icon) to send `aurena-ca.crt` to
yourself (uses SMTP if configured, otherwise opens your mail client). Then:

- **iOS/iPadOS:** open the attachment → install the profile in **Settings** → then
  **Settings → General → About → Certificate Trust Settings** and enable *full trust* for
  **“Aurena Local CA”**.
- **Android:** **Settings → Security → Encryption & credentials → Install a certificate →
  CA certificate**, then pick `aurena-ca.crt`.

Until the CA is trusted, the browser will refuse the HTTPS connection.

---

## 4. macOS — firewall

macOS’s firewall is **application-based**, not port-based — you allow the *app*, not the
port.

First check whether it’s even on:

```bash
/usr/libexec/ApplicationFirewall/socketfilterfw --getglobalstate
```

If it’s **off**, nothing to do. If it’s **on**:

- A **properly signed** app gets a one-time *“allow incoming connections?”* prompt — click
  **Allow**.
- An **unsigned / ad-hoc** app (the current DMG, see section 6) is **silently blocked with
  no prompt**. Allow it manually:

```bash
sudo /usr/libexec/ApplicationFirewall/socketfilterfw --add /Applications/Aurena.app
sudo /usr/libexec/ApplicationFirewall/socketfilterfw --unblockapp /Applications/Aurena.app
```

Then **quit and relaunch Aurena** so the listener is re-created under the allow rule.

Equivalent GUI path: **System Settings → Network → Firewall → Options…**, click **+**, add
**Aurena**, set **Allow incoming connections**.

Verify it’s listening on all interfaces:

```bash
lsof -nP -iTCP:8989 -sTCP:LISTEN
# expect:  Aurena ... TCP *:8989 (LISTEN)
```

---

## 5. Linux — firewall (UFW)

UFW is **port-based**. Allow the Remote API port (default 8989/tcp). Restrict it to your
LAN subnet so it’s never exposed beyond the local network:

```bash
# Allow only from the local subnet (adjust to your network, e.g. 192.168.1.0/24)
sudo ufw allow from 192.168.1.0/24 to any port 8989 proto tcp

sudo ufw reload
sudo ufw status verbose
```

If you genuinely want it open to any interface (less safe):

```bash
sudo ufw allow 8989/tcp
```

To remove the rule later:

```bash
sudo ufw delete allow from 192.168.1.0/24 to any port 8989 proto tcp
```

Confirm Aurena is listening:

```bash
ss -ltnp | grep 8989
# expect a LISTEN on 0.0.0.0:8989
```

---

## 6. Connecting from the phone

On a device on the same Wi-Fi, open (substitute your host’s name / IP and port):

```
https://<hostname>.local:8989/      ← preferred (matches the certificate)
https://<lan-ip>:8989/              ← also valid; IP is fixed in the cert
http://<lan-ip>:8989/               ← if HTTPS is disabled
```

Find the host’s name/IP:

- **macOS:** `scutil --get LocalHostName` (append `.local`) and `ipconfig getifaddr en0`.
- **Linux:** `hostname` and `hostname -I`.

If `…​.local` doesn’t resolve on the phone, fall back to the IP URL.

---

## 7. Distributing the DMG to other (non-dev) machines

**Yes — the firewall and trust steps are the same on any Mac**, not just the build
machine, *because the current DMG is unsigned (ad-hoc)*. Each user will hit:

1. **Gatekeeper, first launch.** An unsigned app is blocked with *“Apple cannot check it
   for malicious software.”* Right-click the app → **Open** → **Open** (only needed once),
   or clear quarantine:
   ```bash
   xattr -dr com.apple.quarantine /Applications/Aurena.app
   ```
2. **Firewall.** No prompt appears for an unsigned app — each machine needs the manual
   `--add` / `--unblockapp` from section 4 (or the GUI equivalent).
3. **Certificate.** Each machine generates **its own** CA + server cert for *its* hostname
   and IP. Every phone must install **that machine’s** `aurena-ca.crt` — a CA from one
   machine is not valid for another.

All three frictions disappear once Aurena ships with a **Developer ID signature +
notarization**: Gatekeeper opens it without the right-click, and the firewall allows it
without the manual step. (Tracked with the bundling/notarization work — see
[`multi-platform-bundling.md`](multi-platform-bundling.md) and
[`building-macos.md`](building-macos.md).)

On **Linux** there’s no Gatekeeper/app-signing equivalent; only the UFW port rule
(section 5) and the per-machine certificate apply.

---

## 8. Troubleshooting

| Symptom | Likely cause / fix |
| --- | --- |
| `localhost` works, other devices can’t connect | Firewall — sections 4/5. |
| Status shows *Error: certificate…* | Wrong `.pfx` path or password; or HTTPS on with no cert — regenerate (section 3). |
| Phone: “connection is not private” / cert warning | CA not trusted on the device, or you used an IP the cert doesn’t cover — install `aurena-ca.crt` and prefer the `…​.local` URL (section 3). |
| Nothing listening (`lsof`/`ss` empty) | Remote API not enabled, or it failed to start — check the status line and the log. |
| Was crashing when a phone connected | Fixed: the server now binds IPv4 explicitly instead of dual-stack IPv6, which avoided a macOS socket-accept runtime bug. Make sure you’re on a current build. |

Logs: `~/Library/Application Support/Aurena/logs/` (macOS) or
`~/.local/share/Aurena/logs/` (Linux).
