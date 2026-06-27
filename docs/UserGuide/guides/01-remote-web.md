# Remote Web — control Aurena from your phone

Aurena can publish a small web app so you can control playback from a phone, tablet,
or another computer on the **same local network**. This guide walks through turning it
on, the optional HTTPS setup, opening your firewall, and testing it end to end.

> **LAN-only by design.** The Remote Web server listens on your local network only. Do
> not port-forward it to the public internet.

---

## Turn it on

Open **Settings → Remote API**.

[SCREENSHOT: Settings window with the Remote API section selected, showing the Enable toggle, Port field, and status line]

| Setting | What it does |
| --- | --- |
| **Enable Remote API** | Master on/off switch. |
| **Port** | The port the server listens on. Default **8989**; any value 1024–65535 is fine. |
| **Enable HTTPS** | Off = plain HTTP (simplest). On = encrypted, but needs a certificate (see below). |
| **Certificate (.pfx) / password** | Only used when HTTPS is on. |

Click the **Save** (floppy-disk) button to apply. The status line should change to
**“Running on port 8989”**. If it reads *Stopped* or *Error*, sort that out before
continuing.

[SCREENSHOT: Status line reading "Running on port 8989" after saving]

### Quick check on the host machine

On the computer running Aurena, open a browser and go to:

```
http://localhost:8989/        (if HTTPS is off)
https://localhost:8989/       (if HTTPS is on)
```

If the player loads, the server is working. `localhost` bypasses the firewall — so if
this works but your phone can't connect later, the firewall is the culprit (see
*Open the firewall* below).

[SCREENSHOT: The Aurena web player loaded in a desktop browser at localhost:8989]

---

## HTTP or HTTPS — which do I need?

- **HTTP** — zero setup. Fine on a trusted home network. Traffic is unencrypted.
- **HTTPS** — encrypts traffic and unlocks some browser features (like installing the
  page as a home-screen app). It needs a certificate your phone trusts.

If you're happy with HTTP, **skip the next section** and go straight to the firewall.

---

## Set up HTTPS (optional)

Aurena generates its **own local certificate authority (CA)** and a matching server
certificate — no OpenSSL or external service needed.

1. In **Settings → Remote API**, tick **Enable HTTPS**.
2. With no certificate selected yet, a **Generate certificate** (shield) button appears
   next to *Save*. Click it and choose an output folder.

   [SCREENSHOT: Remote API section with HTTPS enabled, highlighting the Generate certificate shield button]

3. Aurena writes two files into that folder:
   - **`aurena-ca.crt`** — the local CA. **Install this on every phone/tablet.**
   - **`aurena-server.pfx`** — the server certificate (its path auto-fills the field).
4. *(Optional)* set a **certificate password** *before* generating, to protect the `.pfx`.
5. Click **Save**.

The certificate is valid for this machine's **hostname**, `hostname.local`, `localhost`,
`127.0.0.1`, and the **LAN IP at the time you generated it**.

> ⚠️ The LAN IP is baked into the certificate. If your router later gives the machine a
> different IP, the IP-based URL will show a certificate warning — the `…​.local`
> hostname URL keeps working, so prefer that one.

### Trusting the CA on a phone or tablet

Use the **Email CA certificate** (paper-plane) button to send `aurena-ca.crt` to
yourself. Then install it:

- **iOS / iPadOS:** open the attachment → install the profile in **Settings** → then
  **Settings → General → About → Certificate Trust Settings** and switch on *full trust*
  for **“Aurena Local CA”**.
- **Android:** **Settings → Security → Encryption & credentials → Install a certificate →
  CA certificate**, then choose `aurena-ca.crt`.

Until the CA is trusted, the browser will refuse the HTTPS connection.

[SCREENSHOT: iOS Certificate Trust Settings screen with "Aurena Local CA" toggled on]

---

## Open the firewall

### macOS

macOS's firewall is **application-based** — you allow the *app*, not the port. First check
whether it's even on (Terminal):

```bash
/usr/libexec/ApplicationFirewall/socketfilterfw --getglobalstate
```

If it's **off**, there's nothing to do. If it's **on**:

- A **signed** app shows a one-time *“allow incoming connections?”* prompt — click **Allow**.
- An **unsigned / ad-hoc** build is silently blocked with no prompt. Allow it manually:

```bash
sudo /usr/libexec/ApplicationFirewall/socketfilterfw --add /Applications/Aurena.app
sudo /usr/libexec/ApplicationFirewall/socketfilterfw --unblockapp /Applications/Aurena.app
```

Then **quit and relaunch Aurena** so the listener is recreated under the allow rule.

### Linux (UFW)

UFW is port-based. Allow the Remote API port, restricted to your LAN subnet:

```bash
sudo ufw allow from 192.168.1.0/24 to any port 8989 proto tcp
sudo ufw reload
```

---

## Connect from your phone

On a device on the same Wi-Fi, open (substitute your host name / IP and port):

```
https://<hostname>.local:8989/      ← preferred (matches the certificate)
https://<lan-ip>:8989/              ← also valid
http://<lan-ip>:8989/               ← if HTTPS is disabled
```

Find the host's name / IP:

- **macOS:** `scutil --get LocalHostName` (append `.local`), and `ipconfig getifaddr en0` for the IP.
- **Linux:** `hostname`, and `hostname -I` for the IP.

[SCREENSHOT: The Aurena web player open on a phone, showing playback controls]

---

## Test it end to end

1. **Server is up.** Status line reads *Running on port 8989* and `localhost` loads the player.
2. **It's listening on all interfaces** (not just loopback):
   ```bash
   # macOS
   lsof -nP -iTCP:8989 -sTCP:LISTEN     # expect: Aurena ... TCP *:8989 (LISTEN)
   # Linux
   ss -ltnp | grep 8989                 # expect a LISTEN on 0.0.0.0:8989
   ```
3. **Phone connects** via the `…​.local` URL and the player loads.
4. **Controls work both ways.** Press play/pause and skip on the phone — the desktop
   app should follow. Change tracks on the desktop — the phone should update within a
   second (the web app receives live updates over a push connection).

---

## Troubleshooting

| Symptom | Likely cause / fix |
| --- | --- |
| `localhost` works, other devices can't connect | Firewall — see *Open the firewall*. |
| Status shows *Error: certificate…* | Wrong `.pfx` path or password, or HTTPS on with no cert — regenerate. |
| Phone: “connection is not private” | CA not trusted on the device, or you used an IP the cert doesn't cover — install `aurena-ca.crt` and prefer the `…​.local` URL. |
| Nothing listening (`lsof` / `ss` empty) | Remote API not enabled, or it failed to start — check the status line. |

Logs live in `~/Library/Application Support/Aurena/logs/` (macOS) or
`~/.local/share/Aurena/logs/` (Linux).
