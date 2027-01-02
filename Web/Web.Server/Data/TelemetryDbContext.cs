using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Reflection;
using Web.Server.Entities;
using Web.Server.Enums;

namespace Web.Server.Data
{
    public class TelemetryDbContext : DbContext
    {
        public TelemetryDbContext(DbContextOptions<TelemetryDbContext> options)
            : base(options)
        {
        }

        public DbSet<Address> Addresses { get; set; }
        public DbSet<Beacon> Beacons { get; set; }
        public DbSet<BeaconRailroad> BeaconRailroads { get; set; }
        public DbSet<UserSettings> UserSettings { get; set; }
        public DbSet<BeaconDiagnostics> BeaconDiagnostics { get; set; }
        public DbSet<BeaconServerState> BeaconServerStates { get; set; }
        public DbSet<BeaconDeviceKey> BeaconDeviceKeys { get; set; }
        public DbSet<BeaconCommand> BeaconCommands { get; set; }
        public DbSet<MapPin> MapPins { get; set; }
        public DbSet<MapPinHistory> MapPinHistories { get; set; }
        public DbSet<Role> Roles { get; set; }
        public DbSet<UserRole> UserRoles { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<Subdivision> Subdivisions { get; set; }
        public DbSet<Railroad> Railroads { get; set; }
        public DbSet<Telemetry> Telemetries { get; set; }
        public DbSet<UserTrackedPin> UserTrackedPins { get; set; }
        public DbSet<SubdivisionTrackageRight> SubdivisionTrackageRights { get; set; }
        public DbSet<AuthToken> AuthTokens { get; set; }
        public DbSet<AmtrakTrackedTrain> AmtrakTrackedTrains { get; set; }
        public DbSet<AmtrakPollingConfiguration> AmtrakPollingConfigurations { get; set; }
        public DbSet<PassengerMapPin> PassengerMapPins { get; set; }
        public DbSet<MapPinMerge> MapPinMerges { get; set; }
        public DbSet<MapPinMergeConfiguration> MapPinMergeConfigurations { get; set; }
        public DbSet<Contribution> Contributions { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Ensure all DateTime properties named "CreatedAt" or "LastUpdate" are stored in UTC ISO 8601 format
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                var properties = entityType.ClrType
                    .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.PropertyType == typeof(DateTime) && (p.Name == "CreatedAt" || p.Name == "LastUpdate"));

                foreach (var prop in properties)
                {
                    modelBuilder.Entity(entityType.Name)
                        .Property(prop.Name)
                        .HasConversion(Converters.UtcDateTimeConverter);
                }
            }

            modelBuilder.Entity<User>()
                .Property(u => u.LastActive)
                .HasConversion(Converters.NullableUtcDateTimeConverter);

            modelBuilder.Entity<User>()
                .Property(u => u.LastLogin)
                .HasConversion(Converters.NullableUtcDateTimeConverter);

            modelBuilder.Entity<BeaconDiagnostics>()
                .HasOne(d => d.Beacon)
                .WithOne()
                .HasForeignKey<BeaconDiagnostics>(d => d.BeaconID)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<BeaconDiagnostics>()
                .Property(d => d.CollectedAt)
                .HasConversion(Converters.UtcDateTimeConverter);

            modelBuilder.Entity<BeaconDiagnostics>()
                .Property(d => d.LastBootAt)
                .HasConversion(Converters.NullableUtcDateTimeConverter);

            modelBuilder.Entity<BeaconDiagnostics>()
                .Property(d => d.LastTelemetrySentAt)
                .HasConversion(Converters.NullableUtcDateTimeConverter);

            // Program, log and startup task details are only ever read as a whole, so they are stored as JSON text.
            modelBuilder.Entity<BeaconDiagnostics>()
                .Property(d => d.Programs)
                .HasConversion(Converters.JsonListConverter<DiagnosticsProgramStatus>(), Converters.JsonListComparer<DiagnosticsProgramStatus>());

            modelBuilder.Entity<BeaconDiagnostics>()
                .Property(d => d.Logs)
                .HasConversion(Converters.JsonListConverter<DiagnosticsLogFileStatus>(), Converters.JsonListComparer<DiagnosticsLogFileStatus>());

            modelBuilder.Entity<BeaconDiagnostics>()
                .Property(d => d.StartupTasks)
                .HasConversion(Converters.JsonListConverter<DiagnosticsStartupTaskStatus>(), Converters.JsonListComparer<DiagnosticsStartupTaskStatus>());

            modelBuilder.Entity<BeaconServerState>()
                .HasOne(s => s.Beacon)
                .WithOne()
                .HasForeignKey<BeaconServerState>(s => s.BeaconID)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<BeaconServerState>()
                .Property(s => s.Status)
                .HasConversion(new EnumToStringConverter<ServerStatus>());

