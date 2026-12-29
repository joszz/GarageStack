using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace GarageStack.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<TelemetrySnapshot> TelemetrySnapshots => Set<TelemetrySnapshot>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<AppNotification> AppNotifications => Set<AppNotification>();
    public DbSet<PoiItem> PoiItems => Set<PoiItem>();
    public DbSet<PoiCacheTile> PoiCacheTiles => Set<PoiCacheTile>();
    public DbSet<GeocodeCacheEntry> GeocodeCacheEntries => Set<GeocodeCacheEntry>();
    public DbSet<MapMatchCacheEntry> MapMatchCacheEntries => Set<MapMatchCacheEntry>();
    public DbSet<MaintenanceItem> MaintenanceItems => Set<MaintenanceItem>();
    public DbSet<MaintenanceLogEntry> MaintenanceLogEntries => Set<MaintenanceLogEntry>();
    public DbSet<Reminder> Reminders => Set<Reminder>();
    public DbSet<RevokedToken> RevokedTokens => Set<RevokedToken>();
    public DbSet<AccountSession> AccountSessions => Set<AccountSession>();
    public DbSet<UserSettings> UserSettings => Set<UserSettings>();
    public DbSet<ClimateSchedule> ClimateSchedules => Set<ClimateSchedule>();
    public DbSet<ClimateRun> ClimateRuns => Set<ClimateRun>();
    public DbSet<AutoLockRule> AutoLockRules => Set<AutoLockRule>();
    public DbSet<CommutePlace> CommutePlaces => Set<CommutePlace>();
    public DbSet<FavouriteRoute> FavouriteRoutes => Set<FavouriteRoute>();
    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();
    public DbSet<RdwVehicleInfo> RdwVehicleInfos => Set<RdwVehicleInfo>();
    public DbSet<VehiclePhoneTracker> VehiclePhoneTrackers => Set<VehiclePhoneTracker>();
    public DbSet<PhoneBackfillRequest> PhoneBackfillRequests => Set<PhoneBackfillRequest>();
    public DbSet<PhonePosition> PhonePositions => Set<PhonePosition>();
    public DbSet<VehicleDriver> VehicleDrivers => Set<VehicleDriver>();
    public DbSet<VehicleTyres> VehicleTyres => Set<VehicleTyres>();
    public DbSet<LiveTripLink> LiveTripLinks => Set<LiveTripLink>();
    public DbSet<TripTrace> TripTraces => Set<TripTrace>();
    public DbSet<TownArea> TownAreas => Set<TownArea>();
    public DbSet<TownMark> TownMarks => Set<TownMark>();
    public DbSet<TownCollection> TownCollections => Set<TownCollection>();
    public DbSet<TripKeepsake> TripKeepsakes => Set<TripKeepsake>();
    public DbSet<ChargeAwaySearch> ChargeAwaySearches => Set<ChargeAwaySearch>();
    public DbSet<WorldPhoto> WorldPhotos => Set<WorldPhoto>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<VehiclePhoneTracker>(e =>
        {
            e.HasKey(t => t.Id);
            e.HasIndex(t => new { t.VehicleId, t.TrackerId }).IsUnique();
            e.Property(t => t.TrackerId).HasMaxLength(VehiclePhoneTracker.MaxTrackerLength).IsRequired();
            e.HasOne(t => t.Vehicle).WithMany().HasForeignKey(t => t.VehicleId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<VehicleDriver>(e =>
        {
            e.HasKey(d => d.Id);
            e.HasIndex(d => d.VehicleId);
            e.Property(d => d.Name).HasMaxLength(VehicleDriver.NameMaxLength).IsRequired();
            e.PrimitiveCollection(d => d.TrackerIds).HasDefaultValueSql("'{}'::text[]");
            e.HasOne(d => d.Vehicle).WithMany().HasForeignKey(d => d.VehicleId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<VehicleTyres>(e =>
        {
            e.HasKey(t => t.VehicleId);
            e.Property(t => t.Fitted).HasConversion<string>().HasMaxLength(16);
            e.HasOne(t => t.Vehicle).WithOne().HasForeignKey<VehicleTyres>(t => t.VehicleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(t => t.LogItem).WithMany().HasForeignKey(t => t.LogItemId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<LiveTripLink>(e =>
        {
            e.HasKey(l => l.Id);
            e.HasIndex(l => l.TokenHash).IsUnique();
            e.HasIndex(l => l.VehicleId);
            e.Property(l => l.TokenHash).HasMaxLength(64).IsRequired();
            e.HasOne(l => l.Vehicle).WithMany().HasForeignKey(l => l.VehicleId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<PhoneBackfillRequest>(e =>
        {
            e.HasKey(r => r.VehicleId);
            e.HasOne(r => r.Vehicle).WithMany().HasForeignKey(r => r.VehicleId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<PhonePosition>(e =>
        {
            e.HasKey(p => p.Id);
            // One position per tracker and moment, so a batch sent twice is stored once. Fusion
            // reads a car's positions by time, across its trackers.
            e.HasIndex(p => new { p.VehicleId, p.TrackerId, p.RecordedAt }).IsUnique();
            e.HasIndex(p => new { p.VehicleId, p.RecordedAt });
            e.Property(p => p.TrackerId).HasMaxLength(PhonePosition.MaxTrackerLength).IsRequired();
            e.HasOne(p => p.Vehicle).WithMany().HasForeignKey(p => p.VehicleId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Vehicle>(e =>
        {
            e.HasKey(v => v.Id);
            e.HasIndex(v => v.Vin).IsUnique();
            e.Property(v => v.Vin).HasMaxLength(17).IsRequired();
            e.Property(v => v.LastMessageId).HasMaxLength(VehicleLimits.MessageIdMaxLength);
            e.Property(v => v.LicensePlate).HasMaxLength(LicensePlate.MaxLength);
            // A table of its own, one row per car once anything is saved: no row is every value
            // left at the deployment's default.
            e.OwnsOne(v => v.Settings, settings =>
            {
                settings.ToTable("VehicleSettings");
                settings.WithOwner().HasForeignKey("VehicleId");
                settings.HasKey("VehicleId");
                settings.Property(x => x.VehicleType).HasMaxLength(8);
                settings.Property(x => x.Name).HasMaxLength(VehicleSettingsRules.MaxNameLength);
            });
        });

        modelBuilder.Entity<RdwVehicleInfo>(e =>
        {
            e.HasKey(r => r.Id);
            // One lookup per vehicle, which is also how every read finds it.
            e.HasIndex(r => r.VehicleId).IsUnique();
            e.Property(r => r.LicensePlate).HasMaxLength(LicensePlate.MaxLength).IsRequired();
            e.Property(r => r.Make).HasMaxLength(RdwLimits.NameMaxLength);
            e.Property(r => r.Model).HasMaxLength(RdwLimits.NameMaxLength);
            e.Property(r => r.RecallsJson).IsRequired();
            e.Property(r => r.LastError).HasMaxLength(RdwLimits.ErrorMaxLength);
            e.HasOne(r => r.Vehicle)
             .WithMany()
             .HasForeignKey(r => r.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TelemetrySnapshot>(e =>
        {
            e.HasKey(s => s.Id);
            e.HasIndex(s => new { s.VehicleId, s.RecordedAt });
            // IX_TelemetrySnapshots_VehicleId_RecordedAt_Chart is a partial index
            // managed via raw SQL in the AddChartIndex migration.
            // The rows with a GPS fix, in time order: the newest fix (the dashboard's position,
            // the POI pre-cache), the first one, and a stretch of them (trips) are each a short
            // read of this index alone. GPS rows are sparse, so the plain (VehicleId, RecordedAt)
            // index would wade through every row without a fix to find them.
            e.HasIndex(s => new { s.VehicleId, s.RecordedAt }, "IX_TelemetrySnapshots_VehicleId_RecordedAt_Gps")
             .HasFilter("\"Latitude\" IS NOT NULL AND \"Longitude\" IS NOT NULL")
             .IncludeProperties(s => new { s.Latitude, s.Longitude, s.Speed, s.Heading });
            // Backs GetMergedLatestAsync's schedule fallback, which looks for the newest row
            // carrying any charging or heating schedule. Some cars report a schedule on nearly
            // every message and never reach the fallback; others have no such row at all, and
            // without this filtered index their lookup reads the entire history on every status
            // cache miss, which is after every telemetry write.
            e.HasIndex(
                s => new { s.VehicleId, s.RecordedAt },
                "IX_TelemetrySnapshots_VehicleId_RecordedAt_Schedule")
             .HasFilter(
                 "\"ChargingScheduleMode\" IS NOT NULL OR \"ChargingScheduleStartTime\" IS NOT NULL " +
                 "OR \"ChargingScheduleEndTime\" IS NOT NULL OR \"BatteryHeatingScheduleMode\" IS NOT NULL " +
                 "OR \"BatteryHeatingScheduleStartTime\" IS NOT NULL");
            e.HasOne(s => s.Vehicle)
             .WithMany(v => v.TelemetrySnapshots)
             .HasForeignKey(s => s.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Trip>(e =>
        {
            e.HasKey(t => t.Id);
            // A vehicle starts one trip at a time. The recording line already keeps the Worker from
            // saving a trip twice; this makes a slip there fail loudly instead of duplicating it.
            e.HasIndex(t => new { t.VehicleId, t.StartedAt }).IsUnique();
            e.Property(t => t.PointsJson).IsRequired();
            e.Property(t => t.Notes).HasMaxLength(Trip.NotesMaxLength);
            e.Property(t => t.PhoneFusion).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(t => new { t.PhoneFusion, t.EndedAt });
            // Stored by name so the column reads the same in a query or a backup as in the API.
            e.Property(t => t.Purpose).HasConversion<string>().HasMaxLength(16);
            e.HasOne(t => t.Vehicle)
             .WithMany()
             .HasForeignKey(t => t.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
            // Removing a driver leaves their trips without one, to be labelled again by the phones.
            e.HasOne<VehicleDriver>()
             .WithMany()
             .HasForeignKey(t => t.DriverId)
             .OnDelete(DeleteBehavior.SetNull);
            // Trips from before drivers existed had nobody on board.
            e.PrimitiveCollection(t => t.OnBoardDriverIds).HasDefaultValueSql("'{}'::integer[]");
            e.PrimitiveCollection(t => t.PhoneTrackerIds).HasDefaultValueSql("'{}'::text[]");
            e.Ignore(t => t.DriverLabel);
        });

        modelBuilder.Entity<PushSubscription>(e =>
        {
            e.HasKey(p => p.Id);
            e.HasIndex(p => p.Endpoint).IsUnique();
            // Subscriptions from before devices could switch types off want every type.
            e.PrimitiveCollection(p => p.ExcludedCategories).HasDefaultValueSql("'{}'::text[]");
            e.PrimitiveCollection(p => p.IncludedCategories).HasDefaultValueSql("'{}'::text[]");
            // Types switched off for one car only: {"<vehicle id>": ["low-tyre", ...]}. Nothing
            // before this wanted a type for one car and not the other, so every row starts empty.
            e.Property(p => p.ExcludedCategoriesByVehicle)
                .HasConversion(
                    exclusions => VehicleCategoryExclusions.ToJson(exclusions),
                    json => VehicleCategoryExclusions.FromJson(json),
                    new ValueComparer<Dictionary<int, List<string>>>(
                        (a, b) => VehicleCategoryExclusions.AreEqual(a!, b!),
                        exclusions => VehicleCategoryExclusions.ToJson(exclusions).GetHashCode(),
                        exclusions => VehicleCategoryExclusions.FromJson(VehicleCategoryExclusions.ToJson(exclusions))))
                .HasColumnType("jsonb")
                .HasDefaultValueSql("'{}'::jsonb");
        });

        modelBuilder.Entity<AppNotification>(e =>
        {
            e.HasKey(n => n.Id);
            e.HasIndex(n => n.CreatedAt);
            e.HasIndex(n => new { n.IsDeleted, n.CreatedAt });
        });

        modelBuilder.Entity<PoiItem>(e =>
        {
            e.HasKey(p => p.Id);
            // One row per layer: an OSM element tagged both amenity=fuel and highway=services is
            // a fuel station and a service area, and each layer keeps its own row for it.
            e.HasIndex(p => new { p.Source, p.PoiType, p.ExternalId })
             .IsUnique()
             .HasDatabaseName("IX_PoiItems_Source_PoiType_ExternalId");
            e.HasIndex(p => new { p.Source, p.PoiType, p.CellLat, p.CellLng })
             .HasDatabaseName("IX_PoiItems_Source_PoiType_CellLatLng");
            // Backs GetPoisInBoundsAsync's lat/lng range query - without this, that query can
            // only narrow to the Source+PoiType partition via the index above and then scans
            // every row in it, since neither Latitude nor Longitude appear in any other index.
            e.HasIndex(p => new { p.Source, p.PoiType, p.Latitude, p.Longitude })
             .HasDatabaseName("IX_PoiItems_Source_PoiType_LatLon");
            // Backs GetDistinctBrandsAsync: the brand filter list is a DISTINCT over this index
            // instead of a scan that deserializes every row's MetaJson.
            e.HasIndex(p => new { p.Source, p.PoiType, p.Brand })
             .HasDatabaseName("IX_PoiItems_Source_PoiType_Brand");
            e.Property(p => p.Source).HasMaxLength(32).IsRequired();
            e.Property(p => p.PoiType).HasMaxLength(32).IsRequired();
            e.Property(p => p.ExternalId).HasMaxLength(64).IsRequired();
            e.Property(p => p.Brand).HasMaxLength(PoiItemLimits.BrandMaxLength);
        });

        modelBuilder.Entity<PoiCacheTile>(e =>
        {
            e.HasKey(t => t.Id);
            e.HasIndex(t => new { t.Source, t.PoiType, t.CellLat, t.CellLng })
             .IsUnique()
             .HasDatabaseName("IX_PoiCacheTiles_Source_PoiType_CellLatLng");
            e.HasIndex(t => t.ExpiresAt)
             .HasDatabaseName("IX_PoiCacheTiles_ExpiresAt");
            e.Property(t => t.Source).HasMaxLength(32).IsRequired();
            e.Property(t => t.PoiType).HasMaxLength(32).IsRequired();
        });

        modelBuilder.Entity<GeocodeCacheEntry>(e =>
        {
            e.HasKey(g => g.Id);
            // One row per cell per language, which is also the lookup GetValidAsync runs.
            e.HasIndex(g => new { g.Precision, g.Language, g.CellLat, g.CellLng })
             .IsUnique()
             .HasDatabaseName("IX_GeocodeCacheEntries_Precision_Language_CellLatLng");
            e.HasIndex(g => g.ExpiresAt)
             .HasDatabaseName("IX_GeocodeCacheEntries_ExpiresAt");
            e.Property(g => g.Precision).HasMaxLength(GeocodeCacheLimits.PrecisionMaxLength).IsRequired();
            e.Property(g => g.Language).HasMaxLength(GeocodeCacheLimits.LanguageMaxLength).IsRequired();
            e.Property(g => g.DisplayName).HasMaxLength(GeocodeCacheLimits.DisplayNameMaxLength);
            e.Property(g => g.Road).HasMaxLength(GeocodeCacheLimits.NameMaxLength);
            e.Property(g => g.HouseNumber).HasMaxLength(GeocodeCacheLimits.NameMaxLength);
            e.Property(g => g.City).HasMaxLength(GeocodeCacheLimits.NameMaxLength);
            e.Property(g => g.Postcode).HasMaxLength(GeocodeCacheLimits.PostcodeMaxLength);
            e.Property(g => g.CountryCode).HasMaxLength(GeocodeCacheLimits.CountryCodeMaxLength);
        });

        modelBuilder.Entity<MapMatchCacheEntry>(e =>
        {
            e.HasKey(m => m.Id);
            // One row per trace per matcher, which is also the lookup GetValidAsync runs.
            e.HasIndex(m => new { m.Provider, m.TraceHash })
             .IsUnique()
             .HasDatabaseName("IX_MapMatchCacheEntries_Provider_TraceHash");
            e.HasIndex(m => m.ExpiresAt)
             .HasDatabaseName("IX_MapMatchCacheEntries_ExpiresAt");
            e.Property(m => m.Provider).HasMaxLength(MapMatchCacheLimits.ProviderMaxLength).IsRequired();
            e.Property(m => m.TraceHash).HasMaxLength(MapMatchCacheLimits.TraceHashLength).IsRequired();
        });

        modelBuilder.Entity<MaintenanceItem>(e =>
        {
            e.HasKey(m => m.Id);
            e.HasIndex(m => m.VehicleId);
            e.Property(m => m.Name).HasMaxLength(MaintenanceLimits.NameMaxLength).IsRequired();
            e.Property(m => m.Notes).HasMaxLength(MaintenanceLimits.NotesMaxLength);
            e.HasOne(m => m.Vehicle)
             .WithMany()
             .HasForeignKey(m => m.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MaintenanceLogEntry>(e =>
        {
            e.HasKey(l => l.Id);
            e.HasIndex(l => new { l.MaintenanceItemId, l.PerformedAt });
            e.Property(l => l.Notes).HasMaxLength(MaintenanceLimits.NotesMaxLength);
            e.Property(l => l.Cost).HasPrecision(10, 2);
            e.HasOne(l => l.MaintenanceItem)
             .WithMany(m => m.LogEntries)
             .HasForeignKey(l => l.MaintenanceItemId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Reminder>(e =>
        {
            e.HasKey(r => r.Id);
            e.HasIndex(r => new { r.VehicleId, r.DueOn });
            e.Property(r => r.Name).HasMaxLength(ReminderLimits.NameMaxLength).IsRequired();
            e.Property(r => r.Notes).HasMaxLength(ReminderLimits.NotesMaxLength);
            e.HasOne(r => r.Vehicle)
             .WithMany()
             .HasForeignKey(r => r.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RevokedToken>(e =>
        {
            e.HasKey(r => r.Id);
            e.HasIndex(r => r.Jti).IsUnique();
            e.Property(r => r.Jti).HasMaxLength(64).IsRequired();
        });

        modelBuilder.Entity<AccountSession>(e =>
        {
            e.HasKey(a => a.Id);
            // One row per account, read on the first request of every session.
            e.HasIndex(a => a.AccountKey).IsUnique();
            e.Property(a => a.AccountKey).HasMaxLength(UserSettingsLimits.AccountKeyLength).IsRequired();
        });

        modelBuilder.Entity<ApiToken>(e =>
        {
            e.HasKey(t => t.Id);
            // Every request that carries a token looks it up by its hash.
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.HasIndex(t => t.AccountKey);
            e.Property(t => t.AccountKey).HasMaxLength(UserSettingsLimits.AccountKeyLength).IsRequired();
            e.Property(t => t.Name).HasMaxLength(ApiTokenLimits.NameMaxLength).IsRequired();
            e.Property(t => t.TokenHash).HasMaxLength(ApiTokenLimits.HashLength).IsRequired();
            e.Property(t => t.Prefix).HasMaxLength(ApiTokenLimits.PrefixLength).IsRequired();
        });

        modelBuilder.Entity<UserSettings>(e =>
        {
            e.HasKey(s => s.Id);
            // One row per section per account, which is also the lookup every save runs.
            e.HasIndex(s => new { s.AccountKey, s.Section }).IsUnique();
            e.Property(s => s.AccountKey).HasMaxLength(UserSettingsLimits.AccountKeyLength).IsRequired();
            e.Property(s => s.Section).HasMaxLength(UserSettingsLimits.SectionMaxLength).IsRequired();
            e.Property(s => s.Json).IsRequired();
            e.Property(s => s.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<CommutePlace>(e =>
        {
            e.HasKey(p => p.Id);
            e.HasIndex(p => p.VehicleId);
            // Stored by name so the column reads the same in a query or a backup as in the API.
            e.Property(p => p.Kind).HasConversion<string>().HasMaxLength(8);
            e.Property(p => p.Purpose).HasConversion<string>().HasMaxLength(16);
            e.Property(p => p.Label).HasMaxLength(CommutePlaceLimits.LabelMaxLength);
            e.HasOne(p => p.Vehicle)
             .WithMany()
             .HasForeignKey(p => p.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FavouriteRoute>(e =>
        {
            e.HasKey(r => r.Id);
            e.HasIndex(r => r.VehicleId);
            e.Property(r => r.Name).HasMaxLength(FavouriteRouteLimits.NameMaxLength).IsRequired();
            e.HasOne(r => r.Vehicle)
             .WithMany()
             .HasForeignKey(r => r.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TripTrace>(e =>
        {
            e.HasKey(t => new { t.VehicleId, t.TripId });
            e.Property(t => t.Stamp).HasMaxLength(WorldLimits.StampLength).IsRequired();
            e.HasOne(t => t.Vehicle)
             .WithMany()
             .HasForeignKey(t => t.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TownArea>(e =>
        {
            e.HasKey(a => a.Id);
            e.HasIndex(a => a.TownKey);
            e.Property(a => a.TownKey).HasMaxLength(WorldLimits.TownKeyMaxLength).IsRequired();
            e.Property(a => a.Name).HasMaxLength(WorldLimits.NameMaxLength).IsRequired();
            e.Property(a => a.Region).HasMaxLength(WorldLimits.NameMaxLength);
            e.Property(a => a.RegionCode).HasMaxLength(WorldLimits.CodeMaxLength);
            e.Property(a => a.CountryCode).HasMaxLength(WorldLimits.CodeMaxLength);
        });

        modelBuilder.Entity<TownMark>(e =>
        {
            e.HasKey(m => m.Id);
            e.HasIndex(m => new { m.VehicleId, m.TownKey }).IsUnique();
            e.Property(m => m.TownKey).HasMaxLength(WorldLimits.TownKeyMaxLength).IsRequired();
            // Stored by name so the column reads the same in a query or a backup as in the API.
            e.Property(m => m.Kind).HasConversion<string>().HasMaxLength(8);
            e.Property(m => m.Note).HasMaxLength(WorldLimits.NoteMaxLength);
            e.HasOne(m => m.Vehicle)
             .WithMany()
             .HasForeignKey(m => m.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TownCollection>(e =>
        {
            e.HasKey(c => c.Id);
            e.HasIndex(c => c.VehicleId);
            e.Property(c => c.Name).HasMaxLength(WorldLimits.CollectionNameMaxLength).IsRequired();
            e.HasOne(c => c.Vehicle)
             .WithMany()
             .HasForeignKey(c => c.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TripKeepsake>(e =>
        {
            e.HasKey(k => new { k.VehicleId, k.TripId });
            e.Property(k => k.Title).HasMaxLength(WorldLimits.TitleMaxLength);
            e.Ignore(k => k.IsPersonal);
            // Stored by name so the column reads the same in a query or a backup as in the API.
            e.Property(k => k.Style).HasConversion<string>().HasMaxLength(16);
            e.HasOne(k => k.Vehicle)
             .WithMany()
             .HasForeignKey(k => k.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChargeAwaySearch>(e =>
        {
            // One per car, found by it.
            e.HasKey(s => s.VehicleId);
            e.HasOne(s => s.Vehicle)
             .WithOne()
             .HasForeignKey<ChargeAwaySearch>(s => s.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorldPhoto>(e =>
        {
            e.HasKey(p => p.Id);
            e.HasIndex(p => p.VehicleId);
            e.Property(p => p.ContentType).HasMaxLength(WorldLimits.ContentTypeMaxLength).IsRequired();
            e.HasOne(p => p.Vehicle)
             .WithMany()
             .HasForeignKey(p => p.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ClimateSchedule>(e =>
        {
            e.HasKey(s => s.Id);
            // The Worker looks for due runs across all vehicles; the table holds a few rows per car,
            // so the vehicle index the API's lookups use is all it needs.
            e.HasIndex(s => s.VehicleId);
            e.Property(s => s.Name).HasMaxLength(ClimateScheduleLimits.NameMaxLength);
            e.Property(s => s.TimeZoneId).HasMaxLength(ClimateScheduleLimits.TimeZoneIdMaxLength).IsRequired();
            // Stored by name so the columns read the same in a query or a backup as in the API.
            e.Property(s => s.Mode).HasConversion<string>().HasMaxLength(16);
            e.Property(s => s.LastRunOutcome).HasConversion<string>().HasMaxLength(24);
            e.Property(s => s.LastRunFailedCommand).HasMaxLength(ClimateScheduleLimits.FailedCommandMaxLength);
            e.Property(s => s.LastRunDetail).HasMaxLength(ClimateScheduleLimits.DetailMaxLength);
            e.Property(s => s.Version).IsConcurrencyToken();
            e.HasOne(s => s.Vehicle)
             .WithMany()
             .HasForeignKey(s => s.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
            // A departure schedule whose place is deleted keeps its settings but has nothing to
            // learn from, so it does not run until it is given another place.
            e.HasOne(s => s.Place)
             .WithMany()
             .HasForeignKey(s => s.PlaceId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AutoLockRule>(e =>
        {
            // One per car, found by it.
            e.HasKey(r => r.VehicleId);
            // Stored by name so the columns read the same in a query or a backup as in the API.
            e.Property(r => r.LastOutcome).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.LastTrigger).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.LastDetail).HasMaxLength(AutoLockLimits.DetailMaxLength);
            e.Property(r => r.Version).IsConcurrencyToken();
            e.HasOne<Vehicle>()
             .WithOne(v => v.AutoLock)
             .HasForeignKey<AutoLockRule>(r => r.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ClimateRun>(e =>
        {
            e.HasKey(r => r.Id);
            // One run per car: a new one replaces the last.
            e.HasIndex(r => r.VehicleId).IsUnique();
            e.Property(r => r.Mode).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.EndReason).HasConversion<string>().HasMaxLength(24);
            e.Property(r => r.EndDetail).HasMaxLength(ClimateRunLimits.DetailMaxLength);
            e.Property(r => r.Version).IsConcurrencyToken();
            e.Ignore(r => r.IsActive);
            e.HasOne(r => r.Vehicle)
             .WithMany()
             .HasForeignKey(r => r.VehicleId)
             .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

/// <summary>Column limits shared between the model configuration and the ingest code that must respect them.</summary>
public static class PoiItemLimits
{
    public const int BrandMaxLength = 128;
}
