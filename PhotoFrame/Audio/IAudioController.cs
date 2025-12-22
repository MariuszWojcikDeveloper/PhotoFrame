using System.Collections.Generic;
using System.Threading.Tasks;

namespace PhotoFrame.Audio;

/// <summary>
/// Cross-platform interface for audio control (volume and output device selection)
/// </summary>
public interface IAudioController
{
    /// <summary>
    /// Get the current system volume (0-100)
    /// </summary>
    Task<int> GetVolumeAsync();
    
    /// <summary>
    /// Set the system volume (0-100)
    /// </summary>
    Task<bool> SetVolumeAsync(int volume);
    
    /// <summary>
    /// Get the current volume mute state
    /// </summary>
    Task<bool> IsMutedAsync();
    
    /// <summary>
    /// Set the mute state
    /// </summary>
    Task<bool> SetMuteAsync(bool muted);
    
    /// <summary>
    /// Get list of available audio output devices
    /// </summary>
    Task<List<AudioDevice>> GetOutputDevicesAsync();
    
    /// <summary>
    /// Get the currently active audio output device
    /// </summary>
    Task<AudioDevice?> GetCurrentOutputDeviceAsync();
    
    /// <summary>
    /// Set the active audio output device
    /// </summary>
    Task<bool> SetOutputDeviceAsync(string deviceId);
}

public class AudioDevice
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
}
