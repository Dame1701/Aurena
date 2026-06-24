# Aurena Remote UI — Setup

The Remote UI is a mobile-friendly web interface for controlling Aurena from a phone or
another computer on your network. It provides playback controls, a track list, and search.

---

## Enabling the Remote UI

In `appsettings.json`, set:

```json
"RemoteWeb.Plugin": {
  "Enabled": true,
  "Port": 8989
}
```

The setting can also be changed at runtime via the Remote Web settings editor in Aurena —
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
openssl genrsa -out ~/aurena-ca.key 4096
openssl req -x509 -new -key ~/aurena-ca.key -days 3650 -out ~/aurena-ca.crt \
  -subj "/CN=Aurena Local CA/O=Aurena"

# Server private key and signing request
openssl genrsa -out ~/aurena-server.key 2048
openssl req -new -key ~/aurena-server.key -out ~/aurena-server.csr \
  -subj "/CN=your-machine.local"

# Sign with your CA (825 days — iOS rejects certificates longer than this)
openssl x509 -req -in ~/aurena-server.csr \
  -CA ~/aurena-ca.crt -CAkey ~/aurena-ca.key -CAcreateserial \
  -out ~/aurena-server.crt -days 825 \
  -extfile <(printf "subjectAltName=IP:192.168.x.x,DNS:your-machine.local\nbasicConstraints=CA:FALSE\nextendedKeyUsage=serverAuth")

# Bundle into a PFX for Kestrel (you will be prompted for a password)
openssl pkcs12 -export \
  -out ~/aurena-server.pfx \
  -inkey ~/aurena-server.key \
  -in ~/aurena-server.crt \
  -certfile ~/aurena-ca.crt
```

| File                  | Purpose                                 |
|-----------------------|-----------------------------------------|
| `~/aurena-ca.crt`     | Install this on your phones             |
| `~/aurena-server.pfx` | Point Aurena's certificate path at this |

### Step 2 — Configure Aurena

In the Remote Web settings editor, enable HTTPS, browse to `~/aurena-server.pfx`, and enter
the password you chose above. Hit Apply — Kestrel will restart over HTTPS immediately.

Access the UI using `https://` instead of `http://`:

```
https://your-machine.local:8989/player
```

### Step 3 — Install the CA on each device

**Android** — email yourself `aurena-ca.crt`, tap the attachment, and install it as a
trusted CA under *Settings → Security → Certificates*.

**iOS** — email yourself `aurena-ca.crt`, tap the attachment → *Settings → General →
VPN & Device Management* → install the profile → then go to *Settings → General →
About → Certificate Trust Settings* and toggle the CA on. (Both steps are required.)

---

## Building the Angular UI

The UI is built automatically when Aurena is compiled. No manual steps are needed.

To rebuild manually:

```bash
cd Aurena.Web/ClientApp
npm install
npx ng build --output-path=../../Plugins/Core/RemoteWeb.Plugin/wwwroot --base-href=/
```
