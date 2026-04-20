# Media Engine Configuration

Audora supports two media playback engines that can be swapped at runtime via configuration.

## Supported Engines

### VLC (LibVLCSharp)

- **Mature and stable** - Well-tested cross-platform media player
- **Wide format support** - Handles almost any audio/video format
- **Default engine** - Used if no configuration is specified

### GStreamer

- **Better performance** - Lower overhead for audio playback
- **More control** - Greater flexibility for audio processing
- **Cross-platform** - Works on Linux, Windows, Mac
- **Recommended for Linux** - Native GStreamer integration

## Switching Engines

Edit `appsettings.json` and change the `MediaEngine.Engine` setting:

### Use VLC

```json
{
  "MediaEngine": {
    "Engine": "VLC"
  }
}
```

### Use GStreamer

```json
{
  "MediaEngine": {
    "Engine": "GStreamer"
  }
}
```

## Installation Requirements

### VLC Engine

**Linux:**

```bash
sudo apt-get install vlc libvlc-dev    # Debian/Ubuntu
sudo dnf install vlc vlc-devel         # Fedora/RHEL
```

**Windows:** VLC libraries are included via NuGet package

**Mac:**

```bash
brew install vlc
```

### GStreamer Engine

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

**Windows:** Download GStreamer runtime from https://gstreamer.freedesktop.org/download/

**Mac:**

```bash
brew install gstreamer gst-plugins-base gst-plugins-good gst-plugins-bad gst-plugins-ugly
```

## Implementation Details

Both engines implement the `IMediaPlayerEngine` interface:

```csharp
public interface IMediaPlayerEngine
{
    PlayerState State { get; }
    float Position { get; set; }
    void Load(Track track);
    void Play();
    void Pause();
}
```

### Event Publishing

Both engines publish the same events via the message bus:

- `MediaEngineTrackPositionChangedEvent` - Position updates (throttled to 250ms)
- `MediaPlayerStateChangedEvent` - State changes (Playing, Paused, NoMedia)
- `MediaEngineTrackPlaybackFinishedEvent` - Track finished playing

### Performance Optimizations

Both engines throttle position updates to max 4 per second (250ms) to prevent overwhelming the message bus.

## Troubleshooting

### GStreamer "Failed to create playbin element"

- Ensure GStreamer is installed: `gst-inspect-1.0 playbin`
- Check that `gstreamer-sharp-netcore` package is installed

### VLC "LibVLC is not initialized"

- Ensure VLC is installed on the system
- On Linux, verify `/usr/lib/libvlc.so` exists
- On Windows, check that VLC runtime is in PATH

## Future Enhancements

- Support for audio effects/equalizer (GStreamer pipeline elements)
- CD ripping support (GStreamer cdparanoiasrc)
- Network streaming (both engines support this)
- Visualization support (GStreamer spectrum analyzer)
