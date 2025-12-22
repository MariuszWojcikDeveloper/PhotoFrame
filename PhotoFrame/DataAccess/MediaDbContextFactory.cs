using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using System.IO;

namespace PhotoFrame.DataAccess;

/// <summary>
/// Factory for creating MediaDbContext at design time (for EF migrations)
/// </summary>
public class MediaDbContextFactory : IDesignTimeDbContextFactory<MediaDbContext>
{
    public MediaDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<MediaDbContext>();
        
        // Use a default path for design-time operations (migrations)
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), "media.db");
        optionsBuilder.UseSqlite($"Data Source={dbPath}");
        
        return new MediaDbContext(optionsBuilder.Options);
    }
}
