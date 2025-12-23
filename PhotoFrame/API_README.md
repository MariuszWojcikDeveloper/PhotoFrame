# PhotoFrame API Server

The PhotoFrame application now includes a built-in HTTP API server that allows you to remotely control the slideshow from any device on your local network.

## Features

- **Web UI**: Access a responsive web interface to view current photo/video details and control the slideshow
- **REST API**: Programmatically control the PhotoFrame via HTTP endpoints
- **Real-time Status**: View current media information, cache statistics, and slideshow state
- **Remote Control**: Play/pause slideshow and skip to next media from your phone or tablet

## Getting Started

1. **Start the PhotoFrame application** - The API server automatically starts (default port: 5000)

2. **Access the Web UI**:
   - On the same computer: `http://localhost:5000`
   - From other devices on your network: `http://[raspberry-pi-ip]:5000`
   - Example: `http://192.168.1.100:5000`

> **Note:** The port can be customized via the `ApiServerPort` configuration setting in `photoframe-config.json`

## Web Interface

The web UI displays:

- **Current Media Details**:
  - File name and location
  - Media type (photo or video)
  - File size
  - Number of times shown
  - Slideshow interval

- **Cache Statistics**:
  - Number of cached files
  - Total cache size

- **Controls**:
- Play/Pause slideshow
- Skip to next media
- Hide current media (prevent from future display)
- Rescan folders for new content

The interface automatically refreshes every 5 seconds to show the latest information.

## API Endpoints

### GET /api/status
Get current slideshow status and media information.

**Response:**
```json
{
  "isSlideshowEnabled": true,
  "slideshowInterval": 60,
  "currentMedia": {
    "fileName": "IMG_1234.jpg",
    "fileSizeKB": 2048,
    "isVideo": false,
    "timesShown": 5,
    "networkPath": "/home/wmario/nas/photo/Official/IMG_1234.jpg",
    "fileExtension": ".jpg"
  },
  "cacheFileCount": 150,
  "cacheSizeGB": 1.85,
  "isNetworkUnavailable": false,
  "networkUnavailableUntil": null
}
```

### POST /api/next
Skip to the next media item in the slideshow.

**Response:**
```json
{
  "success": true,
  "message": "Showing next media"
}
```

### POST /api/toggle
Toggle slideshow between playing and paused states.

**Response:**
```json
{
  "success": true,
  "enabled": false,
  "message": "Slideshow paused"
}
```

### GET /api/cache/stats
Get detailed cache statistics.

**Response:**
```json
{
  "cacheFileCount": 150,
  "cacheSizeGB": 1.85,
  "cacheSizeLimit": 2,
  "networkRefreshPercentage": 10
}
```

### POST /api/rescan
Rescan network folders to discover new photos and videos.

**Response:**
```json
{
  "success": true,
  "message": "Folders rescanned successfully"
}
```

**Note:** This operation scans the configured `NetworkLocationPhoto` and `NetworkLocationVideos` directories and adds any new media files to the database. It may take some time depending on the number of files.

### POST /api/cache/clear
Clear all cached files and reset the database. All media will need to be re-downloaded from the network.

**Response:**
```json
{
  "success": true,
  "message": "Cache cleared successfully",
  "filesRemoved": 150,
  "bytesFreed": 1950000000,
  "gbFreed": 1.82
}
```

**?? Warning:** This operation:
- Deletes all cached media files from disk
- Resets `TimesShown` to 0 for all media in the database
- Forces all media to be re-downloaded from network on next display
- Cannot be undone

**Use cases:**
- Free up disk space completely
- Fix corrupted cache files
- Start fresh after network media reorganization
- Troubleshooting cache-related issues

### POST /api/cache/preload
Pre-load cache to 90% capacity with random media files from the network.

**Response:**
```json
{
  "success": true,
  "message": "Cache pre-loaded successfully",
  "filesAdded": 120,
  "bytesLoaded": 1850000000,
  "gbLoaded": 1.72
}
```

**?? Info:** This operation:
- Downloads random media files from network until cache is 90% full
- Stops if network becomes unavailable
- Skips files already in cache
- Updates database with `TimesShown` counter
- May take several minutes depending on network speed

