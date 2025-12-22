using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace PhotoFrame.Audio;

/// <summary>
/// Windows audio controller using amixer/pactl on Linux
/// </summary>
public class LinuxAudioController : IAudioController
{
    private const string ALSA_MIXER = "amixer";
    private const string PULSE_CONTROL = "pactl";

    public async Task<int> GetVolumeAsync()
    {
        try
        {
            // Try PulseAudio first (more common on Raspberry Pi with desktop)
            var result = await RunCommandAsync(PULSE_CONTROL, "get-sink-volume @DEFAULT_SINK@");
            
            if (!string.IsNullOrEmpty(result))
            {
                // Parse output like: "Volume: front-left: 65536 / 100% / 0.00 dB"
                var lines = result.Split('\n');
                foreach (var line in lines)
                {
                    if (line.Contains("Volume:") && line.Contains("%"))
                    {
                        var percentIndex = line.IndexOf("%");
                        if (percentIndex > 0)
                        {
                            var beforePercent = line.Substring(0, percentIndex);
                            var lastSpace = beforePercent.LastIndexOf(' ');
                            if (lastSpace > 0)
                            {
                                var volumeStr = beforePercent.Substring(lastSpace + 1).Trim();
                                if (int.TryParse(volumeStr, out int volume))
                                {
                                    Logger.WriteLine($"LinuxAudioController: Current volume: {volume}%");
                                    return volume;
                                }
                            }
                        }
                    }
                }
            }
            
            // Fallback to ALSA
            result = await RunCommandAsync(ALSA_MIXER, "get Master");
            if (!string.IsNullOrEmpty(result))
            {
                // Parse output like: "Mono: Playback 65 [100%] [on]"
                var lines = result.Split('\n');
                foreach (var line in lines)
                {
                    if (line.Contains("[") && line.Contains("%]"))
                    {
                        var start = line.IndexOf('[') + 1;
                        var end = line.IndexOf("%]");
                        if (end > start)
                        {
                            var volumeStr = line.Substring(start, end - start);
                            if (int.TryParse(volumeStr, out int volume))
                            {
                                Logger.WriteLine($"LinuxAudioController: Current volume (ALSA): {volume}%");
                                return volume;
                            }
                        }
                    }
                }
            }
            
            return 50; // Default fallback
        }
        catch (Exception ex)
        {
            Logger.LogError($"LinuxAudioController: Error getting volume: {ex.Message}", ex);
            return 50;
        }
    }

    public async Task<bool> SetVolumeAsync(int volume)
    {
        try
        {
            volume = Math.Clamp(volume, 0, 100);
            
            // Try PulseAudio first
            var result = await RunCommandAsync(PULSE_CONTROL, $"set-sink-volume @DEFAULT_SINK@ {volume}%");
            if (result != null)
            {
                Logger.WriteLine($"LinuxAudioController: Set volume to {volume}% (PulseAudio)");
                return true;
            }
            
            // Fallback to ALSA
            result = await RunCommandAsync(ALSA_MIXER, $"set Master {volume}%");
            if (result != null)
            {
                Logger.WriteLine($"LinuxAudioController: Set volume to {volume}% (ALSA)");
                return true;
            }
            
            return false;
        }
        catch (Exception ex)
        {
            Logger.LogError($"LinuxAudioController: Error setting volume: {ex.Message}", ex);
            return false;
        }
    }

    public async Task<bool> IsMutedAsync()
    {
        try
        {
            // Try PulseAudio
            var result = await RunCommandAsync(PULSE_CONTROL, "get-sink-mute @DEFAULT_SINK@");
            if (!string.IsNullOrEmpty(result) && result.Contains("Mute:"))
            {
                return result.Contains("yes");
            }
            
            // Fallback to ALSA
            result = await RunCommandAsync(ALSA_MIXER, "get Master");
            if (!string.IsNullOrEmpty(result))
            {
                return result.Contains("[off]");
            }
            
            return false;
        }
        catch (Exception ex)
        {
            Logger.LogError($"LinuxAudioController: Error checking mute: {ex.Message}", ex);
            return false;
        }
    }

    public async Task<bool> SetMuteAsync(bool muted)
    {
        try
        {
            var muteValue = muted ? "1" : "0";
            
            // Try PulseAudio
            var result = await RunCommandAsync(PULSE_CONTROL, $"set-sink-mute @DEFAULT_SINK@ {muteValue}");
            if (result != null)
            {
                Logger.WriteLine($"LinuxAudioController: Set mute to {muted} (PulseAudio)");
                return true;
            }
            
            // Fallback to ALSA
            var alsaMute = muted ? "mute" : "unmute";
            result = await RunCommandAsync(ALSA_MIXER, $"set Master {alsaMute}");
            if (result != null)
            {
                Logger.WriteLine($"LinuxAudioController: Set mute to {muted} (ALSA)");
                return true;
            }
            
            return false;
        }
        catch (Exception ex)
        {
            Logger.LogError($"LinuxAudioController: Error setting mute: {ex.Message}", ex);
            return false;
        }
    }

    public async Task<List<AudioDevice>> GetOutputDevicesAsync()
    {
        var devices = new List<AudioDevice>();
        
        try
        {
            // Try PulseAudio to list sinks
            var result = await RunCommandAsync(PULSE_CONTROL, "list sinks short");
            if (!string.IsNullOrEmpty(result))
            {
                var lines = result.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                foreach (var line in lines)
                {
                    var parts = line.Split('\t', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2)
                    {
                        devices.Add(new AudioDevice
                        {
                            Id = parts[0], // Sink index
                            Name = parts[1], // Sink name
                            IsDefault = line.Contains("RUNNING")
                        });
                    }
                }
            }
            
            if (devices.Count == 0)
            {
                // Fallback - add default device
                devices.Add(new AudioDevice
                {
                    Id = "0",
                    Name = "Default Audio Output",
                    IsDefault = true
                });
            }
        }
        catch (Exception ex)
        {
            Logger.LogError($"LinuxAudioController: Error getting output devices: {ex.Message}", ex);
        }
        
        return devices;
    }

    public async Task<AudioDevice?> GetCurrentOutputDeviceAsync()
    {
        var devices = await GetOutputDevicesAsync();
        return devices.FirstOrDefault(d => d.IsDefault);
    }

    public async Task<bool> SetOutputDeviceAsync(string deviceId)
    {
        try
        {
            var result = await RunCommandAsync(PULSE_CONTROL, $"set-default-sink {deviceId}");
            if (result != null)
            {
                Logger.WriteLine($"LinuxAudioController: Set default sink to {deviceId}");
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            Logger.LogError($"LinuxAudioController: Error setting output device: {ex.Message}", ex);
            return false;
        }
    }

    private async Task<string?> RunCommandAsync(string command, string arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = command,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo);
            if (process == null) return null;

            var output = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();

            return process.ExitCode == 0 ? output : null;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"LinuxAudioController: Command failed ({command} {arguments}): {ex.Message}");
            return null;
        }
    }
}
