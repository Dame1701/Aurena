# Media Engine Configuration

Aurena uses **GStreamer** for media playback. Plugins contribute their own playback paths
(e.g. album files, retro/chiptune formats) through engine contributors, all routed through a
single GStreamer-backed engine.

## Engine

### GStreamer

- **Low overhead** for audio playback
- **Fine-grained control** over audio processing (EQ, crossfade, spectrum, PCM bridging)
- **Cross-platform** — Linux, Windows, macOS
- **Native Linux integration**

The active engine is recorded in `appsettings.json`:

```json
{
  "MediaEngine": {
    "Engine": "GStreamer"
  }
}
```

## Installation Requirements

**Linux:**

```bash
# Debian/Ubuntu
sudo apt-get install libgstreamer1.0-dev \
    gstreamer1.0-plugins-base \
    gstreamer1.0-plugins-good \
    gstreamer1.0-plugins-bad \
    gstreamer1.0-plugins-ugly

# Fedora/RHEL
sudo dnf install gstreamer1-devel \
    gstreamer1-plugins-base \
    gstreamer1-plugins-good \
    gstreamer1-plugins-bad-free \
    gstreamer1-plugins-ugly-free
```

**Windows:** The official GStreamer runtime is bundled with the app at publish time — no separate
install required.

**macOS:**

```bash
brew install gstreamer gst-plugins-base gst-plugins-good gst-plugins-bad gst-plugins-ugly
```

## Implementation Details

Engines implement the `IMediaPlayerEngine` interface (`Aurena.Core/Services/IMediaPlayerEngine.cs`):

```csharp
public interface IMediaPlayerEngine
{
    PlayerState State { get; }
    float Position { get; set; }
    float Volume { get; set; }
    bool IsMuted { get; set; }
    bool IsSeeking => false;
    TimeSpan Duration => TimeSpan.Zero;

    void Load(ITrack track);
    void Play();
    void Pause();
    void Stop();
    void PreloadNextTrack(ITrack? track);
    void CommitCrossfade();

    event EventHandler<TrackId>? PlaybackFinished;
    event EventHandler<PlayerState>? StateChanged;
    event EventHandler<(float Position, TimeSpan Duration)>? PositionChanged;
}
```

### Events

The engine raises C# events as playback progresses:

- `PositionChanged` — position and duration updates
- `StateChanged` — state transitions (Playing, Paused, NoMedia)
- `PlaybackFinished` — the current track finished playing

## Troubleshooting

### GStreamer "Failed to create playbin element"

- Ensure GStreamer is installed: `gst-inspect-1.0 playbin`
- Check that the bundled runtime is present (`gstreamer/win-x64` beside `Aurena.exe` on Windows,
  `Contents/Frameworks/GStreamer.framework` in a macOS release)

## Future Enhancements

- Network streaming improvements
- Additional visualization support (GStreamer spectrum analyzer)
