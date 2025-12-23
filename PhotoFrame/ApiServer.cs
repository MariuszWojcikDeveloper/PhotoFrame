using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using PhotoFrame.Audio;
using PhotoFrame.Services;

namespace PhotoFrame;

public class ApiServer
{
    private readonly ISlideshowCoordinator _coordinator;
    private readonly MediaFileManager _mediaManager;
    private readonly CacheManager _cacheManager;
    private readonly IOptions<PhotoFrameConfig> _config;
    private readonly VideoPlayer? _videoPlayer;
    private readonly IAudioController? _audioController;
    private HttpListener? _listener;
    private readonly string _wwwRootPath;
    private bool _isRunning;

    public ApiServer(
        ISlideshowCoordinator coordinator, 
        MediaFileManager mediaManager,
        CacheManager cacheManager,
        IOptions<PhotoFrameConfig> config,
        VideoPlayer? videoPlayer = null,
        IAudioController? audioController = null)
    {
        _coordinator = coordinator;
        _mediaManager = mediaManager;
        _cacheManager = cacheManager;
        _config = config;
        _videoPlayer = videoPlayer;
        _audioController = audioController;
        _wwwRootPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot");
    }

    public async Task StartAsync(int? port = null)
    {
        try
        {
            var actualPort = port ?? _config.Value.ApiServerPort;
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://*:{actualPort}/");
            _listener.Start();
            _isRunning = true;
            
            Logger.WriteLine($"ApiServer: Started on port {actualPort}");
            Logger.WriteLine($"ApiServer: Web UI available at http://localhost:{actualPort}");

            while (_isRunning && _listener.IsListening)
            {
                try
                {
                    var context = await _listener.GetContextAsync();
                    _ = HandleRequestAsync(context);
                }
                catch (HttpListenerException)
                {
                    // Listener stopped
                    break;
                }
                catch (Exception ex)
                {
                    Logger.LogError($"ApiServer: Error: {ex.Message}", ex);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogError($"ApiServer: Failed to start: {ex.Message}", ex);
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context)
    {
        var request = context.Request;
        var response = context.Response;

        try
        {
            var path = request.Url?.AbsolutePath ?? "/";
            Logger.WriteLine($"ApiServer: Request received: {request.HttpMethod} {path}");

            // API endpoints
            if (path.StartsWith("/api/"))
            {
                await HandleApiRequestAsync(context);
                return;
            }

            // Serve static files
            await ServeStaticFileAsync(context, path);
        }
        catch (Exception ex)
        {
            response.StatusCode = 500;
            Logger.LogError($"ApiServer: Request failed: {ex.Message}", ex);
            response.Close();
        }
    }

    private async Task HandleApiRequestAsync(HttpListenerContext context)
    {
        var request = context.Request;
        var response = context.Response;
        response.ContentType = "application/json";
        response.AddHeader("Access-Control-Allow-Origin", "*");
        response.AddHeader("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS");
        response.AddHeader("Access-Control-Allow-Headers", "Content-Type");

        // Handle CORS preflight
        if (request.HttpMethod == "OPTIONS")
        {
            response.StatusCode = 200;
            response.Close();
            return;
        }

        try
        {
            object? result = request.Url?.AbsolutePath switch
            {
                "/api/status" => GetStatus(),
                "/api/next" => await HandleNextAsync(),
                "/api/toggle" => HandleToggle(),
                "/api/cache/stats" => GetCacheStats(),
                "/api/cache/clear" => HandleClearCache(),
                "/api/cache/preload" => HandlePreloadCache(),
                "/api/rescan" => HandleRescan(),
                "/api/hide" => await HandleHideAsync(request),
                "/api/audio/volume" => request.HttpMethod == "GET" ? await GetVolumeAsync() : await SetVolumeAsync(request),
                "/api/audio/mute" => request.HttpMethod == "GET" ? await GetMuteAsync() : await SetMuteAsync(request),
                "/api/audio/devices" => await GetAudioDevicesAsync(),
                "/api/audio/device" => request.HttpMethod == "GET" ? await GetCurrentAudioDeviceAsync() : await SetAudioDeviceAsync(request),
                _ => new { error = "Unknown endpoint" }
            };

            response.StatusCode = 200;
            var json = JsonSerializer.Serialize(result, new JsonSerializerOptions 
            { 
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = true
            });
            await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(json));
        }
        catch (Exception ex)
        {
            response.StatusCode = 500;
            var errorJson = JsonSerializer.Serialize(new { error = ex.Message });
            await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(errorJson));
            Logger.LogError($"ApiServer: API request failed: {ex.Message}", ex);
        }
        finally
        {
            response.Close();
        }
    }

    private async Task ServeStaticFileAsync(HttpListenerContext context, string urlPath)
    {
        var response = context.Response;

        // Default to index.html for SPA routing
        if (urlPath == "/" || !Path.HasExtension(urlPath))
        {
            urlPath = "/index.html";
        }

        var filePath = Path.Combine(_wwwRootPath, urlPath.TrimStart('/'));

        if (!File.Exists(filePath))
        {
            // Fallback to index.html for SPA client-side routing
            filePath = Path.Combine(_wwwRootPath, "index.html");
        }

        if (!File.Exists(filePath))
        {
            response.StatusCode = 404;
            response.ContentType = "text/html";
            var message = Encoding.UTF8.GetBytes(@"
                <html>
                <head><title>PhotoFrame API</title></head>
                <body>
                    <h1>PhotoFrame API Server</h1>
                    <p>Web UI not found. Build the React app and copy to wwwroot folder.</p>
                    <h2>Available Endpoints:</h2>
                    <ul>
                        <li><a href='/api/status'>/api/status</a> - Get current slideshow status</li>
                        <li><a href='/api/cache/stats'>/api/cache/stats</a> - Get cache statistics</li>
                        <li>/api/next (POST) - Show next media</li>
                        <li>/api/toggle (POST) - Toggle slideshow pause/play</li>
                    </ul>
                </body>
                </html>
            ");
            await response.OutputStream.WriteAsync(message);
            response.Close();
            return;
        }

        // Set content type
        response.ContentType = GetContentType(filePath);
        
        // Serve file
        var fileBytes = await File.ReadAllBytesAsync(filePath);
        response.ContentLength64 = fileBytes.Length;
        await response.OutputStream.WriteAsync(fileBytes);
        response.Close();
    }

    private string GetContentType(string filePath)
    {
        return Path.GetExtension(filePath).ToLowerInvariant() switch
        {
            ".html" => "text/html",
            ".js" => "application/javascript",
            ".css" => "text/css",
            ".json" => "application/json",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".svg" => "image/svg+xml",
            ".ico" => "image/x-icon",
            ".woff" => "font/woff",
            ".woff2" => "font/woff2",
            ".ttf" => "font/ttf",
            _ => "application/octet-stream"
        };
    }

    private object GetStatus()
    {
        var mediaInfo = _coordinator.GetCurrentMediaInfo();
        return new
        {
            IsSlideshowEnabled = _coordinator.IsSlideshowEnabled,
            SlideshowInterval = _coordinator.SlideshowInterval,
            CurrentMedia = mediaInfo?.CurrentMedia != null ? new
            {
                MediaId = mediaInfo.CurrentMedia.MediaId,
                FileName = mediaInfo.CurrentMedia.FileName,
                FileSizeKB = mediaInfo.CurrentMedia.FileSizeKB,
                IsVideo = mediaInfo.CurrentMedia.IsVideo,
                TimesShown = mediaInfo.CurrentMedia.TimesShown,
                NetworkPath = mediaInfo.CurrentMedia.NetworkPath,
                FileExtension = mediaInfo.CurrentMedia.FileExtension
            } : null,
            CacheFileCount = mediaInfo?.CacheFileCount ?? 0,
            CacheSizeGB = mediaInfo?.CacheSizeGB ?? 0,
            IsNetworkUnavailable = mediaInfo?.IsNetworkUnavailable ?? false,
            NetworkUnavailableUntil = mediaInfo?.NetworkUnavailableUntil
        };
    }

    private async Task<object> HandleNextAsync()
    {
        await _coordinator.ShowNextMediaAsync();
        return new { success = true, message = "Showing next media" };
    }

    private object HandleToggle()
    {
        _coordinator.ToggleSlideshow();
        return new 
        { 
            success = true, 
            enabled = _coordinator.IsSlideshowEnabled,
            message = _coordinator.IsSlideshowEnabled ? "Slideshow started" : "Slideshow paused"
        };
    }

    private object GetCacheStats()
    {
        var mediaInfo = _coordinator.GetCurrentMediaInfo();
        return new
        {
            CacheFileCount = mediaInfo?.CacheFileCount ?? 0,
            CacheSizeGB = mediaInfo?.CacheSizeGB ?? 0,
            CacheSizeLimit = _config.Value.CacheSizeGB,
            NetworkRefreshPercentage = _config.Value.NetworkRefreshPercentage
        };
    }

    private object HandleRescan()
    {
        try
        {
            _mediaManager.RescanFolders();
            return new
            {
                success = true,
                message = "Folders rescanned successfully"
            };
        }
        catch (Exception ex)
        {
            Logger.LogError($"ApiServer: Failed to rescan folders: {ex.Message}", ex);
            return new
            {
                success = false,
                message = $"Failed to rescan folders: {ex.Message}"
            };
        }
    }

    private object HandleClearCache()
    {
        try
        {
            var (filesRemoved, bytesFreed) = _cacheManager.ClearCache();
            var gbFreed = bytesFreed / (1024.0 * 1024.0 * 1024.0);
            
            Logger.WriteLine($"ApiServer: Cache cleared - {filesRemoved} files, {gbFreed:F2} GB freed");
            
            return new
            {
                success = true,
                message = "Cache cleared successfully",
                filesRemoved,
                bytesFreed,
                gbFreed = Math.Round(gbFreed, 2)
            };
        }
        catch (Exception ex)
        {
            Logger.LogError($"ApiServer: Failed to clear cache: {ex.Message}", ex);
            return new
            {
                success = false,
                message = $"Failed to clear cache: {ex.Message}"
            };
        }
    }

    private object HandlePreloadCache()
    {
        try
        {
            var (filesAdded, bytesLoaded, errorMessage) = _cacheManager.PreloadCache(
                _mediaManager.CheckNetworkAvailability,
                () => { } // Network unavailable callback (handled in PreloadCache)
            );
            
            if (!string.IsNullOrEmpty(errorMessage))
            {
                Logger.LogWarning($"ApiServer: Cache pre-load completed with warning: {errorMessage}");
                return new
                {
                    success = filesAdded > 0,
                    message = errorMessage,
                    filesAdded,
                    bytesLoaded,
                    gbLoaded = Math.Round(bytesLoaded / (1024.0 * 1024.0 * 1024.0), 2)
                };
            }
            
            var gbLoaded = bytesLoaded / (1024.0 * 1024.0 * 1024.0);
            Logger.WriteLine($"ApiServer: Cache pre-loaded - {filesAdded} files, {gbLoaded:F2} GB");
            
            return new
            {
                success = true,
                message = "Cache pre-loaded successfully",
                filesAdded,
                bytesLoaded,
                gbLoaded = Math.Round(gbLoaded, 2)
            };
        }
        catch (Exception ex)
        {
            Logger.LogError($"ApiServer: Failed to pre-load cache: {ex.Message}", ex);
            return new
            {
                success = false,
                message = $"Failed to pre-load cache: {ex.Message}"
            };
        }
    }

    private async Task<object> HandleHideAsync(HttpListenerRequest request)
    {
        try
        {
            // Read the request body to get mediaId
            using var reader = new StreamReader(request.InputStream, request.ContentEncoding);
            var body = await reader.ReadToEndAsync();
            
            var hideRequest = JsonSerializer.Deserialize<HideMediaRequest>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (hideRequest == null || hideRequest.MediaId <= 0)
            {
                return new
                {
                    success = false,
                    message = "Invalid mediaId provided"
                };
            }

            // Stop video playback if currently playing (to release file handle)
            _videoPlayer?.Stop();
            
            // Small delay to ensure VLC has fully released the file
            await Task.Delay(500);

            _mediaManager.HideMedia(hideRequest.MediaId);
            
            // Show next media immediately after hiding
            await _coordinator.ShowNextMediaAsync();
            
            return new
            {
                success = true,
                message = "Media hidden successfully"
            };
        }
        catch (Exception ex)
        {
            Logger.LogError($"ApiServer: Failed to hide media: {ex.Message}", ex);
            return new
            {
                success = false,
                message = $"Failed to hide media: {ex.Message}"
            };
        }
    }

    public void Stop()
    {
        _isRunning = false;
        _listener?.Stop();
        _listener?.Close();
        Logger.WriteLine("ApiServer: Stopped");
    }
    
    // Audio Control Methods
    
    private async Task<object> GetVolumeAsync()
    {
        if (_audioController == null)
        {
            return new { error = "Audio control not available on this platform" };
        }
        
        var volume = await _audioController.GetVolumeAsync();
        return new { volume };
    }
    
    private async Task<object> SetVolumeAsync(HttpListenerRequest request)
    {
        if (_audioController == null)
        {
            return new { success = false, message = "Audio control not available" };
        }
        
        try
        {
            using var reader = new StreamReader(request.InputStream, request.ContentEncoding);
            var body = await reader.ReadToEndAsync();
            var volumeRequest = JsonSerializer.Deserialize<VolumeRequest>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            
            if (volumeRequest == null || volumeRequest.Volume < 0 || volumeRequest.Volume > 100)
            {
                return new { success = false, message = "Invalid volume (must be 0-100)" };
            }
            
            var success = await _audioController.SetVolumeAsync(volumeRequest.Volume);
            return new { success, volume = volumeRequest.Volume };
        }
        catch (Exception ex)
        {
            Logger.LogError($"ApiServer: Failed to set volume: {ex.Message}", ex);
            return new { success = false, message = $"Failed to set volume: {ex.Message}" };
        }
    }
    
    private async Task<object> GetMuteAsync()
    {
        if (_audioController == null)
        {
            return new { error = "Audio control not available" };
        }
        
        var muted = await _audioController.IsMutedAsync();
        return new { muted };
    }
    
    private async Task<object> SetMuteAsync(HttpListenerRequest request)
    {
        if (_audioController == null)
        {
            return new { success = false, message = "Audio control not available" };
        }
        
        try
        {
            using var reader = new StreamReader(request.InputStream, request.ContentEncoding);
            var body = await reader.ReadToEndAsync();
            var muteRequest = JsonSerializer.Deserialize<MuteRequest>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            
            if (muteRequest == null)
            {
                return new { success = false, message = "Invalid request" };
            }
            
            var success = await _audioController.SetMuteAsync(muteRequest.Muted);
            return new { success, muted = muteRequest.Muted };
        }
        catch (Exception ex)
        {
            Logger.LogError($"ApiServer: Failed to set mute: {ex.Message}", ex);
            return new { success = false, message = $"Failed to set mute: {ex.Message}" };
        }
    }
    
    private async Task<object> GetAudioDevicesAsync()
    {
        if (_audioController == null)
        {
            return new { error = "Audio control not available" };
        }
        
        var devices = await _audioController.GetOutputDevicesAsync();
        return new { devices };
    }
    
    private async Task<object> GetCurrentAudioDeviceAsync()
    {
        if (_audioController == null)
        {
            return new { error = "Audio control not available" };
        }
        
        var device = await _audioController.GetCurrentOutputDeviceAsync();
        return new { device };
    }
    
    private async Task<object> SetAudioDeviceAsync(HttpListenerRequest request)
    {
        if (_audioController == null)
        {
            return new { success = false, message = "Audio control not available" };
        }
        
        try
        {
            using var reader = new StreamReader(request.InputStream, request.ContentEncoding);
            var body = await reader.ReadToEndAsync();
            var deviceRequest = JsonSerializer.Deserialize<AudioDeviceRequest>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            
            if (deviceRequest == null || string.IsNullOrEmpty(deviceRequest.DeviceId))
            {
                return new { success = false, message = "Invalid device ID" };
            }
            
            var success = await _audioController.SetOutputDeviceAsync(deviceRequest.DeviceId);
            return new { success, deviceId = deviceRequest.DeviceId };
        }
        catch (Exception ex)
        {
            Logger.LogError($"ApiServer: Failed to set audio device: {ex.Message}", ex);
            return new { success = false, message = $"Failed to set audio device: {ex.Message}" };
        }
    }
}

public class HideMediaRequest
{
    public int MediaId { get; set; }
}

public class VolumeRequest
{
    public int Volume { get; set; }
}

public class MuteRequest
{
    public bool Muted { get; set; }
}

public class AudioDeviceRequest
{
    public string DeviceId { get; set; } = string.Empty;
}
