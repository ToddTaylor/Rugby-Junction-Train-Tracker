using Web.Server.Entities;

namespace Web.Server.Data
{
    /// <summary>
    /// Adds the rows an empty database needs before anyone can sign in: the three roles and one
    /// administrator. Railroads, subdivisions, and beacons are entered by administrators in the app.
    /// Each table is seeded only when it is empty, so this does nothing to an existing database.
    /// </summary>
    internal static class SeedData
    {
        internal static void SeedDatabase(TelemetryDbContext dbContext)
        {
            var staticDate = new DateTime(2025, 11, 1);

            if (!dbContext.Roles.Any())
            {
                dbContext.Roles.AddRange(
                    new Role { RoleId = 1, RoleName = "Admin", Description = "Full access" },
                    new Role { RoleId = 2, RoleName = "Custodian", Description = "Custodian access" },
                    new Role { RoleId = 3, RoleName = "Viewer", Description = "Read-only access" }
                );
            }

            // Sign-in sends a code by email, so the first administrator must have a real mailbox.
            if (!dbContext.Users.Any())
            {
                dbContext.Users.Add(
                    new User { ID = 1, FirstName = "Test", LastName = "Admin", Email = "rugbyjunctionwi+admin@outlook.com", IsActive = true, CreatedAt = staticDate, LastUpdate = staticDate });
            }

            if (!dbContext.UserRoles.Any())
            {
                dbContext.UserRoles.Add(new UserRole { UserId = 1, RoleId = 1, AssignedAt = staticDate });
            }

            dbContext.SaveChanges();
        }
    }
}
