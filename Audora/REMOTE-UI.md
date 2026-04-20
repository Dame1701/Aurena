# Audora Remote UI — Setup

The Remote UI is a mobile-friendly web interface for controlling Audora from a phone or
another computer on your network. It provides playback controls, a track list, and search.

---

## Enabling the Remote UI

In `appsettings.json`, set:

```json
"RemoteApi": {
  "Enabled": true,
  "Port": 8989
}
```

The setting can also be changed at runtime via the Remote API settings editor in Audora —
no restart required.

---

## Accessing the UI

Once enabled, open a browser and navigate to:

```
http://<host>:8989/player
```

### On the same machine

```
http://localhost:8989/player
```

### From another device on the network

Use the host machine's IP address:

```
http://192.168.x.x:8989/player
```

To find the IP address on the host machine:

```bash
ip addr show | grep "inet " | grep -v 127
```

---

## Firewall (UFW)

If the host machine runs UFW, open the port:

```bash
sudo ufw allow 8989/tcp
sudo ufw reload
```

Verify the rule is active:

```bash
sudo ufw status
```

You should see `8989/tcp  ALLOW  Anywhere` in the list.

---

## Accessing by hostname instead of IP address

Plain hostnames (e.g. `galactica-ubunto`) are not resolved by most phones and external
devices. The options below fix this.

### Option 1 — mDNS / Avahi (recommended, no router config needed)

If Avahi is running on the host machine, the hostname is advertised on the local network
with a `.local` suffix and Android/iOS/macOS can resolve it automatically.

Check that Avahi is running:

```bash
systemctl status avahi-daemon
```

If it is not installed:

```bash
sudo apt install avahi-daemon   # Ubuntu / Debian / Linux Mint
sudo dnf install avahi          # Fedora / RHEL
sudo zypper install avahi       # openSUSE
```

Then access the UI using:

```
http://galactica-ubunto.local:8989/player
```

### Option 2 — Static DHCP + local DNS on your router

Most home routers allow you to assign a fixed IP to a device by MAC address and optionally
serve a local hostname via DNS to all devices on the network. Refer to your router's
documentation — commonly found under "DHCP reservations" or "Local DNS".

Once configured, the plain hostname (`galactica-ubunto`) will resolve on all devices without
any per-device setup.

---

## HTTPS

HTTPS is required for phones to accept the connection without warnings. You will need a
self-signed certificate signed by a local CA that you install once on each device.

### Step 1 — Generate the CA and server certificate

Replace `192.168.x.x` with your machine's local IP address and `your-machine` with your
hostname (run `hostname` to check).

```bash
# CA private key and certificate (valid 10 years)
openssl genrsa -out ~/audora-ca.key 4096
openssl req -x509 -new -key ~/audora-ca.key -days 3650 -out ~/audora-ca.crt \
  -subj "/CN=Audora Local CA/O=Audora"

# Server private key and signing request
openssl genrsa -out ~/audora-server.key 2048
openssl req -new -key ~/audora-server.key -out ~/audora-server.csr \
  -subj "/CN=your-machine.local"

# Sign with your CA (825 days — iOS rejects certificates longer than this)
openssl x509 -req -in ~/audora-server.csr \
  -CA ~/audora-ca.crt -CAkey ~/audora-ca.key -CAcreateserial \
  -out ~/audora-server.crt -days 825 \
  -extfile <(printf "subjectAltName=IP:192.168.x.x,DNS:your-machine.local\nbasicConstraints=CA:FALSE\nextendedKeyUsage=serverAuth")

# Bundle into a PFX for Kestrel (you will be prompted for a password)
openssl pkcs12 -export \
  -out ~/audora-server.pfx \
  -inkey ~/audora-server.key \
  -in ~/audora-server.crt \
  -certfile ~/audora-ca.crt
```

| File                  | Purpose                                 |
|-----------------------|-----------------------------------------|
| `~/audora-ca.crt`     | Install this on your phones             |
| `~/audora-server.pfx` | Point Audora's certificate path at this |

### Step 2 — Configure Audora

In the Remote API settings editor, enable HTTPS, browse to `~/audora-server.pfx`, and enter
the password you chose above. Hit Apply — Kestrel will restart over HTTPS immediately.

Access the UI using `https://` instead of `http://`:

```
https://your-machine.local:8989/player
```

### Step 3 — Install the CA on each device

**Android** — email yourself `audora-ca.crt`, tap the attachment, and install it as a
trusted CA under *Settings → Security → Certificates*.

**iOS** — email yourself `audora-ca.crt`, tap the attachment → *Settings → General →
VPN & Device Management* → install the profile → then go to *Settings → General →
About → Certificate Trust Settings* and toggle the CA on. (Both steps are required.)

---

## Building the Angular UI

The UI is built automatically when Audora is compiled. No manual steps are needed.

To rebuild manually:

```bash
cd Audora.Web/ClientApp
npm install
npx ng build --output-path=../../Audora.Remote/wwwroot --base-href=/
```
