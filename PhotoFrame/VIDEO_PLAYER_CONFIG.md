# Video Player Configuration

PhotoFrame supports two video players: **VLC** and **MPV**. You can choose which one to use via the configuration file.

## Configuration

Add the `VideoPlayer` setting to your `photoframe-config.json`:

```json
{
  "PhotoFrame": {
    ...
    "VideoPlayer": "VLC",
    ...
  }
}
```

### Allowed Values

- `"VLC"` - Uses VLC media player (default, cross-platform)
- `"MPV"` - Uses MPV media player (Linux only, recommended for Raspberry Pi)

## Platform Support

| Player | Windows | Linux | Raspberry Pi | Notes |
|--------|---------|-------|--------------|-------|
| VLC | ? Yes | ? Yes | ? Yes | Default, widely available |
| MPV | ?? Rare | ? Yes | ? Yes | Best performance on Pi |

**Note:** If you set `VideoPlayer` to `"MPV"` on Windows, PhotoFrame will automatically fall back to VLC with a warning in the logs.

## Installation

### VLC

**Windows:**
```
Download and install from: https://www.videolan.org/vlc/
```

**Linux/Raspberry Pi:**
```bash
sudo apt install vlc
```

### MPV

**Linux/Raspberry Pi:**
```bash
sudo apt install mpv
```

## When to Use Each Player

### Use VLC when:
- ? Running on Windows
- ? Need maximum codec compatibility
- ? Default choice for most users

### Use MPV when:
- ? Running on Raspberry Pi and experiencing slow playback with VLC
- ? Want the best hardware acceleration on Linux
- ? Need the fastest, most lightweight video player
- ? Want minimal CPU/memory usage

## Configuration Examples

### Example 1: Windows Configuration
```json
{
  "PhotoFrame": {
    "FolderPath": "C:\\PhotoFrame\\Cache",
    "VideoPlayer": "VLC",
    ...
  }
}
```

### Example 2: Raspberry Pi Configuration (Performance)
```json
{
  "PhotoFrame": {
    "FolderPath": "/home/pi/photoframe/cache",
    "VideoPlayer": "MPV",
    ...
  }
}
```

### Example 3: Raspberry Pi Configuration (Compatibility)
```json
{
  "PhotoFrame": {
    "FolderPath": "/home/pi/photoframe/cache",
    "VideoPlayer": "VLC",
    ...
  }
}
```

## Video Player Behavior

### VLC
- Launches in fullscreen mode
- Automatically exits after video finishes
- Hides video title/controls
- Uses hardware acceleration (`--avcodec-hw=any`)

### MPV
- Launches in fullscreen mode
- Automatically exits after video finishes (`--keep-open=no`)
- Extremely lightweight and fast
- Excellent hardware acceleration support
- Best choice for Raspberry Pi

## Logging

All video player operations are logged. Check your logs to see which player is being used:

```
VideoPlayer: Playing video via VLC: video.mp4
VideoPlayer: Launching VLC with arguments: --fullscreen --play-and-exit ...
```

or

```
VideoPlayer: Playing video via MPV: video.mp4
VideoPlayer: Launching MPV with arguments: --fullscreen --keep-open=no ...
```

## Troubleshooting

### Video won't play
1. Check that the selected video player is installed
2. Verify the `VideoPlayer` setting in config is correct
3. Check logs for error messages

### Slow playback on Raspberry Pi
1. Switch from VLC to MPV:
   ```json
   "VideoPlayer": "MPV"
   ```
2. Restart PhotoFrame

### MPV not found
If you get "Failed to start MPV process":
```bash
# Install MPV
sudo apt install mpv

# Verify installation
which mpv
```

### VLC not found on Windows
If you get "VLC not found on Windows":
1. Download VLC from https://www.videolan.org/vlc/
2. Install to default location
3. Restart PhotoFrame

## Performance Comparison

| Feature | VLC | MPV |
|---------|-----|-----|
| CPU Usage (Pi) | Higher | Lower |
| Startup Time | Slower | Faster |
| Memory Usage | Higher | Lower |
| Codec Support | Excellent | Excellent |
| Hardware Accel | Good | Excellent |
| UI Overhead | Some | None |

## Advanced: Custom Video Players

The video player system is designed to be extensible. If you want to add support for another player:

1. Add the player name to `AllowedValuesAttribute` in `PhotoFrameConfig.cs`
2. Add a new `Create{Player}StartInfo` method in `VideoPlayer.cs`
3. Update the player selection logic in `PlayVideoAsync`

## Summary

- **Default:** VLC (works everywhere)
- **Raspberry Pi Performance:** Use MPV (fast, lightweight)
- **Windows:** VLC only (MPV rare on Windows)
- **Change:** Edit `photoframe-config.json` and set `"VideoPlayer": "VLC"` or `"VideoPlayer": "MPV"`
