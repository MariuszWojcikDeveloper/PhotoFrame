using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Options;
using PhotoFrame.DataAccess;

namespace PhotoFrame;

public class CacheManager
{
    private readonly PhotoFrameConfig _config;
    private readonly DatabaseMediaRepository _repository;
    private readonly string[] _supportedExtensions;

    public CacheManager(IOptions<PhotoFrameConfig> config, DatabaseMediaRepository repository, string[] supportedExtensions)
    {
        _config = config.Value;
        _repository = repository;
        _supportedExtensions = supportedExtensions;
    }

    public void EnsureCacheFolderExists()
    {
        if (!Directory.Exists(_config.FolderPath))
        {
            Directory.CreateDirectory(_config.FolderPath);
            Logger.WriteLine($"CacheManager: Created local storage folder: {_config.FolderPath}");
        }
    }

    public void CleanupLocalStorage()
    {
        Logger.WriteLine("CacheManager: Starting local storage cleanup");
        
        var localFiles = GetCacheFiles();
        int removedCount = 0;
        int resetCount = 0;
        
        // Check each local file
        foreach (var localFile in localFiles)
        {
            var fileName = Path.GetFileName(localFile);
            var fileNameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
            
            // Try to parse the filename as a database ID
            if (int.TryParse(fileNameWithoutExt, out int mediaId))
            {
                var media = _repository.FindById(mediaId);
                
                if (media == null || media.TimesShown == 0)
                {
                    // File exists but TimesShown is 0 or null - remove the file
                    if (TryDeleteFile(localFile, out long fileSize))
                    {
                        removedCount++;
                        Logger.WriteLine($"CacheManager: Removed local file with TimesShown=0: {localFile}");
                    }
                }
                else if (media.DoNotDisplay)
                {
                    // File is marked as DoNotDisplay - remove from cache
                    if (TryDeleteFile(localFile, out long fileSize))
                    {
                        _repository.ResetTimesShown(media.Id);
                        removedCount++;
                        Logger.WriteLine($"CacheManager: Removed DoNotDisplay file: {localFile}");
                    }
                }
            }
            else
            {
                // Filename is not a valid ID - remove it
                if (TryDeleteFile(localFile, out long fileSize))
                {
                    removedCount++;
                    Logger.WriteLine($"CacheManager: Removed local file with invalid name: {localFile}");
                }
            }
        }
        
        // Check database for files that should be reset
        var mediaWithTimesShown = _repository.GetAllCachedMedia();
        
        foreach (var media in mediaWithTimesShown)
        {
            var expectedLocalPath = GetLocalPath(media);
            
            if (!File.Exists(expectedLocalPath))
            {
                // Database shows TimesShown but file is missing - reset to 0
                _repository.ResetTimesShown(media.Id);
                resetCount++;
                Logger.WriteLine($"CacheManager: Reset TimesShown for missing file: {media.Path}");
            }
        }
        
        if (resetCount > 0 || removedCount > 0)
        {
            _repository.SaveChanges();
        }
        
        Logger.WriteLine($"CacheManager: Cleanup complete - Removed {removedCount} files, Reset {resetCount} database entries");    
    }

    public (long bytes, int fileCount) GetCurrentCacheSize()
    {
        var directory = new DirectoryInfo(_config.FolderPath);
        var cacheFiles = directory.EnumerateFiles("*.*", SearchOption.AllDirectories).ToList();
        var totalBytes = cacheFiles.Sum(file => file.Length);
        return (totalBytes, cacheFiles.Count);
    }

