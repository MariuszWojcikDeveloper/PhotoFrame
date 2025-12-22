# Audio Control Testing Guide

## Quick Start Testing

### 1. Start the Application
```bash
cd PhotoFrame
dotnet run
```

The API server will start on port 5000 (or your configured port).

### 2. Test with the Web UI

Open your browser and navigate to:
```
http://localhost:5000
```

You should now see a new **"Audio Control"** card with:
- ??? **Volume Slider** - Drag to adjust volume (0-100%)
- ?? **Mute/Unmute Button** - Click to toggle mute
- ?? **Refresh Button** - Reload current audio state
- ?? **Output Device Selector** - Choose audio output (especially useful on Raspberry Pi for HDMI vs headphone jack)

### 3. Test with curl (Command Line)

#### Get Current Volume
```bash
curl http://localhost:5000/api/audio/volume
```
Expected: `{"volume":75}`

#### Set Volume to 50%
```bash
curl -X POST http://localhost:5000/api/audio/volume \
  -H "Content-Type: application/json" \
  -d "{\"volume\":50}"
```
Expected: `{"success":true,"volume":50}`

#### Get Mute State
```bash
curl http://localhost:5000/api/audio/mute
```
Expected: `{"muted":false}`

#### Mute Audio
```bash
curl -X POST http://localhost:5000/api/audio/mute \
  -H "Content-Type: application/json" \
  -d "{\"muted\":true}"
```
Expected: `{"success":true,"muted":true}`

#### Get Available Devices
```bash
curl http://localhost:5000/api/audio/devices
```
Expected (example):
```json
{
  "devices": [
    {"id":"0","name":"Speakers (High Definition Audio)","isDefault":true},
    {"id":"1","name":"Headphones","isDefault":false}
  ]
}
```

#### Get Current Device
```bash
curl http://localhost:5000/api/audio/device
```

#### Change Audio Device
```bash
curl -X POST http://localhost:5000/api/audio/device \
  -H "Content-Type: application/json" \
  -d "{\"deviceId\":\"1\"}"
```

### 4. Test with PowerShell (Windows)

```powershell
# Get volume
Invoke-RestMethod http://localhost:5000/api/audio/volume

# Set volume to 75%
$body = @{volume=75} | ConvertTo-Json
Invoke-RestMethod http://localhost:5000/api/audio/volume -Method Post -Body $body -ContentType "application/json"

# Mute
$body = @{muted=$true} | ConvertTo-Json
Invoke-RestMethod http://localhost:5000/api/audio/mute -Method Post -Body $body -ContentType "application/json"

# Get devices
Invoke-RestMethod http://localhost:5000/api/audio/devices
```

## Expected Behavior

### Windows
? **Volume Control**: Should work immediately, adjusting system volume  
? **Mute Toggle**: Should mute/unmute system audio  
? **Device List**: Shows all active audio output devices  
?? **Device Switching**: May require admin rights (Windows limitation)

### Raspberry Pi
? **Volume Control**: Works via PulseAudio or ALSA  
? **Mute Toggle**: Works via PulseAudio or ALSA  
? **Device List**: Shows HDMI, headphone jack, etc.  
? **Device Switching**: Fully supported (switch between HDMI and headphones)

## Troubleshooting

### "Audio control not available on this platform"

**Windows:**
1. Verify NAudio package was restored:
```bash
dotnet restore
```

2. Check if Windows Audio Service is running:
```powershell
Get-Service Audiosrv
```

**Raspberry Pi:**
1. Install PulseAudio:
```bash
sudo apt install pulseaudio pulseaudio-utils
```

2. Or install ALSA:
```bash
sudo apt install alsa-utils
```

3. Test manually:
```bash
# PulseAudio
pactl get-sink-volume @DEFAULT_SINK@

# ALSA
amixer get Master
```

### Volume changes but no sound

**Windows:**
- Check if the correct output device is selected in Windows Sound Settings
- Verify speakers/headphones are plugged in and powered on

**Raspberry Pi:**
```bash
# Check audio output
sudo raspi-config
# Navigate to: System Options ? Audio ? Choose HDMI or Headphones

# Test audio
speaker-test -t wav -c 2
```

### Device list is empty

**Windows:**
- Ensure at least one audio device is enabled in Sound Settings
- Check Device Manager for audio driver issues

**Raspberry Pi:**
```bash
# List available sinks
pactl list sinks short

# Or with ALSA
aplay -l
```

## Integration with PhotoFrame

The audio controls work alongside your photo/video slideshow:

1. **Video Playback**: Volume applies to VLC video playback
2. **Remote Control**: Adjust volume from any device on your network
3. **Device Switching**: On Raspberry Pi, switch between HDMI TV audio and headphones
4. **Mute During Slideshows**: Mute audio without pausing the slideshow

## Testing Checklist

- [ ] Web UI loads and shows Audio Control card
- [ ] Volume slider moves smoothly and updates the percentage
- [ ] Dragging volume slider actually changes system volume
- [ ] Mute button toggles between ?? and ??
- [ ] Mute button actually mutes/unmutes system audio
- [ ] Device selector shows available audio devices
- [ ] Changing device actually switches audio output
- [ ] Refresh button reloads current audio state
- [ ] curl commands return proper JSON responses
- [ ] Audio controls persist after page refresh

## Next Steps

Once basic testing is complete:

1. **Test on Raspberry Pi**: Deploy to your Pi and test HDMI vs headphone switching
2. **Test with Videos**: Play a video and adjust volume/mute while it's playing
3. **Test from Phone**: Access the web UI from your phone on the same network
4. **Customize**: Adjust the styling to match your preferences

## Keyboard Shortcuts (Optional Enhancement)

Future enhancement ideas:
- `M` key to toggle mute
- `Up/Down` arrows to adjust volume
- `1-9` keys for volume presets

These can be easily added to the existing JavaScript if desired.
