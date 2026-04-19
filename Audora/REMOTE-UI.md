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

## Building the Angular UI

The UI is built automatically when Audora is compiled. No manual steps are needed.

To rebuild manually:

```bash
cd Audora.Web/ClientApp
npm install
npx ng build --output-path=../../Audora.Remote/wwwroot --base-href=/
```
