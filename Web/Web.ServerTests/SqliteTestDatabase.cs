using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Web.Server.Data;
using Web.Server.Entities;
using Web.Server.Enums;

namespace Web.ServerTests
{
    /// <summary>
    /// An empty in-memory SQLite database, for queries the EF in-memory provider cannot run or runs differently.
    /// </summary>
    internal sealed class SqliteTestDatabase : IDisposable
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");

        public SqliteTestDatabase()
        {
            _connection.Open();
            Context = NewContext();
            Context.Database.EnsureCreated();
        }

        public TelemetryDbContext Context { get; }

        /// <summary>A second context on the same database, which has loaded nothing yet.</summary>
        public TelemetryDbContext NewContext() =>
            new(new DbContextOptionsBuilder<TelemetryDbContext>().UseSqlite(_connection).Options);

        /// <summary>Adds beacons with IDs 1, 2, ... on subdivision 1, owned by user 1.</summary>
        public async Task AddBeaconsAsync(params string[] names)
        {
            var owner = new User { ID = 1, FirstName = "Test", LastName = "Owner", Email = "owner@example.com", IsActive = true };
            var railroad = new Railroad { ID = 1, Name = "CN" };
            var subdivision = new Subdivision { ID = 1, RailroadID = 1, Railroad = railroad, Name = "Waukesha" };
            Context.AddRange(owner, railroad, subdivision);
            for (var i = 0; i < names.Length; i++)
            {
                var beacon = new Beacon { ID = i + 1, OwnerID = 1, Owner = owner, Name = names[i] };
                Context.Add(beacon);
                Context.Add(new BeaconRailroad { BeaconID = beacon.ID, Beacon = beacon, SubdivisionID = 1, Subdivision = subdivision, Direction = Direction.NorthSouth });
            }
            await Context.SaveChangesAsync();
        }

        public void Dispose()
        {
            Context.Dispose();
            _connection.Dispose();
        }
    }
}