            modelBuilder.Entity<BeaconServerState>()
                .Property(s => s.PendingStatus)
                .HasConversion(new EnumToStringConverter<ServerStatus>());

            modelBuilder.Entity<BeaconServerState>()
                .Property(s => s.ClearedAlerts)
                .HasConversion(Converters.JsonListConverter<ClearedServerAlert>(), Converters.JsonListComparer<ClearedServerAlert>());

            modelBuilder.Entity<BeaconServerState>()
                .Property(s => s.StatusSince)
                .HasConversion(Converters.UtcDateTimeConverter);

            foreach (var property in new[]
            {
                nameof(BeaconServerState.PendingSince),
                nameof(BeaconServerState.AlertsMutedAt),
                nameof(BeaconServerState.AlertsMutedUntil),
            })
            {
                modelBuilder.Entity<BeaconServerState>()
                    .Property<DateTime?>(property)
                    .HasConversion(Converters.NullableUtcDateTimeConverter);
            }

            modelBuilder.Entity<BeaconDeviceKey>()
                .HasOne(k => k.Beacon)
                .WithOne()
                .HasForeignKey<BeaconDeviceKey>(k => k.BeaconID)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<BeaconDeviceKey>()
                .Property(k => k.LastRejectedAt)
                .HasConversion(Converters.NullableUtcDateTimeConverter);

            modelBuilder.Entity<BeaconCommand>()
                .HasOne(c => c.Beacon)
                .WithMany()
                .HasForeignKey(c => c.BeaconID)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<BeaconCommand>()
                .HasIndex(c => new { c.BeaconID, c.RequestedAt });

            modelBuilder.Entity<BeaconCommand>()
                .Property(c => c.Type)
                .HasConversion(new EnumToStringConverter<BeaconCommandType>());

            modelBuilder.Entity<BeaconCommand>()
                .Property(c => c.Outcome)
                .HasConversion(new EnumToStringConverter<BeaconCommandStatus>());

            foreach (var property in new[] { nameof(BeaconCommand.RequestedAt), nameof(BeaconCommand.ExpiresAt) })
            {
                modelBuilder.Entity<BeaconCommand>()
                    .Property<DateTime>(property)
                    .HasConversion(Converters.UtcDateTimeConverter);
            }

            foreach (var property in new[]
            {
                nameof(BeaconCommand.DeliveredAt),
                nameof(BeaconCommand.StartedAt),
                nameof(BeaconCommand.FinishedAt),
                nameof(BeaconCommand.CancelledAt),
            })
            {
                modelBuilder.Entity<BeaconCommand>()
                    .Property<DateTime?>(property)
                    .HasConversion(Converters.NullableUtcDateTimeConverter);
            }

            // Contributions outlive the user, the beacon and whoever recorded them, so those links are cleared, not cascaded.
            modelBuilder.Entity<Contribution>()
                .HasOne(c => c.User)
                .WithMany()
                .HasForeignKey(c => c.UserID)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Contribution>()
                .HasOne(c => c.RecordedBy)
                .WithMany()
                .HasForeignKey(c => c.RecordedByUserID)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Contribution>()
                .HasOne(c => c.Beacon)
                .WithMany()
                .HasForeignKey(c => c.BeaconID)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Contribution>()
                .HasIndex(c => c.UserID);

            modelBuilder.Entity<Contribution>()
                .Property(c => c.Kind)
                .HasConversion(new EnumToStringConverter<ContributionKind>());

            modelBuilder.Entity<Contribution>()
                .Property(c => c.AccessGrant)
                .HasConversion(new EnumToStringConverter<ContributionAccessGrant>());

            modelBuilder.Entity<Contribution>()
                .Property(c => c.ExemptionReason)
                .HasConversion(new EnumToStringConverter<ContributionExemptionReason>());

            modelBuilder.Entity<Contribution>()
                .Property(c => c.ReceivedOn)
                .HasConversion(Converters.UtcDateTimeConverter);

            foreach (var property in new[] { nameof(Contribution.EndedOn), nameof(Contribution.AccessUntil) })
            {
                modelBuilder.Entity<Contribution>()
                    .Property<DateTime?>(property)
                    .HasConversion(Converters.NullableUtcDateTimeConverter);
            }

            // Converts the enum to text in the database instead of an int
            modelBuilder.Entity<Subdivision>()
                    .Property(s => s.TimetableDirection)
                    .HasConversion(new EnumToStringConverter<TimetableDirection>());

            // Composite keys
            modelBuilder.Entity<BeaconRailroad>()
                .HasKey(br => new { br.BeaconID, br.SubdivisionID });

