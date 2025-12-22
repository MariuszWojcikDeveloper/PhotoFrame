using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;

namespace PhotoFrame.Audio;

/// <summary>
/// Windows audio controller using NAudio library
/// </summary>
public class WindowsAudioController : IAudioController
{
    private MMDeviceEnumerator? _deviceEnumerator;

    public WindowsAudioController()
    {
        try
        {
            _deviceEnumerator = new MMDeviceEnumerator();
        }
        catch (Exception ex)
        {
            Logger.LogError($"WindowsAudioController: Failed to initialize: {ex.Message}", ex);
        }
    }

    public Task<int> GetVolumeAsync()
    {
        try
        {
            if (_deviceEnumerator == null)
                return Task.FromResult(50);

            var device = _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var volume = (int)(device.AudioEndpointVolume.MasterVolumeLevelScalar * 100);
            
            Logger.WriteLine($"WindowsAudioController: Current volume: {volume}%");
            return Task.FromResult(volume);
        }
        catch (Exception ex)
        {
            Logger.LogError($"WindowsAudioController: Error getting volume: {ex.Message}", ex);
            return Task.FromResult(50);
        }
    }

    public Task<bool> SetVolumeAsync(int volume)
    {
        try
        {
            if (_deviceEnumerator == null)
                return Task.FromResult(false);

            volume = Math.Clamp(volume, 0, 100);
            var device = _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            device.AudioEndpointVolume.MasterVolumeLevelScalar = volume / 100f;
            
            Logger.WriteLine($"WindowsAudioController: Set volume to {volume}%");
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            Logger.LogError($"WindowsAudioController: Error setting volume: {ex.Message}", ex);
            return Task.FromResult(false);
        }
    }

    public Task<bool> IsMutedAsync()
    {
        try
        {
            if (_deviceEnumerator == null)
                return Task.FromResult(false);

            var device = _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return Task.FromResult(device.AudioEndpointVolume.Mute);
        }
        catch (Exception ex)
        {
            Logger.LogError($"WindowsAudioController: Error checking mute: {ex.Message}", ex);
            return Task.FromResult(false);
        }
    }

    public Task<bool> SetMuteAsync(bool muted)
    {
        try
        {
            if (_deviceEnumerator == null)
                return Task.FromResult(false);

            var device = _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            device.AudioEndpointVolume.Mute = muted;
            
            Logger.WriteLine($"WindowsAudioController: Set mute to {muted}");
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            Logger.LogError($"WindowsAudioController: Error setting mute: {ex.Message}", ex);
            return Task.FromResult(false);
        }
    }

    public Task<List<AudioDevice>> GetOutputDevicesAsync()
    {
        var devices = new List<AudioDevice>();
        
        try
        {
            if (_deviceEnumerator == null)
                return Task.FromResult(devices);

            var endpoints = _deviceEnumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            var defaultDevice = _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            
            foreach (var endpoint in endpoints)
            {
                devices.Add(new AudioDevice
                {
                    Id = endpoint.ID,
                    Name = endpoint.FriendlyName,
                    IsDefault = endpoint.ID == defaultDevice.ID
                });
            }
            
            Logger.WriteLine($"WindowsAudioController: Found {devices.Count} audio output devices");
        }
        catch (Exception ex)
        {
            Logger.LogError($"WindowsAudioController: Error getting output devices: {ex.Message}", ex);
        }
        
        return Task.FromResult(devices);
    }

    public Task<AudioDevice?> GetCurrentOutputDeviceAsync()
    {
        try
        {
            if (_deviceEnumerator == null)
                return Task.FromResult<AudioDevice?>(null);

            var device = _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return Task.FromResult<AudioDevice?>(new AudioDevice
            {
                Id = device.ID,
                Name = device.FriendlyName,
                IsDefault = true
            });
        }
        catch (Exception ex)
        {
            Logger.LogError($"WindowsAudioController: Error getting current device: {ex.Message}", ex);
            return Task.FromResult<AudioDevice?>(null);
        }
    }

    public Task<bool> SetOutputDeviceAsync(string deviceId)
    {
        try
        {
            // Note: Setting default audio device requires elevated permissions on Windows
            // This is a limitation of Windows API
            // Alternative: Use third-party tools or registry modifications
            Logger.LogWarning("WindowsAudioController: Changing default audio device requires elevated permissions");
            return Task.FromResult(false);
        }
        catch (Exception ex)
        {
            Logger.LogError($"WindowsAudioController: Error setting output device: {ex.Message}", ex);
            return Task.FromResult(false);
        }
    }
}