**Use cases:**
- Prepare cache before taking device offline
- Ensure smooth playback without network delays
- Pre-populate cache after clearing it
- Optimize for offline usage

### POST /api/hide
Mark the current media to never be displayed again.

**Request Body:**
```json
{
  "mediaId": 123
}
```

**Response:**
```json
{
  "success": true,
  "message": "Media hidden successfully"
}
```

**Note:** This operation marks the specified media file with `DoNotDisplay = true` in the database, preventing it from being shown in future slideshow rotations. The file is immediately removed from the cache. After hiding, the slideshow automatically advances to the next media item.

## Configuration

The API server port can be configured in `photoframe-config.json`:

```json
{
  "PhotoFrame": {
    ...
    "ApiServerPort": 5000
  }
}
```

The default port is 5000. You can change it to any valid port number (1-65535).

### Using with Reverse Proxy

If you have a custom domain (e.g., `photoframe.raspberrypi`) already configured for your Raspberry Pi, you can set up a reverse proxy to access PhotoFrame:

**Nginx example:**
```nginx
server {
    listen 80;
    server_name photoframe.raspberrypi;
    
    location / {
        proxy_pass http://localhost:5000;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection 'upgrade';
        proxy_set_header Host $host;
        proxy_cache_bypass $http_upgrade;
    }
}
```

## Accessing from Mobile Devices

1. Make sure your phone/tablet is connected to the same Wi-Fi network as your Raspberry Pi
2. Find your Raspberry Pi's IP address:
   - Run `hostname -I` on the Pi
   - Or check your router's connected devices list
3. Open a web browser on your mobile device
4. Navigate to `http://[pi-ip-address]:5000`
5. Add to your home screen for quick access

## Examples

### Using curl

```bash
# Get current status
curl http://192.168.1.100:5000/api/status

# Skip to next media
curl -X POST http://192.168.1.100:5000/api/next

# Toggle slideshow
curl -X POST http://192.168.1.100:5000/api/toggle

# Rescan folders
curl -X POST http://192.168.1.100:5000/api/rescan

# Clear cache (WARNING: Deletes all cached files)
curl -X POST http://192.168.1.100:5000/api/cache/clear

# Pre-load cache to 90% capacity
curl -X POST http://192.168.1.100:5000/api/cache/preload

# Hide current media (prevent it from being displayed)
curl -X POST http://192.168.1.100:5000/api/hide \
  -H "Content-Type: application/json" \
  -d '{"mediaId": 123}'
```

### Using JavaScript

```javascript
const API_BASE = 'http://192.168.1.100:5000/api';

// Get status
const response = await fetch(`${API_BASE}/status`);
const status = await response.json();
console.log(status);

// Skip to next
await fetch(`${API_BASE}/next`, { method: 'POST' });

// Toggle slideshow
await fetch(`${API_BASE}/toggle`, { method: 'POST' });

// Rescan folders
await fetch(`${API_BASE}/rescan`, { method: 'POST' });

// Clear cache
await fetch(`${API_BASE}/cache/clear`, { method: 'POST' });

// Pre-load cache
await fetch(`${API_BASE}/cache/preload`, { method: 'POST' });

// Hide current media
await fetch(`${API_BASE}/hide`, {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ mediaId: 123 })
});
```

## Security Note

The API server is designed for local network use only. It does not include authentication or encryption (HTTPS). Do not expose port 5000 to the internet.

If you need remote access from outside your home network, consider using:
- Tailscale (VPN)
- Cloudflare Tunnel
- SSH port forwarding

## Troubleshooting

**Cannot connect to the API:**
- Verify the PhotoFrame application is running
- Check the console/logs for "ApiServer: Started on port XXXX" to confirm the port
- Ensure firewall allows connections on the configured port (default: 5000)
- Verify you're using the correct IP address and port
- Check `ApiServerPort` in your configuration file

**Web UI shows "Failed to connect":**
- The PhotoFrame application may not be running
- Check the browser console for error messages
- Try accessing `/api/status` directly to test the API

**Getting 404 errors:**
- Ensure the `wwwroot` folder exists in the application directory
- Check that `wwwroot/index.html` was copied during build
