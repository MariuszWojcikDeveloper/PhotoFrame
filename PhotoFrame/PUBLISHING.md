# Publishing PhotoFrame - Fixed

## Issue Resolution

### Problem
Publishing for Linux failed with:
```
error CS0246: The type or namespace name 'NAudio' could not be found
```

### Root Cause
The `Condition` attribute on the NAudio package reference wasn't working correctly during publish:
```xml
<PackageReference Include="NAudio" Version="2.2.1" Condition="'$(RuntimeIdentifier)' == '' OR $(RuntimeIdentifier.StartsWith('win'))" />
```

### Solution
Removed the condition and include NAudio unconditionally:
```xml
<PackageReference Include="NAudio" Version="2.2.1" />
```

**Why this works:**
- NAudio is a .NET Standard 2.0 library - it's cross-platform compatible
- On Windows: NAudio provides full audio control functionality
- On Linux: NAudio package is present but unused (LinuxAudioController uses pactl/amixer instead)
- No runtime issues because the app registers the correct controller based on platform in `App.axaml.cs`

## Publishing Commands

### Windows (x64)
```bash
dotnet publish PhotoFrame/PhotoFrame.csproj -c Release -r win-x64 --self-contained
```

Output: `PhotoFrame/bin/Release/net9.0/win-x64/publish/`

### Linux (x64)
```bash
dotnet publish PhotoFrame/PhotoFrame.csproj -c Release -r linux-x64 --self-contained
```

Output: `PhotoFrame/bin/Release/net9.0/linux-x64/publish/`

### Raspberry Pi (ARM64)
```bash
dotnet publish PhotoFrame/PhotoFrame.csproj -c Release -r linux-arm64 --self-contained
```

Output: `PhotoFrame/bin/Release/net9.0/linux-arm64/publish/`

### Raspberry Pi (ARM32 - Pi Zero/Pi 3)
```bash
dotnet publish PhotoFrame/PhotoFrame.csproj -c Release -r linux-arm --self-contained
```

Output: `PhotoFrame/bin/Release/net9.0/linux-arm/publish/`

## Custom Output Directory

```bash
dotnet publish PhotoFrame/PhotoFrame.csproj -c Release -r linux-arm64 --self-contained -o publish/raspberry-pi
```

## Deployment to Raspberry Pi

### Method 1: SCP (Secure Copy)
```bash
# Publish first
dotnet publish PhotoFrame/PhotoFrame.csproj -c Release -r linux-arm64 --self-contained -o publish/pi

# Copy to Pi
scp -r publish/pi/* pi@raspberrypi:/home/pi/photoframe/

# Make executable
ssh pi@raspberrypi "chmod +x /home/pi/photoframe/PhotoFrame"

# Run
ssh pi@raspberrypi "/home/pi/photoframe/PhotoFrame"
```

### Method 2: Network Share
```bash
# Publish to network share
dotnet publish PhotoFrame/PhotoFrame.csproj -c Release -r linux-arm64 --self-contained -o \\raspberrypi\photoframe\
```

### Method 3: Git (if Pi has git)
```bash
# On Pi
cd ~/photoframe
git pull
dotnet publish -c Release -r linux-arm64 --self-contained
```

## Platform-Specific Audio Behavior

### Windows
- Uses NAudio library
- Full audio control (volume, mute, device enumeration)
- Device switching requires admin permissions

### Linux/Raspberry Pi
- Uses PulseAudio (pactl) or ALSA (amixer)
- Full audio control (volume, mute, device switching)
- No admin permissions required
- Install audio tools: `sudo apt install pulseaudio pulseaudio-utils alsa-utils`

## Build Warnings (Safe to Ignore)

### Warning CS8604
```
App.axaml.cs(108,29): warning CS8604: Possible null reference argument
```
This is a nullable reference warning but ServiceProvider is guaranteed to be non-null at this point.

### Warning AVLN3001
```
MainWindow.axaml : Avalonia warning AVLN3001: XAML resource won't be reachable via runtime loader
```
This is an Avalonia build warning that can be safely ignored - the XAML is properly compiled and accessible.

## Testing the Published Build

### Windows
```bash
cd PhotoFrame/bin/Release/net9.0/win-x64/publish
./PhotoFrame.exe
```

### Linux/Raspberry Pi
```bash
cd PhotoFrame/bin/Release/net9.0/linux-arm64/publish
chmod +x PhotoFrame
./PhotoFrame
```

## Systemd Service (Raspberry Pi)

Create `/etc/systemd/system/photoframe.service`:
```ini
[Unit]
Description=PhotoFrame Digital Photo Frame
After=network.target

[Service]
Type=simple
User=pi
WorkingDirectory=/home/pi/photoframe
ExecStart=/home/pi/photoframe/PhotoFrame
Restart=always
Environment="DISPLAY=:0"
Environment="PHOTOFRAME_PhotoFrame__TapoEmail=your@email.com"
Environment="PHOTOFRAME_PhotoFrame__TapoPassword=yourpassword"
Environment="PHOTOFRAME_PhotoFrame__TapoDeviceIp=192.168.1.100"

[Install]
WantedBy=multi-user.target
```

Enable and start:
```bash
sudo systemctl daemon-reload
sudo systemctl enable photoframe
sudo systemctl start photoframe
sudo systemctl status photoframe
```

## Troubleshooting

### "Cannot find libVLC" on Linux
```bash
sudo apt install vlc
```

### "Audio control not available"
```bash
# Install PulseAudio
sudo apt install pulseaudio pulseaudio-utils

# Or ALSA
sudo apt install alsa-utils
```

### Permission denied
```bash
chmod +x PhotoFrame
```

### Display issues on Pi
```bash
# Set DISPLAY environment variable
export DISPLAY=:0
```

## File Size Comparison

- **Self-contained**: ~150-200 MB (includes .NET runtime)
- **Framework-dependent**: ~5-10 MB (requires .NET 9 installed)

For Raspberry Pi, self-contained is recommended for easier deployment.

## Clean Build

```bash
# Clean before publishing
dotnet clean
dotnet publish PhotoFrame/PhotoFrame.csproj -c Release -r linux-arm64 --self-contained
```
