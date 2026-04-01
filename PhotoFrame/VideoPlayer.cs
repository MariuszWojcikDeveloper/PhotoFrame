using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace PhotoFrame;

public class VideoPlayer
{
    private Process? _videoProcess;
    private readonly PhotoFrameConfig _config;

    public VideoPlayer(IOptions<PhotoFrameConfig> config)
    {
        _config = config.Value;
    }

    public async Task<bool> PlayVideoAsync(string videoPath)
    {
        try
        {
            Logger.WriteLine($"VideoPlayer: Playing video via {_config.VideoPlayer}: {Path.GetFileName(videoPath)}");
            
            ProcessStartInfo startInfo;
            
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                if (_config.VideoPlayer.Equals("MPV", StringComparison.OrdinalIgnoreCase))
                {
                    startInfo = CreateMpvStartInfo(videoPath);
                }
                else
                {
                    startInfo = CreateVlcStartInfo(videoPath, isLinux: true);
                }
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                // Windows only supports VLC
                if (_config.VideoPlayer.Equals("MPV", StringComparison.OrdinalIgnoreCase))
                {
                    Logger.LogWarning("VideoPlayer: MPV is not commonly available on Windows, using VLC instead");
                }
                
                string vlcPath = FindVlcOnWindows();
                
                if (string.IsNullOrEmpty(vlcPath))
                {
                    Logger.LogError("VideoPlayer: VLC not found on Windows. Please install VLC.");
                    return false;
                }
                
                startInfo = CreateVlcStartInfo(videoPath, isLinux: false, vlcPath);
            }
            else
            {
                Logger.LogError("VideoPlayer: Unsupported platform for video playback");
                return false;
            }

            _videoProcess = Process.Start(startInfo);
            
            if (_videoProcess == null)
            {
                Logger.LogError($"VideoPlayer: Failed to start {_config.VideoPlayer} process");
                return false;
            }

            // Wait for video player to finish
            await _videoProcess.WaitForExitAsync();
            
            int exitCode = _videoProcess.ExitCode;
            Logger.WriteLine($"VideoPlayer: {_config.VideoPlayer} process exited with code: {exitCode}");
            
            _videoProcess.Dispose();
            _videoProcess = null;
            
            // Exit code 0 means normal completion
            return exitCode == 0;
        }
        catch (Exception ex)
        {
            Logger.LogError($"VideoPlayer: Error playing video: {ex.Message}", ex);
            return false;
        }
    }

    private ProcessStartInfo CreateVlcStartInfo(string videoPath, bool isLinux, string? vlcPath = null)
    {
        var executable = isLinux ? "vlc" : vlcPath!;
        var arguments = $"--fullscreen --play-and-exit --no-video-title-show --avcodec-hw=any \"{videoPath}\"";
        
        Logger.WriteLine($"VideoPlayer: Launching VLC with arguments: {arguments}");
        
        return new ProcessStartInfo
        {
            FileName = executable,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = isLinux
        };
    }

    private ProcessStartInfo CreateMpvStartInfo(string videoPath)
    {
        // MPV with fullscreen and auto-exit
        var arguments = $"--fullscreen --keep-open=no \"{videoPath}\"";
        
        Logger.WriteLine($"VideoPlayer: Launching MPV with arguments: {arguments}");
        
        return new ProcessStartInfo
        {
            FileName = "mpv",
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true
        };
    }

    private string FindVlcOnWindows()
    {
        // Common VLC installation paths on Windows
        string[] possiblePaths = new[]
        {
            @"C:\Program Files\VideoLAN\VLC\vlc.exe",
            @"C:\Program Files (x86)\VideoLAN\VLC\vlc.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"VideoLAN\VLC\vlc.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"VideoLAN\VLC\vlc.exe")
        };

        foreach (var path in possiblePaths)
        {
            if (File.Exists(path))
            {
                Logger.WriteLine($"VideoPlayer: Found VLC at: {path}");
                return path;
            }
        }

        Logger.WriteLine("VideoPlayer: VLC not found in standard locations");
        return string.Empty;
    }

    public void Stop()
    {
        // Kill video player process if still running
        if (_videoProcess != null && !_videoProcess.HasExited)
        {
            Logger.WriteLine($"VideoPlayer: Killing {_config.VideoPlayer} process");
            _videoProcess.Kill();
            _videoProcess.Dispose();
            _videoProcess = null;
        }
    }
}