            modelBuilder.Entity<UserRole>()
                .HasKey(ur => new { ur.UserId, ur.RoleId });

            // Relationships
            modelBuilder.Entity<BeaconRailroad>()
                .HasOne(br => br.Beacon)
                .WithMany(b => b.BeaconRailroads)
                .HasForeignKey(br => br.BeaconID);

            modelBuilder.Entity<BeaconRailroad>()
                .HasOne(br => br.Subdivision)
                .WithMany(r => r.BeaconRailroads)
                .HasForeignKey(br => br.SubdivisionID);

            modelBuilder.Entity<Subdivision>()
                .HasOne(s => s.Railroad)
                .WithMany(r => r.Subdivisions)
                .HasForeignKey(s => s.RailroadID)
                .IsRequired();

            modelBuilder.Entity<MapPin>()
                .HasOne(mp => mp.BeaconRailroad)
                .WithMany() // <--- this is the key to preventing uniqueness
                .HasForeignKey(mp => new { mp.BeaconID, mp.SubdivisionId })
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<MapPin>()
                .HasIndex(mp => mp.ShareCode)
                .IsUnique();

            modelBuilder.Entity<MapPinHistory>()
                .HasIndex(mph => mph.ShareCode);

            modelBuilder.Entity<MapPinHistory>()
                .HasIndex(mph => mph.OriginalMapPinID);

            modelBuilder.Entity<MapPinHistory>()
                .HasIndex(mph => new { mph.BeaconID, mph.SubdivisionId, mph.LastUpdate });

            // Every signed-in request looks its token up.
            modelBuilder.Entity<AuthToken>()
                .HasIndex(t => t.Token)
                .IsUnique();

            modelBuilder.Entity<AmtrakTrackedTrain>()
                .HasIndex(t => t.TrainNumber)
                .IsUnique();

            modelBuilder.Entity<PassengerMapPin>()
                .HasIndex(p => p.TrainId)
                .IsUnique();

            modelBuilder.Entity<PassengerMapPin>()
                .Property(p => p.UpdatedAt)
                .HasConversion(Converters.UtcDateTimeConverter);

            modelBuilder.Entity<Address>()
                .HasOne(a => a.MapPin)
                .WithMany(mp => mp.Addresses)
                .HasForeignKey(a => a.MapPinID);

            modelBuilder.Entity<Telemetry>()
                .HasOne(t => t.Beacon)
                .WithMany(b => b.Telemetries)
                .HasForeignKey(t => t.BeaconID);

            modelBuilder.Entity<Telemetry>()
                .HasIndex(t => new { t.MapPinID, t.CreatedAt });

            // The anti-ping-pong and speed rules look up an address's or a train's recent readings for every packet.
            modelBuilder.Entity<Telemetry>()
                .HasIndex(t => new { t.AddressID, t.CreatedAt });

            modelBuilder.Entity<Telemetry>()
                .HasIndex(t => new { t.TrainID, t.CreatedAt });

            // Used by the hourly cleanup and the newest-first telemetry log.
            modelBuilder.Entity<Telemetry>()
                .HasIndex(t => t.LastUpdate);

            // Used by the newest-first merge log and the cleanup.
            modelBuilder.Entity<MapPinMerge>()
                .HasIndex(m => m.CreatedAt);

            modelBuilder.Entity<UserRole>()
                .HasOne(ur => ur.User)
                .WithMany(u => u.UserRoles)
                .HasForeignKey(ur => ur.UserId);

            modelBuilder.Entity<UserRole>()
                .HasOne(ur => ur.Role)
                .WithMany(r => r.UserRoles)
                .HasForeignKey(ur => ur.RoleId);

            modelBuilder.Entity<UserTrackedPin>()
                .HasIndex(utp => new { utp.UserId, utp.MapPinId })
                .IsUnique();

            modelBuilder.Entity<UserTrackedPin>()
                .HasOne(utp => utp.User)
                .WithMany()
                .HasForeignKey(utp => utp.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<UserTrackedPin>()
                .HasOne(utp => utp.MapPin)
                .WithMany()
                .HasForeignKey(utp => utp.MapPinId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<UserSettings>()
                .HasOne(s => s.User)
                .WithOne()
                .HasForeignKey<UserSettings>(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // Trackage Rights relationships
            modelBuilder.Entity<SubdivisionTrackageRight>()
                .HasOne(str => str.FromSubdivision)
                .WithMany(s => s.HasTrackageRights)
                .HasForeignKey(str => str.FromSubdivisionID)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<SubdivisionTrackageRight>()
                .HasOne(str => str.ToSubdivision)
                .WithMany(s => s.GrantedTrackageRights)
                .HasForeignKey(str => str.ToSubdivisionID)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
