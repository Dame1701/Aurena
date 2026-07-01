# Flash Aurena onto a Raspberry Pi 5

Turn a Raspberry Pi 5 into a dedicated **Aurena music player**. Flash the
downloadable image to an SD card and the Pi boots straight into fullscreen
Aurena — no desktop, no setup screens. You add your music by copying files to it
over your home network, and play out over HDMI (or a USB / Bluetooth speaker).

You don't need to be technical, and you don't need another Raspberry Pi expert.
If you can flash an SD card, you can do this.

---

## What you need

- A **Raspberry Pi 5**.
- A **microSD card**, 16 GB or larger (a faster A1/A2 card boots quicker).
- An **HDMI display** and a **micro-HDMI → HDMI** cable (the Pi 5 uses micro-HDMI).
- The official **Pi 5 USB-C power supply** (an underpowered charger causes random glitches).
- A **computer** (Windows, macOS, or Linux) with a card reader.
- **Raspberry Pi Imager** — free from <https://www.raspberrypi.com/software/>.
- Your **home network** — Wi-Fi *or* an Ethernet cable.

---

## Step 1 — Download and check the image

1. Download the latest release image — a file named like **`Aurena-Pi5-<version>.zip`** —
   and the **`SHA256SUMS.txt`** next to it, from the project's Releases page.
2. *(Recommended)* Verify the download isn't corrupted. In a terminal, from the
   folder you downloaded them to:

   - **Windows (PowerShell):**
     ```powershell
     Get-FileHash .\Aurena-Pi5-*.zip -Algorithm SHA256
     ```
     Compare the printed hash against the matching line in `SHA256SUMS.txt`.
   - **macOS / Linux:**
     ```bash
     shasum -a 256 -c SHA256SUMS.txt
     ```
     You want to see **`OK`**.

You do **not** need to unzip the image — Raspberry Pi Imager reads the `.zip` directly.

---

## Step 2 — Flash it with Raspberry Pi Imager

1. Insert the SD card into your computer and open **Raspberry Pi Imager**.
2. **Choose Device:** Raspberry Pi 5.
3. **Choose OS:** scroll to the bottom → **Use custom** → pick the
   `Aurena-Pi5-<version>.zip` you downloaded.
4. **Choose Storage:** select your SD card. **Double-check this is the card and not
   another drive — flashing erases it completely.**
5. Click **Next**. Imager asks *"Would you like to apply OS customisation settings?"* —
   choose **Edit Settings**. This step matters (see the box below), so don't skip it:
   - **Set hostname:** leave as-is (the Pi names itself `aurena` regardless).
   - **Set username and password:** choose your **own** username and a strong password.
     This is your private maintenance login — it is *not* shown anywhere in normal use.
   - **Configure wireless LAN:** enter your Wi-Fi name and password (skip if you're
     using an Ethernet cable), and set your Wi-Fi country.
   - **Set locale:** your timezone and keyboard layout.
   - *(Optional)* Under **Services**, tick **Enable SSH** only if you want remote
     command-line access later. It's not needed for normal use.
6. **Save**, then **Yes** to apply the settings, **Yes** to erase and write. Wait for
   it to finish writing and verifying, then eject the card.

> **Why you set your own password.** For your security, this image ships with **no
> built-in login** — there is no default username or password baked in that a stranger
> could look up. The credentials you enter here are generated fresh for *your* device.
> That's the whole reason we distribute a proper image instead of a copied SD card.

---

## Step 3 — First boot

1. Put the card in the Pi, connect the **HDMI display**, plug in the network cable
   (if not using Wi-Fi), and connect **power** last.
2. The **first** boot does some one-time setup — it expands to fill your SD card and
   applies your settings — so it takes a few minutes and **may reboot once by itself**.
   That's normal.
3. When it settles, you'll see **Aurena in fullscreen** with an empty library. That's it —
   the Pi is ready.

---

## Step 4 — Add your music

Your Pi appears on the network as **`aurena`** with an open **Music** folder. Copy your
music into it from any computer on the same network:

- **Windows:** open File Explorer and type **`\\aurena\Music`** in the address bar
  (or find **AURENA** under *Network*).
- **macOS:** in Finder, *Go → Connect to Server…* → **`smb://aurena.local/Music`**.
- **Linux:** in your file manager, connect to **`smb://aurena.local/Music`**.

No password is needed. Drag your albums into the **Music** folder, and Aurena scans and
adds them to the library automatically — the player is already pointed at this folder for
you, so there's nothing to configure.

> **A note on the share.** The Music folder is open to everyone on your network, with no
> password — the same way network media boxes like Lakka work, so setup stays effortless.
> It's fine on a home network you trust. It is **not** meant to be exposed to the internet,
> so don't forward network ports to it.

---

## Everyday use

There's no mouse-and-keyboard desktop — Aurena *is* the interface. A few things worth knowing:

- **Hidden system menu:** move the pointer into the **top-left corner** of the screen to
  reveal it. From there you can pick the **audio output** (HDMI, a USB DAC, or a Bluetooth
  speaker), set the **master volume**, pair **Bluetooth** speakers, and change the screen
  resolution.
- **Power button:** a **short press** shuts the Pi down cleanly; press it **again** to power
  back on. Avoid pulling the power while it's running — always shut down first.
- **Sound too quiet or silent?** Check your **TV/receiver's own volume** first — over HDMI,
  the display controls the level. Then check the master volume in the hidden menu.

---

## Updating to a newer version

For now, updating means **re-flashing** a newer release image (repeat Steps 1–3).

> **Re-flashing erases the card**, including any music you copied to it and your library.
> Keep your music files backed up on your computer, and simply copy them back over the
> share after re-flashing.

---

## Troubleshooting

| Problem | What to do |
|---|---|
| **Blank screen / no picture** | Check the **micro-HDMI** cable is in the correct Pi 5 port (the one nearest the USB-C power) and the display is on the right input. Try powering the Pi with the display already connected. |
| **No sound** | Turn up your **TV/receiver** — HDMI volume is controlled by the display. Then check the master volume and selected output in the top-left hidden menu. |
| **Can't find `aurena` on the network** | Give it a minute after boot. On Windows type **`\\aurena\Music`** directly; on Mac/Linux use **`smb://aurena.local/Music`**. Make sure the computer is on the **same network** as the Pi. |
| **Wi-Fi didn't connect** | The Wi-Fi name/password/country in *Edit Settings* (Step 2) was likely wrong — the easiest fix is to re-flash and re-enter them, or use an Ethernet cable. |
| **It never finished first boot** | Use a good-quality SD card and the **official Pi 5 power supply** — a weak card or charger is the usual cause. Re-flash onto a known-good card. |
| **Forgot to set a password** | Re-flash and complete the **Edit Settings** step in Raspberry Pi Imager (Step 2). |

---

*Building this image yourself, or deploying to a Pi you manage over SSH? See
[`README.md`](README.md) (image build) and `Aurena/RASPBERRY-PI.md` (hands-on appliance setup).*
