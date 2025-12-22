# Database Schema Management

## Overview

PhotoFrame uses **EF Core Migrations** for database schema management. Migrations are automatically applied when the application starts using `context.Database.Migrate()`.

This is the standard, recommended approach for .NET applications and provides:
- ? Automatic schema updates
- ? Version tracking via `__EFMigrationsHistory` table
- ? Rollback capability
- ? Support for complex schema changes
- ? Cross-platform support

## How It Works

### Application Startup

When the application starts, `DatabaseMediaRepository.EnsureDatabaseCreated()` is called, which runs:

```csharp
_dbContext.Database.Migrate();
```

This automatically:
1. Creates the database if it doesn't exist
2. Checks for pending migrations
3. Applies any migrations that haven't been run yet
4. Updates the `__EFMigrationsHistory` table

### Adding a New Column

When you need to add a new database column:

**Step 1:** Add the property to `MediaFile.cs`:
```csharp
public class MediaFile
{
    public int Id { get; set; }
    public string Path { get; set; } = string.Empty;
    public int TimesShown { get; set; } = 0;
    public bool DoNotDisplay { get; set; } = false;
    public DateTime? LastShown { get; set; } // NEW PROPERTY
}
```

**Step 2:** Update the schema in `MediaDbContext.cs` (optional, for explicit configuration):
```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    modelBuilder.Entity<MediaFile>(entity =>
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Path).IsRequired();
        entity.Property(e => e.TimesShown).HasDefaultValue(0);
        entity.Property(e => e.DoNotDisplay).HasDefaultValue(false);
        entity.Property(e => e.LastShown).IsRequired(false); // NEW
    });
}
```

**Step 3:** Create a migration:
```bash
cd PhotoFrame
dotnet ef migrations add AddLastShownColumn
```

**Step 4:** Review the generated migration in `Migrations/` folder

**Step 5:** Restart the application - the migration runs automatically!

## Common Migration Tasks

### Creating a Migration

After modifying your entity classes:

```bash
cd PhotoFrame
dotnet ef migrations add DescriptiveMigrationName
```

Example migration names:
- `AddDoNotDisplayColumn`
- `AddUserPreferences`
- `RenameTimesShownToDisplayCount`

### Viewing Migrations

List all migrations and their status:

```bash
dotnet ef migrations list
```

### Removing Last Migration

If you haven't applied the migration yet (and haven't committed it):

```bash
dotnet ef migrations remove
```

### Generating SQL Script

To see what SQL will be executed:

```bash
dotnet ef migrations script
```

Or for a specific migration:

```bash
dotnet ef migrations script PreviousMigration TargetMigration
```

## Migration Best Practices

### Development

1. **Create small, focused migrations** - one logical change per migration
2. **Use descriptive names** - clearly indicate what the migration does
3. **Review generated code** - check the migration before committing
4. **Test on a copy** - test migrations on a database copy first

### Production Deployments

1. **Backup first:**
   ```bash
   cp media.db media.db.backup.$(date +%Y%m%d_%H%M%S)
   ```

2. **Stop the application** before updating

3. **Deploy new application version** with migration files

4. **Start application** - migrations run automatically on startup

5. **Verify success** - check logs for migration messages

### Rollback

If a migration causes issues:

```bash
# Stop the application
# Restore backup
cp media.db.backup.20250120_143000 media.db

# Or rollback to specific migration
dotnet ef database update PreviousMigrationName
```

## Migration Examples

### Example 1: Add DoNotDisplay Column

```bash
# Create migration
dotnet ef migrations add AddDoNotDisplayColumn

# Generated migration (simplified):
public partial class AddDoNotDisplayColumn : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "DoNotDisplay",
            table: "Media",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DoNotDisplay",
            table: "Media");
    }
}
```

### Example 2: Rename a Column

```csharp
public partial class RenameDoNotDisplayToIsHidden : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "DoNotDisplay",
            table: "Media",
            newName: "IsHidden");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "IsHidden",
            table: "Media",
            newName: "DoNotDisplay");
    }
}
```

### Example 3: Data Migration

```csharp
public partial class PopulateLastShownDates : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Add column first
        migrationBuilder.AddColumn<DateTime>(
            name: "LastShown",
            table: "Media",
            type: "TEXT",
            nullable: true);

        // Populate with data
        migrationBuilder.Sql(
            @"UPDATE Media 
              SET LastShown = datetime('now') 
              WHERE TimesShown > 0");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LastShown",
            table: "Media");
    }
}
```

## SQLite Considerations

### Data Type Mapping

| C# Type | SQLite Type |
|---------|-------------|
| `int`, `long` | `INTEGER` |
| `bool` | `INTEGER` (0 or 1) |
| `string` | `TEXT` |
| `DateTime` | `TEXT` (ISO8601) |
| `double`, `decimal` | `REAL` |
| `byte[]` | `BLOB` |

### SQLite Limitations

SQLite has some ALTER TABLE limitations that EF Core handles automatically:

- **Can't rename columns directly** - EF creates new table, copies data, drops old table
- **Can't drop columns** - Same workaround
- **Can't change column types** - Same workaround

Example of what EF generates for renaming:

```csharp
// Instead of ALTER TABLE RENAME COLUMN (not supported in old SQLite)
// EF generates:
migrationBuilder.RenameColumn(
    name: "OldName",
    table: "Media",
    newName: "NewName");

// Which SQLite provider converts to:
// CREATE TABLE Media_temp (...)
// INSERT INTO Media_temp SELECT ... FROM Media
// DROP TABLE Media
// ALTER TABLE Media_temp RENAME TO Media
```

## Checking Migration Status

### View Applied Migrations

Query the migrations history table:

```sql
SELECT * FROM __EFMigrationsHistory;
```

Or using EF tools:

```bash
dotnet ef migrations list
```

### Check for Pending Migrations

```bash
dotnet ef migrations has-pending-model-changes
```

## Database Location

The SQLite database is stored at:
- **Development:** `[Application Directory]/media.db`
- **Production (Raspberry Pi):** `[Application Directory]/media.db`

Location is configured in `App.axaml.cs`:

```csharp
var dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "media.db");
services.AddDbContext<MediaDbContext>(options =>
    options.UseSqlite($"Data Source={dbPath}"));
```

## Migration History

| Migration | Date | Purpose |
|-----------|------|---------|
| InitialCreate | 2025-01-20 | Initial database schema with Id, Path, TimesShown |
| AddDoNotDisplayColumn | 2025-01-20 | Add ability to evict media from slideshow |

## Troubleshooting

### "No migrations found"

Make sure you're in the correct directory:

```bash
cd PhotoFrame
dotnet ef migrations add YourMigration
```

### "Unable to create DbContext"

The `MediaDbContextFactory` provides a design-time context for migrations. If you get this error, ensure `MediaDbContextFactory.cs` exists.

### Migration fails on startup

Check logs for specific error. Common issues:
- Database file is locked (application still running)
- Insufficient permissions to write database file
- Corrupted database (restore from backup)

### Want to start fresh

```bash
# Delete database and start over
rm media.db
# Application will recreate and apply all migrations on next start
```

## Resources

- [EF Core Migrations Overview](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/)
- [SQLite EF Core Provider](https://learn.microsoft.com/en-us/ef/core/providers/sqlite/)
- [Managing Migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/managing)