    public void EvictCacheIfNeeded(long newFileSizeBytes)
    {
        try
        {
            // First, evict any files marked as DoNotDisplay
            EvictDoNotDisplayFiles();
            
            var (currentCacheSize, _) = GetCurrentCacheSize();
            var cacheLimitBytes = (long)(_config.CacheSizeGB * 1024.0 * 1024.0 * 1024.0);
            
            // Check if adding the new file would exceed the limit
            if (currentCacheSize + newFileSizeBytes <= cacheLimitBytes)
            {
                // No eviction needed
                return;
            }
            
            Logger.WriteLine($"CacheManager: Cache would exceed limit. Current: {currentCacheSize / (1024.0 * 1024.0 * 1024.0):F2} GB, New file: {newFileSizeBytes / (1024.0 * 1024.0):F2} MB");
            
            // Calculate how much space we need to free
            var spaceNeeded = (currentCacheSize + newFileSizeBytes) - cacheLimitBytes;
            
            // Evict least-used files until we have enough space
            var (filesEvicted, spaceFreed) = EvictFiles(
                _repository.GetCachedMediaOrderedForEviction(),
                spaceNeeded,
                media => $"Evicted file (TimesShown: {media.TimesShown}): {media.Path}"
            );
            
            if (filesEvicted > 0)
            {
                Logger.WriteLine($"CacheManager: Eviction complete - Removed {filesEvicted} files, Freed {spaceFreed / (1024.0 * 1024.0 * 1024.0):F2} GB");
            }
        }
        catch (Exception ex)
        {
            Logger.LogError($"CacheManager: Error evicting cache: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Evicts cached files that are marked with DoNotDisplay.
    /// These files will never be shown again, so they should be removed from cache.
    /// </summary>
    /// <returns>Number of files evicted</returns>
    private int EvictDoNotDisplayFiles()
    {
        try
        {
            var doNotDisplayFiles = _repository.GetDoNotDisplayCachedMedia();
            
            var (filesEvicted, spaceFreed) = EvictFiles(
                doNotDisplayFiles,
                long.MaxValue, // Remove all DoNotDisplay files
                media => $"Evicted DoNotDisplay file: {media.Path}"
            );
            
            if (filesEvicted > 0)
            {
                Logger.WriteLine($"CacheManager: Evicted {filesEvicted} DoNotDisplay files, Freed {spaceFreed / (1024.0 * 1024.0 * 1024.0):F2} GB");
            }
            
            return filesEvicted;
        }
        catch (Exception ex)
        {
            Logger.LogError($"CacheManager: Error evicting DoNotDisplay files: {ex.Message}", ex);
            return 0;
        }
    }

    public bool CopyFileToCache(MediaFile mediaFile, Func<bool> checkNetworkAvailability, Action onNetworkUnavailable)
    {
        try
        {
            // Use database ID as filename with original extension
            var extension = Path.GetExtension(mediaFile.Path);
            var newFileName = $"{mediaFile.Id}{extension}";
            var destinationPath = Path.Combine(_config.FolderPath, newFileName);
            
            // Check if file already exists in cache
            if (File.Exists(destinationPath))
            {
                Logger.WriteLine($"CacheManager: File already exists in cache: {destinationPath}");
                return true;
            }
            
            // File not in cache - need to copy from network
            // Check if source file exists on network
            if (!File.Exists(mediaFile.Path))
            {
                Logger.WriteLine($"CacheManager: Source file does not exist: {mediaFile.Path}");
                
                // Check if network drive is available
                if (!checkNetworkAvailability())
                {
                    Logger.LogWarning("CacheManager: Network drive appears to be unavailable");
                    onNetworkUnavailable();
                }
                else
                {
                    // Network is available but file doesn't exist - it was deleted
                    Logger.WriteLine($"CacheManager: File was deleted from network drive, removing from database: {mediaFile.Path}");
                    _repository.DeleteMedia(mediaFile.Id);
                }
                
                return false;
            }
            
            // Get the size of the file to be copied
            var sourceFileInfo = new FileInfo(mediaFile.Path);
            var sourceFileSize = sourceFileInfo.Length;
            
            // Check if adding this file would exceed cache limit and evict if needed
            EvictCacheIfNeeded(sourceFileSize);
                       
            // Copy the file
            File.Copy(mediaFile.Path, destinationPath, overwrite: false);
            
            Logger.WriteLine($"CacheManager: Copied file to cache: {destinationPath}");
            
            return true;
        }
        catch (Exception ex)
        {
            Logger.LogError($"CacheManager: Error copying file: {ex.Message}", ex);
            
            // Check if network drive is available
            if (!checkNetworkAvailability())
            {
                Logger.LogWarning("CacheManager: Network drive appears to be unavailable");
                onNetworkUnavailable();
            }
            
            return false;
        }
    }

    public string GetLocalPath(MediaFile mediaFile)
    {
        var extension = Path.GetExtension(mediaFile.Path);
        return Path.Combine(_config.FolderPath, $"{mediaFile.Id}{extension}");
    }

    /// <summary>
    /// Clears all cached files and resets the database.
    /// This will force all media to be re-downloaded from the network.
    /// </summary>
    /// <returns>Statistics about the clear operation (files removed, space freed)</returns>
    public (int filesRemoved, long bytesFreed) ClearCache()
    {
        try
        {
            Logger.WriteLine("CacheManager: Starting full cache clear");
            
            var allCachedMedia = _repository.GetAllCachedMedia();
            
            // Evict all cached files
            var (filesRemoved, bytesFreed) = EvictFiles(
                allCachedMedia,
                long.MaxValue, // Remove all files
                media => $"Deleted cache file from {media.Path}"
            );
            
            Logger.WriteLine($"CacheManager: Cache cleared - Removed {filesRemoved} files, Freed {bytesFreed / (1024.0 * 1024.0 * 1024.0):F2} GB, Reset {allCachedMedia.Count} database entries");
            
            return (filesRemoved, bytesFreed);
        }
        catch (Exception ex)
        {
            Logger.LogError($"CacheManager: Error clearing cache: {ex.Message}", ex);
            return (0, 0);
        }
    }

    /// <summary>
    /// Pre-loads cache to 90% capacity with random media files from the network.
    /// This ensures smooth playback without network delays.
    /// </summary>
    /// <param name="checkNetworkAvailability">Function to check if network drive is available</param>
    /// <param name="onNetworkUnavailable">Action to call if network becomes unavailable</param>
    /// <returns>Statistics about the pre-load operation (files added, bytes loaded)</returns>
    public (int filesAdded, long bytesLoaded, string errorMessage) PreloadCache(
        Func<bool> checkNetworkAvailability,
        Action onNetworkUnavailable)
    {
        try
        {
            Logger.WriteLine("CacheManager: Starting cache pre-load to 90% capacity");
            
            // Check if network is available
            if (!checkNetworkAvailability())
            {
                Logger.LogWarning("CacheManager: Network drive unavailable, cannot pre-load cache");
                return (0, 0, "Network drive unavailable");
            }
            
            var (currentCacheSize, currentFileCount) = GetCurrentCacheSize();
            var cacheLimitBytes = (long)(_config.CacheSizeGB * 1024.0 * 1024.0 * 1024.0);
            var targetCacheSize = (long)(cacheLimitBytes * 0.9); // 90% of capacity
            
            Logger.WriteLine($"CacheManager: Current cache: {currentCacheSize / (1024.0 * 1024.0 * 1024.0):F2} GB ({currentFileCount} files)");
            Logger.WriteLine($"CacheManager: Target cache: {targetCacheSize / (1024.0 * 1024.0 * 1024.0):F2} GB (90% of {_config.CacheSizeGB} GB limit)");
            
            if (currentCacheSize >= targetCacheSize)
            {
                Logger.WriteLine("CacheManager: Cache already at or above target capacity");
                return (0, 0, "Cache already at target capacity");
            }
            
            int filesAdded = 0;
            long bytesLoaded = 0;
            int failedAttempts = 0;
            const int maxFailedAttempts = 10;
            
            // Get uncached media files (TimesShown = 0)
            var uncachedMedia = _repository.GetAllUncachedMedia();
            
            if (uncachedMedia.Count == 0)
            {
                Logger.WriteLine("CacheManager: No uncached media available to pre-load");
                return (0, 0, "No uncached media available");
            }
            
            Logger.WriteLine($"CacheManager: Found {uncachedMedia.Count} uncached media files");
            
            // Shuffle for random selection
            var random = new Random();
            uncachedMedia = uncachedMedia.OrderBy(x => random.Next()).ToList();
            
            foreach (var media in uncachedMedia)
            {
                // Check if we've reached target capacity
                if (currentCacheSize + bytesLoaded >= targetCacheSize)
                {
                    Logger.WriteLine("CacheManager: Reached target cache capacity");
                    break;
                }
                
                // Check if we've had too many failures
                if (failedAttempts >= maxFailedAttempts)
                {
                    Logger.LogWarning($"CacheManager: Stopping pre-load after {maxFailedAttempts} failed attempts");
                    break;
                }
                
                // Check if network is still available
                if (!checkNetworkAvailability())
                {
                    Logger.LogWarning("CacheManager: Network became unavailable during pre-load");
                    onNetworkUnavailable();
                    return (filesAdded, bytesLoaded, "Network became unavailable");
                }
                
                // Check if source file exists
                if (!File.Exists(media.Path))
                {
                    Logger.WriteLine($"CacheManager: Source file not found: {media.Path}");
                    failedAttempts++;
                    continue;
                }
                
                try
                {
                    var sourceFileInfo = new FileInfo(media.Path);
                    var fileSize = sourceFileInfo.Length;
                    
                    // Check if adding this file would exceed maximum cache limit
                    if (currentCacheSize + bytesLoaded + fileSize > cacheLimitBytes)
                    {
                        Logger.WriteLine($"CacheManager: Skipping file (would exceed cache limit): {media.Path}");
                        continue;
                    }
                    
                    // Copy to cache
                    var extension = Path.GetExtension(media.Path);
                    var destinationPath = Path.Combine(_config.FolderPath, $"{media.Id}{extension}");
                    
                    if (File.Exists(destinationPath))
                    {
                        Logger.WriteLine($"CacheManager: File already in cache: {destinationPath}");
                        continue;
                    }
                    
                    File.Copy(media.Path, destinationPath, overwrite: false);
                    
                    // Update database
                    _repository.IncrementTimesShown(media.Id);
                    
                    filesAdded++;
                    bytesLoaded += fileSize;
                    
                    Logger.WriteLine($"CacheManager: Pre-loaded [{filesAdded}]: {media.Path} ({fileSize / (1024.0 * 1024.0):F2} MB)");
                    
                    // Reset failed attempts counter on success
                    failedAttempts = 0;
                }
                catch (Exception ex)
                {
                    Logger.LogError($"CacheManager: Failed to pre-load {media.Path}: {ex.Message}", ex);
                    failedAttempts++;
                }
            }
            
            if (filesAdded > 0)
            {
                _repository.SaveChanges();
            }
            
            var finalCacheSize = currentCacheSize + bytesLoaded;
            var percentageFilled = (finalCacheSize * 100.0) / cacheLimitBytes;
            
            Logger.WriteLine($"CacheManager: Pre-load complete - Added {filesAdded} files, Loaded {bytesLoaded / (1024.0 * 1024.0 * 1024.0):F2} GB");
            Logger.WriteLine($"CacheManager: Final cache: {finalCacheSize / (1024.0 * 1024.0 * 1024.0):F2} GB ({percentageFilled:F1}% of capacity)");
            
            return (filesAdded, bytesLoaded, string.Empty);
        }
        catch (Exception ex)
        {
            Logger.LogError($"CacheManager: Error pre-loading cache: {ex.Message}", ex);
            return (0, 0, $"Error: {ex.Message}");
        }
    }

    // Private helper methods
    
    /// <summary>
    /// Gets all cache files that match supported extensions
    /// </summary>
    private List<string> GetCacheFiles()
    {
        return Directory.GetFiles(_config.FolderPath, "*.*", SearchOption.AllDirectories)
            .Where(file => _supportedExtensions.Contains(Path.GetExtension(file).ToLowerInvariant()))
            .ToList();
    }
    
    /// <summary>
    /// Attempts to delete a file and returns whether it succeeded and the file size
    /// </summary>
    private bool TryDeleteFile(string filePath, out long fileSize)
    {
        try
        {
            var fileInfo = new FileInfo(filePath);
            fileSize = fileInfo.Length;
            File.Delete(filePath);
            return true;
        }
        catch (Exception ex)
        {
            Logger.LogError($"CacheManager: Failed to delete file {filePath}: {ex.Message}", ex);
            fileSize = 0;
            return false;
        }
    }
    
    /// <summary>
    /// Evicts files from cache until the space requirement is met
    /// </summary>
    /// <param name="mediaFiles">List of media files to consider for eviction</param>
    /// <param name="spaceNeeded">Amount of space needed (bytes). Use long.MaxValue to evict all.</param>
    /// <param name="logMessageFactory">Function to create log message for each evicted file</param>
    /// <returns>Tuple of (files evicted, bytes freed)</returns>
    private (int filesEvicted, long bytesFreed) EvictFiles(
        List<MediaFile> mediaFiles,
        long spaceNeeded,
        Func<MediaFile, string> logMessageFactory)
    {
        int filesEvicted = 0;
        long bytesFreed = 0;
        
        foreach (var media in mediaFiles)
        {
            if (bytesFreed >= spaceNeeded)
            {
                break;
            }
            
            var localPath = GetLocalPath(media);
            
            if (File.Exists(localPath))
            {
                if (TryDeleteFile(localPath, out long fileSize))
                {
                    // Update database - set TimesShown to 0
                    _repository.ResetTimesShown(media.Id);
                    
                    bytesFreed += fileSize;
                    filesEvicted++;
                    
                    Logger.WriteLine($"CacheManager: {logMessageFactory(media)} - Freed {fileSize / (1024.0 * 1024.0):F2} MB");
                }
            }
        }
        
        if (filesEvicted > 0)
        {
            _repository.SaveChanges();
        }
        
        return (filesEvicted, bytesFreed);
    }
}
